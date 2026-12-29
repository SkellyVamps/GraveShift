// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using Content.Client.GameTicking;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Client.Lobby;
using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.Discord.Commands;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Roleplay;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.GameTicking;
using Content.Server.RoundEnd;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Moq;
using Robust.Client.UserInterface;
using Robust.Server.ServerStatus;
using Robust.Shared;
using Robust.Shared.Asynchronous;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// "/online", "/round" and "/server" on Discord, in a real game.
/// </summary>
[TestOf(typeof(ClerkServerCommandSystem))]
public sealed class ClerkRoundCommandsTest : ClerkTest
{
    private const string OtherRound = "That was meant for another round. I did nothing.";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        InLobby = true,
    };

    [SidedDependency(Side.Server)] private readonly RoleplayLevelSystem _roleplay = default!;
    [SidedDependency(Side.Server)] private readonly RoundEndSystem _roundEnd = default!;
    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly IGameTiming _timing = default!;
    [SidedDependency(Side.Server)] private readonly ILocalizationManager _loc = default!;
    [SidedDependency(Side.Server)] private readonly ITaskManager _tasks = default!;

    private List<string> Log => Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();

    #region Helpers

    private async Task Prepare(AdminFlags rights)
    {
        await SetRights(rights);
        await LinkPlayer();
    }

    private Task<FakeInteraction> Ask(string command, params (string Name, string Value)[] options)
    {
        // Not more than the bot allows in five minutes, and still in time for a click on the card before.
        Clock.Now += TimeSpan.FromSeconds(15);
        return Command(PlayerDiscord, command, options);
    }

    private Task<FakeInteraction> Confirm(FakeInteraction card) => ClickIn(card, "Confirm");

    private async Task<string> Do(string command, params (string Name, string Value)[] options)
    {
        return (await Confirm(await Ask(command, options))).Text!;
    }

    /// <summary>
    /// Does something in the game itself.
    /// </summary>
    private async Task InGame(Action work)
    {
        // A new lobby waits for the database on another thread and lets the bot work meanwhile. The database of the tests can't do both.
        await Settle();
        await Server.WaitPost(work);
        await Settle();
    }

    #endregion

    [Test]
    [Description("The round starts out of the lobby and ends with its scores. Nothing happens before the click, or at the wrong time.")]
    public async Task StartAndEnd()
    {
        await Prepare(AdminFlags.Round);
        var round = _ticker.RoundId;
        Assert.That((await Ask("round end")).Text, Does.StartWith("No round is running"));
        Assert.That(Log.Last(), Does.Contain("refused: No round is running"));

        var card = await Ask("round start");
        Assert.That(card.Text, Is.EqualTo($"Start round {round} now? 0 of 1 players are ready."));
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));

        Assert.That((await Confirm(card)).Text, Does.StartWith($"Round {round} is running."));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(_ticker.RoundId, Is.EqualTo(round));
            Assert.That(Log[^2], Does.EndWith($"starts round {round}"));
            Assert.That(Log[^1], Does.Contain($"result: Round {round} is running."));
        }

        Assert.That((await Ask("round start")).Text, Does.StartWith("There is no lobby now"));

        // Two people ask, and the second click comes when the round is over.
        var first = await Ask("round end");
        var second = await Ask("round end");
        Assert.That(first.Text, Does.StartWith($"End round {round} now?").And.Contain("one player here"));
        Assert.That((await Confirm(first)).Text, Does.StartWith($"Round {round} is over."));
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        Assert.That(_roundEnd.IsRoundEndRequested(), "The next lobby would never open.");
        Assert.That((await Confirm(second)).Text, Does.StartWith("No round is running"));
    }

    [Test]
    [Description("An empty server is paused, so no lobby opens by itself. The card and the answer say so, and a restart opens one at once.")]
    public async Task EndOnAnEmptyServer()
    {
        await Prepare(AdminFlags.Round);
        await InGame(() => _ticker.StartRound());
        var round = _ticker.RoundId;
        var full = await Ask("round end");
        Assert.That(full.Text, Does.Contain("one player here").And.Contain("opens by itself"));

        var name = ServerSession!.Name;
        var net = Client.ResolveDependency<IClientNetManager>();
        await Set(CVars.GameAutoPauseEmpty, true);
        await Client.WaitPost(() => net.ClientDisconnect("For testing"));
        await RunTicksSync(10);
        await Settle();
        Assert.That(_timing.Paused);

        const string when = "The next lobby opens when somebody arrives, or with \"/round restart\".";
        Assert.That((await Ask("round end")).Text, Does.EndWith("and nobody is here. " + when));
        Assert.That((await Confirm(full)).Text, Is.EqualTo($"Round {round} is over. {when}"), "They left between card and click.");
        Assert.That(await Do("round restart"), Is.EqualTo($"Done. This is round {_ticker.RoundId} now."));
        Assert.That((_ticker.RoundId, _ticker.RunLevel), Is.EqualTo((round + 1, GameRunLevel.PreRoundLobby)));

        // The pool needs the client back.
        Client.SetConnectTarget(Server);
        await Client.WaitPost(() => net.ClientConnect(null!, 0, name));
        await RunTicksSync(30);
        Assert.That(Server.PlayerMan.PlayerCount, Is.EqualTo(1));
    }

    [Test]
    [Description("While a new lobby is made, no click counts. If the database gives it no number, staff can still go on afterwards.")]
    public async Task LobbyWithoutNumber()
    {
        await Prepare(AdminFlags.Round);
        var early = await Ask("round restart");
        var round = _ticker.RoundId;
        var click = new FakeInteraction(Discord)
        {
            User = PlayerDiscord,
            Channel = StaffChannel,
            Kind = ClerkInteractionKind.Button,
            Route = early.Answers.Last().Buttons.Single(b => b.Label == "Confirm").Id,
        };

        // All in one tick, as when the game waits for the number and lets others work meanwhile.
        await Settle();
        await Server.WaitPost(() =>
        {
            SEntMan.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent());
            Discord.Interact(click);
            for (var i = 0; i < 2000 && click.Text == null; i++)
            {
                _tasks.ProcessPendingTasks();
                Thread.Sleep(1);
            }
        });
        Assert.That(click.Text, Is.EqualTo(OtherRound));
        Assert.That(_ticker.RoundId, Is.EqualTo(round));

        await Settle();
        Assert.That(await Do("round restart"), Is.EqualTo($"Done. This is round {_ticker.RoundId} now."));
        Assert.That(_ticker.RoundId, Is.GreaterThan(round));
    }

    [Test]
    [Description("A restart opens a new lobby in the middle of a round.")]
    public async Task Restart()
    {
        await Prepare(AdminFlags.Round);
        await InGame(() => _ticker.StartRound());
        var round = _ticker.RoundId;

        var card = await Ask("round restart");
        Assert.That(card.Text, Does.StartWith($"Stop round {round} now").And.Contain("no closing scores"));
        Assert.That(card.Answers.Last().Buttons.First().Style, Is.EqualTo(ClerkButtonStyle.Red));
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));

        var done = await Confirm(card);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_ticker.RoundId, Is.GreaterThan(round));
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
            Assert.That(done.Text, Is.EqualTo($"Done. This is round {_ticker.RoundId} now."));
        }
    }

    [Test]
    [Description("A click in the next round does nothing, also if it could be done there.")]
    public async Task NextRound()
    {
        await Prepare(AdminFlags.Round);
        await Set(GoobCVars.DisabledGamePresets, string.Empty);
        var cards = new List<FakeInteraction>
        {
            await Ask("round start"),
            await Ask("round restart"),
            await Ask("round mode", ("mode", "Greenshift")),
        };

        await InGame(() => _ticker.RestartRound());
        var round = _ticker.RoundId;
        var mode = _ticker.Preset?.ID;
        foreach (var card in cards)
        {
            Assert.That((await Confirm(card)).Text, Is.EqualTo(OtherRound));
        }

        Assert.That((_ticker.RoundId, _ticker.RunLevel), Is.EqualTo((round, GameRunLevel.PreRoundLobby)));
        Assert.That(_ticker.Preset?.ID, Is.EqualTo(mode));

        await InGame(() => _ticker.StartRound());
        var end = await Ask("round end");
        await InGame(() => _ticker.RestartRound());
        await InGame(() => _ticker.StartRound());
        Assert.That((await Confirm(end)).Text, Is.EqualTo(OtherRound));
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
    }

    [Test]
    [Description("Three times in an hour somebody can end or restart the round, both together. Starting it is free.")]
    public async Task Limit()
    {
        await Prepare(AdminFlags.Round);
        Assert.That(await Do("round restart"), Does.StartWith("Done."));
        Assert.That(await Do("round start"), Does.Contain("is running."));
        Assert.That(await Do("round end"), Does.Contain("is over."));
        Assert.That(await Do("round restart"), Does.StartWith("Done."));

        const string refusal = "That was the last time you could end or restart the round";
        var round = _ticker.RoundId;
        Assert.That((await Ask("round restart")).Text, Does.StartWith(refusal));
        Assert.That(await Do("round start"), Does.Contain("is running."));
        Assert.That((await Ask("round end")).Text, Does.StartWith(refusal));
        Assert.That((_ticker.RoundId, _ticker.RunLevel), Is.EqualTo((round, GameRunLevel.InRound)));

        Clock.Now += TimeSpan.FromHours(1);
        Assert.That(await Do("round end"), Does.Contain("is over."));
    }

    [Test]
    [Description("A mode counts for one round, and then the usual one comes back. On Discord only the person who asks sees which it is.")]
    public async Task Mode()
    {
        await Prepare(AdminFlags.Round);
        const string usual = "Extended";
        await Set(CCVars.GameLobbyDefaultPreset, usual);
        await Set(GoobCVars.DisabledGamePresets, "Survival");
        var before = _ticker.Preset?.ID;

        Assert.That((await Ask("round mode", ("mode", "nothing_like_it"))).Text, Does.StartWith("There is no game mode called"));

        // By its other name, as in the game.
        var card = await Ask("round mode", ("mode", "greenshift"));
        Assert.That(card.Text, Does.Contain("Greenshift").And.Contain("the round of this lobby").And.Not.Contain("**"), "There is nothing to warn about.");
        Assert.That(_ticker.Preset?.ID, Is.EqualTo(before));
        var done = await Confirm(card);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(done.Text, Does.Contain("Greenshift"));
            Assert.That(Log[^1], Does.Contain("players see it as secret"));
            Assert.That(card.Acknowledged, Is.EqualTo(ClerkAck.Private));
            Assert.That(_ticker.Preset?.ID, Is.EqualTo("Greenshift"));
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby), "It must not start the round.");
        }

        await InGame(() => _ticker.StartRound());
        Assert.That(_ticker.CurrentPreset?.ID, Is.EqualTo("Greenshift"));
        card = await Ask("round mode", ("mode", "Sandbox"));
        Assert.That(card.Text, Does.Contain("the next round"));
        await Confirm(card);
        Assert.That(_ticker.CurrentPreset?.ID, Is.EqualTo("Greenshift"), "This round keeps its mode.");

        await InGame(() => _ticker.RestartRound());
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Sandbox"));
        await InGame(() => _ticker.RestartRound());
        Assert.That(_ticker.Preset?.ID, Is.EqualTo(usual), "The usual mode does not come back.");

        // The round starts between card and click, so the mode would be for another round than the card says.
        card = await Ask("round mode", ("mode", "Sandbox"));
        await InGame(() => _ticker.StartRound());
        Assert.That((await Confirm(card)).Text, Does.StartWith("The round has started or is about to."));
        Assert.That(_ticker.Preset?.ID, Is.EqualTo(usual));

        var posts = Discord.Messages.SelectMany(m => m.Versions).Select(p => p.Text).ToList();
        Assert.That(posts, Has.Some.Contain("sets the game mode of the round of this lobby"));
        Assert.That(posts, Has.None.Contain("Greenshift"));
        Assert.That(posts, Has.None.Contain("Sandbox"));
    }

    [Test]
    [Description("Modes that are switched off or don't fit the number of players can be set too, but the card warns.")]
    public async Task UnusualModes()
    {
        await Prepare(AdminFlags.Round);
        await Set(GoobCVars.DisabledGamePresets, "Survival");
        const string off = "It is switched off in the settings of the server.";

        var card = await Ask("round mode", ("mode", "survival"));
        Assert.That(card.Text, Does.Contain(off).And.Not.Contain("It needs at least"));
        Assert.That((await Confirm(card)).Text, Does.StartWith(@"Survival \(Survival\) it is"));
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Survival"));

        // The number comes from the rule of the mode.
        card = await Ask("round mode", ("mode", "Nukeops"));
        Assert.That(card.Text, Does.Match("It needs at least [0-9]+ players, and one is here now.").And.Not.Contain(off));
        await Confirm(card);
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Nukeops"));

        await InGame(() => _ticker.StartRound(true));
        Assert.That(_ticker.CurrentPreset?.ID, Is.EqualTo("Nukeops"));
    }

    [Test]
    [Description("Players read that a mode from Discord is secret, wherever the game names the mode, until the round is over. A mode set in the game shows as before.")]
    public async Task HiddenMode()
    {
        await Prepare(AdminFlags.Round);
        const string secret = "Secret Classic";
        const string about = "It's a secret to everyone.";
        await Set(CCVars.GameLobbyDefaultPreset, "Extended");
        await Set(GoobCVars.DisabledGamePresets, string.Empty);

        await InGame(() => _ticker.SetGamePreset("Sandbox"));
        await Shows("Sandbox", null);

        await Confirm(await Ask("round mode", ("mode", "Greenshift")));
        await Shows(secret, about);
        await InGame(() => _ticker.StartRound());
        Assert.That(_ticker.CurrentPreset?.ID, Is.EqualTo("Greenshift"));
        await Shows(secret, about);

        // The game sets one for the next round. This one keeps its secret.
        await InGame(() => _ticker.SetGamePreset("Sandbox", resetDelay: 1));
        await Shows(secret, about);
        await InGame(() => _ticker.RestartRound());
        await Shows("Sandbox", null);
        await InGame(() => _ticker.StartRound());

        // And the other way round: a hidden one for the next round changes nothing about what this one shows.
        await Confirm(await Ask("round mode", ("mode", "Greenshift")));
        await Shows("Sandbox", null);
        await InGame(() => _ticker.RestartRound());
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Greenshift"));
        await Shows(secret, about);

        // Afterwards the usual mode comes back and shows as ever.
        await InGame(() => _ticker.StartRound());
        await InGame(() => _ticker.EndRound());
        await InGame(() => _ticker.RestartRound());
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Extended"));
        await Shows("Extended", null);
        return;

        async Task Shows(string title, string? description)
        {
            await RunTicksSync(5);
            var client = Client.System<ClientGameTicker>();
            var lobby = client.ServerInfoBlob;
            var header = Client.System<LobbyRoundInfoSystem>().Info!.ModeTitle;
            var status = new JsonObject();
            await Server.WaitPost(() => Mock.Get(Server.ResolveDependency<IStatusHost>()).Raise(host => host.OnStatusRequest += null, status));
            using (Assert.EnterMultipleScope())
            {
                // The queue window takes it from here too.
                Assert.That(_loc.GetString(_ticker.ShownPreset!.ModeTitle), Is.EqualTo(title));
                Assert.That(header, Is.EqualTo(title));
                Assert.That(status["preset"]!.GetValue<string>(), Is.EqualTo(title));
                Assert.That(lobby, Does.Contain(title));
                if (title == secret)
                    Assert.That(lobby, Does.Not.Contain("Greenshift").IgnoreCase);
                if (description != null)
                    Assert.That(lobby, Does.Contain(description));
            }
        }
    }

    [Test]
    [Description("If a hidden mode can't start, the message to everybody does not name it either.")]
    public async Task HiddenModeCannotStart()
    {
        await Prepare(AdminFlags.Round);
        await Set(CCVars.GameLobbyFallbackEnabled, false);
        await Confirm(await Ask("round mode", ("mode", "Nukeops")));
        await InGame(() => _ticker.StartRound());
        await RunTicksSync(5);
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));

        List<string> lines = [];
        await Client.WaitPost(() => lines = Client.ResolveDependency<IUserInterfaceManager>()
            .GetUIController<ChatUIController>()
            .History
            .Select(h => FormattedMessage.RemoveMarkupPermissive(h.Msg.WrappedMessage))
            .ToList());
        Assert.That(lines, Has.Some.Contains("Failed to start Secret Classic mode!"));
        Assert.That(lines, Has.None.Contains(_loc.GetString(_ticker.FindGamePreset("Nukeops")!.ModeTitle)));
    }

    [Test]
    [Description("If the game plays another mode because the hidden one can't start, that one is hidden too, and the usual mode comes back after this round.")]
    public async Task HiddenModeFallsBack([Values] bool setInRoundBefore)
    {
        await Prepare(AdminFlags.Round);
        await Set(CCVars.GameLobbyDefaultPreset, "Sandbox");
        await Set(CCVars.GameLobbyFallbackEnabled, true);
        await Set(CCVars.GameLobbyFallbackPreset, "Greenshift");
        await Set(GoobCVars.DisabledGamePresets, string.Empty);
        await InGame(() => _ticker.SetGamePreset("Sandbox"));
        if (setInRoundBefore)
            await InGame(() => _ticker.StartRound());
        Assert.That(await Do("round mode", ("mode", "Nukeops")), Does.Contain(setInRoundBefore ? "next round" : "this lobby"));
        if (setInRoundBefore)
            await InGame(() => _ticker.RestartRound());
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Nukeops"));

        await InGame(() => _ticker.StartRound());
        await RunTicksSync(5);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(_ticker.CurrentPreset?.ID, Is.EqualTo("Greenshift"));
            Assert.That(_ticker.ShownPreset?.ID, Is.EqualTo("Secret"));
            Assert.That(Client.System<ClientGameTicker>().ServerInfoBlob, Does.Contain("Secret Classic").And.Not.Contain("Greenshift").IgnoreCase);
        }

        await InGame(() => _ticker.RestartRound());
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Sandbox"));
        Assert.That(_ticker.ShownPreset?.ID, Is.EqualTo("Sandbox"));
    }

    [Test]
    [Description("A mode that is set in the game falls back as before: the other mode is shown, and stays for one more round.")]
    public async Task OpenModeFallsBack()
    {
        await Set(CCVars.GameLobbyDefaultPreset, "Sandbox");
        await Set(CCVars.GameLobbyFallbackEnabled, true);
        await Set(CCVars.GameLobbyFallbackPreset, "Greenshift");
        await Set(GoobCVars.DisabledGamePresets, string.Empty);
        await InGame(() => _ticker.SetGamePreset("Nukeops", resetDelay: 1));
        await InGame(() => _ticker.StartRound());
        Assert.That(_ticker.ShownPreset?.ID, Is.EqualTo("Greenshift"));
        await InGame(() => _ticker.RestartRound());
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Greenshift"));
        await InGame(() => _ticker.StartRound());
        await InGame(() => _ticker.RestartRound());
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Sandbox"));
    }

    [Test]
    [Description("A mode that was played can be missing from the vote for some rounds. A hidden one must not be missing before its round is over.")]
    public async Task HiddenModeAndTheVote([Values] bool hidden)
    {
        await Prepare(AdminFlags.Round);
        await Set(GoobCVars.DisabledGamePresets, string.Empty);
        await Set(GoobCVars.PresetRoundCooldowns, "Greenshift:3,Secret:3");
        var greenshift = _ticker.FindGamePreset("Greenshift")!;
        var secret = _ticker.FindGamePreset("Secret")!;
        if (hidden)
            await Confirm(await Ask("round mode", ("mode", "Greenshift")));
        else
            await InGame(() => _ticker.SetGamePreset("Greenshift", resetDelay: 1));

        await InGame(() => _ticker.StartRound());
        Assert.That(_ticker.CurrentPreset, Is.EqualTo(greenshift));
        Assert.That(_ticker.IsPresetOnRoundCooldown(greenshift), Is.EqualTo(!hidden));
        Assert.That(_ticker.IsPresetOnRoundCooldown(secret), Is.EqualTo(hidden), "As if the secret mode were played.");

        await InGame(() => _ticker.EndRound());
        Assert.That(_ticker.IsPresetOnRoundCooldown(greenshift), "Now everybody knows.");
        Assert.That(_ticker.IsPresetOnRoundCooldown(secret), Is.False);
        await InGame(() => _ticker.RestartRound());
        Assert.That(_ticker.IsPresetOnRoundCooldown(greenshift));
    }

    [Test]
    [Description("The suggested modes are all there are, by title or other name, and only for staff. Those that are switched off say so.")]
    public async Task SuggestedModes()
    {
        await Prepare(AdminFlags.Round);
        await Set(GoobCVars.DisabledGamePresets, "extended");
        await Ask("round mode", ("mode", "nothing_like_it"));

        async Task<List<string>> Suggest(ulong user, string text)
        {
            var typed = await Interact(new FakeInteraction(Discord)
            {
                User = user,
                Channel = StaffChannel,
                Kind = ClerkInteractionKind.Suggest,
                Route = "round mode",
                Focused = "mode",
                Values = new Dictionary<string, string> { ["mode"] = text },
            });
            return typed.Suggestions!.Select(choice => choice.Name.EndsWith(", switched off") ? choice.Value + " off" : choice.Value).ToList();
        }

        Assert.That(await Suggest(PlayerDiscord, "GREENSH"), Is.EqualTo(new[] { "Greenshift" }));
        Assert.That(await Suggest(PlayerDiscord, "shittersafarideluxe"), Is.EqualTo(new[] { "Greenshift" }));
        Assert.That(await Suggest(PlayerDiscord, "extended"), Has.Member("Extended off").And.No.Member("Extended"));
        Assert.That(await Suggest(PlayerDiscord, string.Empty), Has.Count.InRange(1, 25));
        Assert.That(await Suggest(Stranger, string.Empty), Is.Empty);
    }

    [Test]
    [Description("An announcement reaches the chat exactly as the card shows it, on one line and without markup of its own.")]
    public async Task Announce()
    {
        await Prepare(AdminFlags.Admin);
        const string text = "Restart at [bold]nine[/bold], says @? again";
        var card = await Ask("server announce", ("text", "Restart at [bold]nine[/bold],\nsays <@1002> again"));
        Assert.That(card.Text, Does.Contain(ClerkText.ToDiscord(text)));
        Assert.That(await Heard(), Has.None.Contain("nine"));

        Assert.That((await Confirm(card)).Text, Is.EqualTo("I have said it to one player."));
        Assert.That(await Heard(), Has.Exactly(1).Contain(text));
        Assert.That(Log[^2], Does.EndWith(ClerkText.ToDiscord("announces: " + text)));

        Assert.That((await Ask("server announce", ("text", "\u200B"))).Text, Does.StartWith("There is nothing to read"));
        return;

        async Task<List<string>> Heard()
        {
            await RunTicksSync(5);
            List<string> lines = [];
            await Client.WaitPost(() => lines = Client.ResolveDependency<IUserInterfaceManager>()
                .GetUIController<ChatUIController>()
                .History
                .Where(h => h.Msg.Channel == ChatChannel.Server)
                .Select(h => FormattedMessage.RemoveMarkupOrThrow(h.Msg.WrappedMessage))
                .ToList());
            return lines;
        }
    }

    [Test]
    [Description("The panic bunker goes on and off. The card says if the game will change it back by itself.")]
    public async Task Bunker()
    {
        await Prepare(AdminFlags.Server);
        await Set(CCVars.PanicBunkerEnabled, false);
        await Set(CCVars.PanicBunkerMinAccountAge, 90);

        Assert.That((await Ask("server bunker", ("on", "false"))).Text, Does.StartWith("The server is open for new players already"));
        var card = await Ask("server bunker", ("on", "true"));
        Assert.That(card.Text, Does.StartWith("Close the server").And.Contain("1 h 30 min").And.Not.Contain("by itself"));
        Assert.That(Server.CfgMan.GetCVar(CCVars.PanicBunkerEnabled), Is.False);
        Assert.That((await Confirm(card)).Text, Does.StartWith("The door is shut"));
        Assert.That(Server.CfgMan.GetCVar(CCVars.PanicBunkerEnabled));

        await Set(CCVars.PanicBunkerEnableWithoutAdmins, true);
        card = await Ask("server bunker", ("on", "false"));
        Assert.That(card.Text, Does.Contain("closes again by itself"));
        Assert.That((await Confirm(card)).Text, Does.StartWith("The door is open"));
        Assert.That(Server.CfgMan.GetCVar(CCVars.PanicBunkerEnabled), Is.False);
    }

    [Test]
    [Description("The roleplay level changes for the next lobby and not for this round.")]
    public async Task Level()
    {
        await Prepare(AdminFlags.Server);
        await Set(RoleplayLevelCVars.Mode, "light");
        await InGame(() => _ticker.RestartRound());
        var now = _roleplay.Current;

        Assert.That((await Ask("server roleplay", ("level", "heavy"))).Text, Does.StartWith("There is a hole in that form"));
        Assert.That((await Ask("server roleplay", ("level", "light"))).Text, Is.EqualTo("It is set to \"always light\" already."));
        Assert.That(await Do("server roleplay", ("level", "medium")),
            Does.StartWith("The setting is now \"always medium\". A new round opened now: Medium roleplay. This round stays as it is: Light roleplay."));
        Assert.That(Server.CfgMan.GetCVar(RoleplayLevelCVars.Mode), Is.EqualTo("medium"));
        Assert.That(_roleplay.Current, Is.EqualTo(now));

        await InGame(() => _ticker.RestartRound());
        Assert.That(_roleplay.Current, Is.Not.EqualTo(now));
    }

    [Test]
    [Description("Staff come first, under the names of their accounts. Hidden staff look like players to everybody without the right Stealth.")]
    public async Task Online()
    {
        await Prepare(AdminFlags.Admin);
        await Server.AddDummySession("Quiet_Guest");
        await RunTicksSync(5);
        await Settle();
        var name = ClerkText.ToDiscord(ServerSession!.Name);

        async Task<(string Staff, string Players)> Show()
        {
            var answer = await Ask("online");
            Assert.That(answer.Acknowledged, Is.EqualTo(ClerkAck.Private));
            var card = answer.Answers.Last().Embeds.Single();
            Assert.That(card.Title, Is.EqualTo("On the server: 2"));
            var parts = card.Text!.Split("**Players");
            Assert.That(parts, Has.Length.EqualTo(2));
            return (parts[0], parts[1]);
        }

        var (staff, players) = await Show();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(staff, Does.StartWith("**Staff (1)**\n" + name));
            Assert.That(players, Does.Contain(ClerkText.ToDiscord("Quiet_Guest")).And.Not.Contain(name));
        }

        await Server.WaitPost(() => Admins.Stealth(ServerSession!));
        try
        {
            (staff, players) = await Show();
            Assert.That(staff, Does.StartWith("**Staff (0)**").And.Not.Contain(name));
            Assert.That(players, Does.Contain(name));

            await SetRights(AdminFlags.Admin | AdminFlags.Stealth);
            await Server.WaitPost(() => Admins.Stealth(ServerSession!));
            (staff, _) = await Show();
            Assert.That(staff, Does.Contain(name + ", hidden"));
        }
        finally
        {
            await Server.WaitPost(() => Admins.UnStealth(ServerSession!));
        }

        // Whoever has stepped down to play keeps their rights on Discord, but does not count as staff here.
        await Server.WaitPost(() => Admins.DeAdmin(ServerSession!));
        await RunTicksSync(5);
        try
        {
            (staff, players) = await Show();
            Assert.That(staff, Does.StartWith("**Staff (0)**"));
            Assert.That(players, Does.Contain(name));
        }
        finally
        {
            await Server.WaitPost(() => Admins.ReAdmin(ServerSession!));
        }
    }

    [Test]
    [Description("Each command needs its own right, with all others it is refused, and it only works in the staff channel.")]
    public async Task RightsAndChannel()
    {
        await LinkPlayer();
        await Set(CCVars.PanicBunkerEnabled, false);
        var round = _ticker.RoundId;
        (string Command, AdminFlags Need, (string, string)[] Options)[] all =
        [
            ("online", AdminFlags.Admin, []),
            ("round start", AdminFlags.Round, []),
            ("round end", AdminFlags.Round, []),
            ("round restart", AdminFlags.Round, []),
            ("round mode", AdminFlags.Round, [("mode", "Greenshift")]),
            ("server announce", AdminFlags.Admin, [("text", "test")]),
            ("server bunker", AdminFlags.Server, [("on", "true")]),
            ("server roleplay", AdminFlags.Server, [("level", "medium")]),
        ];

        foreach (var commands in all.GroupBy(c => c.Need))
        {
            await SetRights(AdminFlagsHelper.Everything & ~commands.Key);
            foreach (var (command, need, options) in commands)
            {
                Clock.Now += TimeSpan.FromSeconds(30);
                var refused = await Command(PlayerDiscord, command, options);
                Assert.That(refused.Text, Does.StartWith($"That needs the right \"{need}\""), command);
                Assert.That(Log.Last(), Does.Contain("refused:"), command);
            }

            await SetRights(commands.Key);
            foreach (var (command, _, options) in commands)
            {
                Clock.Now += TimeSpan.FromSeconds(30);
                var refused = await CommandIn(PlayerDiscord, OtherChannel, command, options);
                Assert.That(refused.Text, Does.StartWith("Not in here."), command);
            }
        }

        Assert.That((_ticker.RoundId, _ticker.RunLevel), Is.EqualTo((round, GameRunLevel.PreRoundLobby)));
        Assert.That(Server.CfgMan.GetCVar(CCVars.PanicBunkerEnabled), Is.False);
    }

    [Test]
    [Description("For each command: a click that was waiting does nothing after the right is gone, or after somebody used the stop switch.")]
    public async Task WaitingClicks()
    {
        await Prepare(AdminFlags.Round);
        await Set(CCVars.PanicBunkerEnabled, false);
        await Set(RoleplayLevelCVars.Mode, "light");
        await Set(GoobCVars.DisabledGamePresets, string.Empty);
        var round = _ticker.RoundId;
        var mode = _ticker.Preset?.ID;

        await Try("round start", AdminFlags.Round);
        await Try("round restart", AdminFlags.Round);
        await Try("round mode", AdminFlags.Round, ("mode", "Greenshift"));
        await Try("server announce", AdminFlags.Admin, ("text", "test"));
        await Try("server bunker", AdminFlags.Server, ("on", "true"));
        await Try("server roleplay", AdminFlags.Server, ("level", "medium"));
        Assert.That((_ticker.RoundId, _ticker.RunLevel, _ticker.Preset?.ID), Is.EqualTo((round, GameRunLevel.PreRoundLobby, mode)));
        Assert.That(Server.CfgMan.GetCVar(CCVars.PanicBunkerEnabled), Is.False);
        Assert.That(Server.CfgMan.GetCVar(RoleplayLevelCVars.Mode), Is.EqualTo("light"));
        Assert.That(Log, Has.None.Contains("result:"));

        await InGame(() => _ticker.StartRound());
        await Try("round end", AdminFlags.Round);
        Assert.That((_ticker.RoundId, _ticker.RunLevel), Is.EqualTo((round, GameRunLevel.InRound)));
        return;

        async Task Try(string command, AdminFlags need, params (string, string)[] options)
        {
            Clock.Now += TimeSpan.FromMinutes(1);
            await SetRights(need);
            var card = await Ask(command, options);
            await SetRights(AdminFlags.Fun);
            Assert.That((await Confirm(card)).Text, Does.StartWith($"That needs the right \"{need}\""), command);

            await SetRights(need);
            card = await Ask(command, options);
            await InGame(() => Clerk.SetStaffActions(false, "test"));
            Assert.That((await Confirm(card)).Text, Does.StartWith("Staff actions from Discord are switched off."), command);
            await InGame(() => Clerk.SetStaffActions(true, "test"));
        }
    }
}
