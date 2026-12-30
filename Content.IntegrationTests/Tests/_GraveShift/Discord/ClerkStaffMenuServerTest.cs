// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.Discord.Commands;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.GameTicking;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Prototypes;
using Robust.Client.UserInterface;
using Robust.Shared.Localization;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The page "Round and server" of the staff menu, in a real game. What the actions themselves do is in <see cref="ClerkRoundCommandsTest"/>.
/// </summary>
[TestOf(typeof(ClerkServerCommandSystem))]
public sealed class ClerkStaffMenuServerTest : ClerkMenuTest
{
    private const string PageName = "Round and server";
    private const string Back = "Back to round and server";
    private const string OtherRound = "That was meant for another round. I did nothing.";
    private static readonly string[] WaysBack = [Back, "Main menu"];

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        InLobby = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly ILocalizationManager _loc = default!;

    #region Helpers

    private async Task<FakeInteraction> OpenPage()
    {
        // Not more than the bot allows in five minutes.
        Clock.Now += TimeSpan.FromSeconds(30);
        var page = await ClickIn(await OpenMenu(), PageName);
        Assert.That(page.Acknowledged, Is.EqualTo(ClerkAck.Update));
        CheckLimits(page);
        return page;
    }

    /// <summary>
    /// Presses a button of the page and then "Confirm".
    /// </summary>
    private async Task<FakeInteraction> Do(string label)
    {
        var done = await ClickIn(await ClickIn(await OpenPage(), label), "Confirm");
        CheckLimits(done);
        Assert.That(Labels(done), Is.EqualTo(WaysBack), done.Text);
        return done;
    }

    private static List<string> Grey(FakeInteraction page)
    {
        return page.Answers.Last().Buttons.Where(b => b.Disabled).Select(b => b.Label).ToList();
    }

    /// <summary>
    /// Does something in the game itself.
    /// </summary>
    private async Task InGame(Action work)
    {
        await Settle();
        await Server.WaitPost(work);
        await Settle();
    }

    #endregion

    #region Rights

    [Test]
    [Description("Everybody sees only the buttons for which they have the right. Without any of the three rights there is no such page.")]
    public async Task ButtonsByRight()
    {
        await Prepare();
        await Set(CCVars.PanicBunkerEnabled, false);
        var all = await OpenPage();
        Assert.That(all.Answers.Last().Buttons.Where(b => b.StartsRow).Select(b => b.Label),
            Is.EqualTo(new[] { "Who is online", "Start the round", "Keep new players out", "Refresh" }));

        await GiveRights(Staff, AdminFlags.Admin);
        var page = await OpenPage();
        Assert.That(Labels(page), Is.EqualTo(new[] { "Who is online", "Announcement", "Refresh", "Main menu" }));
        Assert.That(page.Text, Does.Not.Contain("new players"));

        await GiveRights(Staff, AdminFlags.Round);
        page = await OpenPage();
        Assert.That(Labels(page),
            Is.EqualTo(new[] { "Start the round", "End the round", "Restart the round", "Next game mode", "Refresh", "Main menu" }));

        await GiveRights(Staff, AdminFlags.Server);
        page = await OpenPage();
        Assert.That(Labels(page),
            Is.EqualTo(new[] { "Keep new players out", "Let new players in", "Roleplay level", "Refresh", "Main menu" }));

        await GiveRights(Staff, AdminFlags.Moderator);
        Assert.That(Labels(await OpenMenu()), Does.Not.Contain(PageName));
        var refused = await ClickIn(all, "Refresh");
        Assert.That(refused.Answers, Is.Empty);
        Assert.That(refused.FollowUps.Single().Post.Text, Does.StartWith("That needs one of these rights"));
    }

    [Test]
    [Description("The message in the channel opens the page too, for the person who clicked and nobody else.")]
    public async Task FromTheChannel()
    {
        await Prepare(AdminFlags.Round);
        var panel = Sent(StaffChannel).Single(m => m.Post.Buttons.Any(b => b.Label == PageName));
        var id = panel.Post.Buttons.Single(b => b.Label == PageName).Id;
        var page = await Click(StaffDiscord, id, message: panel.Id);
        Assert.That(page.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(Labels(page), Does.Contain("Start the round"));
        Assert.That(panel.Versions, Has.Count.EqualTo(1));

        await GiveRights(Staff, AdminFlags.Moderator);
        var refused = await Click(StaffDiscord, id, message: panel.Id);
        Assert.That(refused.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(refused.Text, Does.StartWith("That needs one of these rights"));
    }

    [Test]
    [Description("Each button of an old page needs its own right when it is pressed, and each waiting card when it is confirmed.")]
    public async Task RightIsGone()
    {
        await Prepare();
        await Set(CCVars.PanicBunkerEnabled, false);
        await Set(RoleplayLevelCVars.Mode, "light");
        await Set(GoobCVars.DisabledGamePresets, string.Empty);
        var page = await OpenPage();
        var modes = await ClickIn(page, "Next game mode");
        var aboutMode = await Choose(modes, "Greenshift (Greenshift)");
        var levels = await ClickIn(page, "Roleplay level");
        var form = await ClickIn(page, "Announcement");
        var card = await ClickIn(page, "Restart the round");
        var round = _ticker.RoundId;
        var mode = _ticker.Preset?.ID;
        var said = Log.Count;

        await GiveRights(Staff, AdminFlags.Fun);
        (string Name, AdminFlags Need, Func<Task<FakeInteraction>> Try)[] all =
        [
            ("online", AdminFlags.Admin, () => ClickIn(page, "Who is online")),
            ("announce", AdminFlags.Admin, () => Submit(form, ("text", "test"))),
            ("start", AdminFlags.Round, () => ClickIn(page, "Start the round")),
            ("end", AdminFlags.Round, () => ClickIn(page, "End the round")),
            ("restart", AdminFlags.Round, () => ClickIn(page, "Restart the round")),
            ("modes", AdminFlags.Round, () => ClickIn(page, "Next game mode")),
            ("mode", AdminFlags.Round, () => Choose(modes, "Greenshift (Greenshift)")),
            ("set mode", AdminFlags.Round, () => ClickIn(aboutMode, "Set for this round")),
            ("bunker", AdminFlags.Server, () => ClickIn(page, "Keep new players out")),
            ("levels", AdminFlags.Server, () => ClickIn(page, "Roleplay level")),
            ("level", AdminFlags.Server, () => ClickIn(levels, "Medium")),
        ];
        foreach (var (name, need, attempt) in all)
        {
            var refused = await attempt();
            var text = name == "online" ? refused.Text : refused.FollowUps.Single().Post.Text;
            Assert.That(text, Does.StartWith($"That needs the right \"{need}\""), name);
            Assert.That(refused.Answers, name == "online" ? Has.Count.EqualTo(1) : Is.Empty, name);
            Assert.That(Log.Last(), Does.Contain("refused:"), name);
        }

        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("That needs the right \"Round\""));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Log.Skip(said), Has.All.Contains("refused:"));
            Assert.That((_ticker.RoundId, _ticker.RunLevel, _ticker.Preset?.ID), Is.EqualTo((round, GameRunLevel.PreRoundLobby, mode)));
            Assert.That(Server.CfgMan.GetCVar(CCVars.PanicBunkerEnabled), Is.False);
            Assert.That(Server.CfgMan.GetCVar(RoleplayLevelCVars.Mode), Is.EqualTo("light"));
        }
    }

    [Test]
    [Description("The stop switch stops the page, its buttons and the cards that wait. Afterwards an old page works again.")]
    public async Task StopSwitch()
    {
        await Prepare();
        const string stopped = "Staff actions from Discord are switched off.";
        var page = await OpenPage();
        var card = await ClickIn(page, "Restart the round");
        var round = _ticker.RoundId;
        await InGame(() => Clerk.SetStaffActions(false, "test"));
        foreach (var label in new[] { "Refresh", "Start the round", "Next game mode", "Roleplay level" })
        {
            Assert.That((await ClickIn(page, label)).FollowUps.Single().Post.Text, Does.StartWith(stopped), label);
        }

        Assert.That((await ClickIn(page, "Who is online")).Text, Does.StartWith(stopped));
        var late = await ClickIn(card, "Confirm");
        Assert.That(late.Text, Does.StartWith(stopped));
        Assert.That(Labels(late), Is.EqualTo(WaysBack));
        Assert.That(_ticker.RoundId, Is.EqualTo(round));

        await InGame(() => Clerk.SetStaffActions(true, "test"));
        Assert.That((await ClickIn(page, "Refresh")).Text, Does.StartWith("**Round and server.**"));
    }

    [Test]
    [Description("Ids that nobody could have clicked lead to a plain answer and never to an error or an action.")]
    public async Task ForgedIds()
    {
        await Prepare();
        await Set(CCVars.PanicBunkerEnabled, false);
        var mode = _ticker.Preset?.ID;
        foreach (var id in new[] { "nc:staff-bunker", "nc:staff-bunker:maybe", "nc:staff-level", "nc:staff-level:heavy" })
        {
            var answer = await Click(StaffDiscord, id);
            Assert.That(answer.Text, Does.StartWith("There is a hole in that form."), id);
            Assert.That(Labels(answer), Is.EqualTo(WaysBack), id);
        }

        var unknown = await Choose(StaffDiscord, "nc:staff-mode", StaffChannel, "**nothing** <@1>");
        Assert.That(unknown.Text, Does.StartWith("There is no game mode called").And.Not.Contain("**nothing**").And.Not.Contain("<@1>"));
        Assert.That(Labels(unknown), Is.EqualTo(WaysBack.Prepend("Other game modes")));
        Assert.That((await Choose(StaffDiscord, "nc:staff-mode", StaffChannel)).Text, Does.StartWith("There is no game mode called"));
        foreach (var id in new[] { "nc:staff-mode-set", "nc:staff-mode-set:**nothing**" })
        {
            var none = await Click(StaffDiscord, id);
            Assert.That(none.Text, Does.StartWith("There is no game mode called").And.Not.Contain("**nothing**"), id);
            Assert.That(Labels(none), Is.EqualTo(WaysBack), id);
        }

        foreach (var page in new[] { "-5", "9999999999999", "x" })
        {
            var modes = await Click(StaffDiscord, $"nc:staff-modes:{page}");
            Assert.That(modes.Answers.Last().Menus, Has.Count.EqualTo(3), page);
            CheckLimits(modes);
        }

        // In a channel that is not for staff, no id is of any use.
        Assert.That((await Click(StaffDiscord, "nc:staff-round-restart", OtherChannel)).FollowUps.Single().Post.Text, Does.StartWith("Not in here."));
        Assert.That((_ticker.Preset?.ID, Server.CfgMan.GetCVar(CCVars.PanicBunkerEnabled)), Is.EqualTo((mode, false)));
        Assert.That(Log, Has.None.Contains("result:"));
    }

    #endregion

    #region The round

    [Test]
    [Description("The round goes from lobby to lobby by buttons, each with a card and the log of the command. What can't be done now is grey.")]
    public async Task StartEndRestart()
    {
        await Prepare(AdminFlags.Round);
        var round = _ticker.RoundId;
        var lobby = await OpenPage();
        Assert.That(lobby.Text, Is.EqualTo($"**Round and server.** Round {round} is still in the lobby."));
        Assert.That(Grey(lobby), Is.EqualTo(new[] { "End the round" }));

        var card = await ClickIn(lobby, "Start the round");
        Assert.That(card.Acknowledged, Is.EqualTo(ClerkAck.Update));
        Assert.That(card.Text, Is.EqualTo($"Start round {round} now? 0 of 1 players are ready."));
        Assert.That(Labels(card), Is.EqualTo(new[] { "Confirm", "Cancel" }.Concat(WaysBack)));
        var cancelled = await ClickIn(card, "Cancel");
        Assert.That(cancelled.Text, Does.StartWith("Nothing happened."));
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
        Assert.That((await ClickIn(cancelled, Back)).Text, Is.EqualTo(lobby.Text));

        Assert.That((await Do("Start the round")).Text, Does.StartWith($"Round {round} is running."));
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(Log[^2], Does.EndWith($"starts round {round}"));
        Assert.That(Log[^1], Does.Contain($"result: Round {round} is running."));

        var running = await OpenPage();
        Assert.That(running.Text, Does.StartWith($"**Round and server.** Round {round} has been running for "));
        Assert.That(Grey(running), Is.EqualTo(new[] { "Start the round" }));

        // The page from the lobby is still open.
        var late = await ClickIn(lobby, "Start the round");
        Assert.That(late.Text, Does.StartWith("There is no lobby now"));
        Assert.That(Labels(late), Is.EqualTo(WaysBack));

        Assert.That((await Do("End the round")).Text, Does.StartWith($"Round {round} is over."));
        var over = await OpenPage();
        Assert.That(over.Text, Is.EqualTo($"**Round and server.** Round {round} is over."));
        Assert.That(Grey(over), Is.EqualTo(new[] { "Start the round", "End the round" }));

        Assert.That((await Do("Restart the round")).Text, Is.EqualTo($"Done. This is round {_ticker.RoundId} now."));
        Assert.That((_ticker.RoundId, _ticker.RunLevel), Is.EqualTo((round + 1, GameRunLevel.PreRoundLobby)));
        Assert.That(Log[^2], Does.EndWith($"restarts at round {round}"));
    }

    [Test]
    [Description("A card from the round before does nothing in this one, and leads back to the page.")]
    public async Task CardOfLastRound()
    {
        await Prepare(AdminFlags.Round);
        await Set(GoobCVars.DisabledGamePresets, string.Empty);
        var page = await OpenPage();
        FakeInteraction[] cards =
        [
            await ClickIn(page, "Start the round"),
            await ClickIn(page, "Restart the round"),
            await AskForMode("Greenshift"),
        ];
        await InGame(() => _ticker.RestartRound());
        var round = _ticker.RoundId;
        var mode = _ticker.Preset?.ID;
        foreach (var card in cards)
        {
            var late = await ClickIn(card, "Confirm");
            Assert.That(late.Text, Is.EqualTo(OtherRound));
            Assert.That(Labels(late), Is.EqualTo(WaysBack));
        }

        Assert.That((_ticker.RoundId, _ticker.RunLevel, _ticker.Preset?.ID), Is.EqualTo((round, GameRunLevel.PreRoundLobby, mode)));
    }

    [Test]
    [Description("Restarts from the menu and from the slash command count together. An owner has no limit here either.")]
    public async Task SharedLimit()
    {
        await Prepare(AdminFlags.Round);
        await Do("Restart the round");
        await Do("Restart the round");
        Clock.Now += TimeSpan.FromSeconds(30);
        Assert.That((await ClickIn(await Command(StaffDiscord, "round restart"), "Confirm")).Text, Does.StartWith("Done."));

        var round = _ticker.RoundId;
        var refused = await ClickIn(await OpenPage(), "Restart the round");
        Assert.That(refused.Text, Does.StartWith("That was the last time you could end or restart the round"));
        Assert.That(Labels(refused), Is.EqualTo(WaysBack));
        Assert.That(_ticker.RoundId, Is.EqualTo(round));

        await Set(ClerkCVars.OwnerIds, StaffDiscord.ToString());
        Assert.That((await Do("Restart the round")).Text, Does.StartWith("Done."));
    }

    #endregion

    #region The game mode

    /// <summary>
    /// Opens the page about a mode and presses the button that asks for it.
    /// </summary>
    private async Task<FakeInteraction> AskForMode(string mode, string button = "Set for this round")
    {
        return await ClickIn(await ReadMode(mode), button);
    }

    private async Task<FakeInteraction> ReadMode(string mode)
    {
        Clock.Now += TimeSpan.FromSeconds(30);
        var page = await Choose(StaffDiscord, "nc:staff-mode:0", StaffChannel, mode);
        CheckLimits(page);
        return page;
    }

    /// <summary>
    /// The modes of the game, without those that only exist for tests.
    /// </summary>
    private List<GamePresetPrototype> Modes()
    {
        return Server.ProtoMan.EnumeratePrototypes<GamePresetPrototype>().Where(m => !Pair.IsTestPrototype(m)).ToList();
    }

    [Test]
    [Description("One message without pages has every mode exactly once, in lists by kind, with a short description. Those that are switched off stand last.")]
    public async Task ModesInOneMessage()
    {
        await Prepare(AdminFlags.Round);
        await Set(GoobCVars.DisabledGamePresets, "Extended,Traitor");
        var all = Server.ProtoMan.EnumeratePrototypes<GamePresetPrototype>().Select(m => m.ID).ToList();
        Assert.That(all, Has.Count.GreaterThan(25), "The test needs more than fits into one list.");

        var page = await ClickIn(await OpenPage(), "Next game mode");
        CheckLimits(page);
        Assert.That(Labels(page), Is.EqualTo(WaysBack));
        Assert.That(page.Text, Does.StartWith("**Which game mode should come next?**").And.Not.Contain("not fit in here"));
        var lists = page.Answers.Last().Menus;
        Assert.That(lists.Select(l => l.Placeholder),
            Is.EqualTo(new[]
            {
                "Mixed: several threats, often picked by the game",
                "One main threat, or a fixed pair",
                "Calm or special: no antagonists at the start",
            }));

        var found = lists.SelectMany(l => l.Options).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(found.Select(o => o.Value), Is.EquivalentTo(all));
            Assert.That(found.Select(o => o.Label), Is.Unique);
            Assert.That(found, Has.None.Matches<ClerkMenuOption>(o => o.Chosen), "It would name the mode that is set.");
            Assert.That(lists[0].Options.Select(o => o.Value), Is.SupersetOf(new[] { "TheGhost", "SecretPlusMid", "Dynamic", "AllAtOnce" }));
            Assert.That(lists[1].Options.Select(o => o.Value), Is.SupersetOf(new[] { "Nukeops", "NukeTraitor", "Zombie", "Traitor" }));
            Assert.That(lists[2].Options.Select(o => o.Value), Is.SupersetOf(new[] { "Extended", "Greenshift", "Deathmatch" }));
            Assert.That(lists[1].Options.Last().Label, Is.EqualTo("Traitor (Traitor), switched off"));
            Assert.That(lists[2].Options.Last().Label, Is.EqualTo("Extended (Extended), switched off"));
            Assert.That(found.Count(o => o.Label.Contains("switched off")), Is.EqualTo(2));
            Assert.That(found.Single(o => o.Value == "Greenshift").Description, Is.EqualTo(_loc.GetString("greenshift-description")));

            // If a mode has no description in the game, its key would be of no use to anybody.
            Assert.That(found.Select(o => o.Description ?? string.Empty), Has.None.Contains("-description"));
        }

        Assert.That((await ClickIn(page, Back)).Text, Does.StartWith("**Round and server.**"));
    }

    [Test]
    [Description("New modes without a kind are not lost, and however many there are, Discord takes the message.")]
    public async Task ManyModes()
    {
        await Server.WaitAssertion(() =>
        {
            var known = Modes().Select(m => new ClerkMenuOption(m.ID, m.ID)).ToList();
            foreach (var more in new[] { 1, 11, 30, 100 - known.Count, 101 - known.Count, 300 })
            {
                var modes = known.Concat(Enumerable.Range(0, more).Select(i => new ClerkMenuOption($"New {i}", $"NewMode{i}"))).ToList();
                var lists = ClerkGameModes.MakeLists("staff-mode", modes);
                var shown = lists.SelectMany(l => l.Options).Select(o => o.Value).ToList();
                Assert.That(shown, Is.Unique);
                Assert.That(shown, Has.Count.EqualTo(Math.Min(modes.Count, 100)), $"{more} more");
                Assert.That(lists.Select(l => l.Placeholder), Is.Unique);
                Assert.DoesNotThrow(() => NetCordMapping.ToEdit(new ClerkPost("a")
                {
                    Menus = lists,
                    Buttons = [new ClerkButton("nc:a", "a"), new ClerkButton("nc:b", "b")],
                }));
            }

            Assert.That(ClerkGameModes.KindOf("NewMode"), Is.EqualTo(ClerkModeKind.Mixed));
            Assert.That(ClerkGameModes.MakeLists("staff-mode", []), Is.Empty);
        });
    }

    [Test]
    [Description("A choice opens a page about the mode. It sets nothing, asks nothing and is not in the staff log, and it does not run out.")]
    public async Task PageAboutAMode()
    {
        await Prepare(AdminFlags.Round);
        await Set(GoobCVars.DisabledGamePresets, string.Empty);
        var mode = _ticker.Preset?.ID;
        var start = await OpenPage();
        var said = Log.Count;
        var list = await ClickIn(start, "Next game mode");
        var page = await Choose(list, "Greenshift (Greenshift)");
        CheckLimits(page);
        Assert.That(page.Acknowledged, Is.EqualTo(ClerkAck.Update));
        Assert.That(page.Text, Does.StartWith(@"**Greenshift \(Greenshift\)**" + "\n").And.Not.Contain("switched off"));
        Assert.That(page.Text, Does.EndWith("**Players:** there is no minimum. One is on the server now."));
        Assert.That(Labels(page), Is.EqualTo(new[] { "Set for this round", "Other game modes" }.Concat(WaysBack)));
        Assert.That((await ClickIn(page, "Other game modes")).Answers.Last().Menus, Has.Count.EqualTo(3));
        Assert.That(_ticker.Preset?.ID, Is.EqualTo(mode));
        Assert.That(Log.Skip(said), Is.Empty);

        // The page is still good for its button much later.
        Clock.Now += TimeSpan.FromHours(3);
        var card = await ClickIn(page, "Set for this round");
        Assert.That(card.Text, Does.StartWith(@"Play Greenshift \(Greenshift\) in the round of this lobby?"));
        Assert.That(Labels(card), Is.EqualTo(new[] { "Confirm", "Cancel" }.Concat(WaysBack)));
        Assert.That(_ticker.Preset?.ID, Is.EqualTo(mode));
        Assert.That(Log[^1], Does.EndWith("used \"staff-mode-set\"."));

        await InGame(() => _ticker.StartRound());
        Assert.That(Labels(await ReadMode("Greenshift")).First(), Is.EqualTo("Set for the next round"));
        Assert.That((await AskForMode("Greenshift", "Set for the next round")).Text, Does.Contain("in the next round?"));
    }

    [Test]
    [Description("The numbers of players come from the game, and are the same as on the card. A mode that is switched off says so.")]
    public async Task PlayersOfAMode()
    {
        await Prepare(AdminFlags.Round);
        await Set(GoobCVars.DisabledGamePresets, "Nukeops");
        var few = await ReadMode("Nukeops");
        Assert.That(few.Text, Does.Contain("It is switched off in the settings of the server."));
        var card = await ClickIn(few, "Set for this round");
        const string needs = "**It needs at least ";
        Assert.That(card.Text, Does.Contain(needs));
        var needed = card.Text!.Split(needs)[1].Split(' ')[0];
        Assert.That(needed, Is.Not.EqualTo("0"));
        Assert.That(few.Text,
            Does.EndWith($"**Players:** at least {needed} should be ready at the start. One is on the server now, which is too few."));

        const string deathmatch = "**Players:** there is no minimum, and it is meant for at most 15. ";
        Assert.That((await ReadMode("Deathmatch")).Text, Does.EndWith(deathmatch + "One is on the server now."));
        await Server.AddDummySessions(15);
        Assert.That((await ReadMode("Deathmatch")).Text, Does.EndWith(deathmatch + "16 are on the server now, which is too many."));
        await Server.RemoveAllDummySessions();
    }

    [Test]
    [Description("Messages from before the update had pages. Their buttons show everything, and their list opens the page about the mode.")]
    public async Task OldMessageWithPages()
    {
        await Prepare(AdminFlags.Round);
        var now = await ClickIn(await OpenPage(), "Next game mode");
        var old = await Click(StaffDiscord, "nc:staff-modes:1");
        CheckLimits(old);
        Assert.That(old.Text, Is.EqualTo(now.Text));
        Assert.That(old.Answers.Last().Menus.SelectMany(m => m.Options), Is.EqualTo(now.Answers.Last().Menus.SelectMany(m => m.Options)));

        var mode = _ticker.Preset?.ID;
        var page = await Choose(StaffDiscord, "nc:staff-mode", StaffChannel, "Greenshift");
        Assert.That(page.Text, Does.StartWith(@"**Greenshift \(Greenshift\)**"));
        Assert.That(Labels(page), Does.Contain("Set for this round").And.Not.Contain("Confirm"));
        Assert.That(_ticker.Preset?.ID, Is.EqualTo(mode));
    }

    [Test]
    [Description("Every mode of the game has its detailed text, short enough for the page.")]
    public async Task EveryModeHasItsText()
    {
        await Prepare(AdminFlags.Round);
        var modes = Modes();
        Assert.That(modes, Is.Not.Empty);
        using (Assert.EnterMultipleScope())
        {
            foreach (var mode in modes)
            {
                var page = await ReadMode(mode.ID);
                Assert.That(page.Text, Does.Contain("**Players:**"), mode.ID);
                if (!_loc.TryGetString($"clerk-mode-about-{mode.ID.ToLowerInvariant()}", out var text))
                {
                    Assert.That(page.Text, Does.Contain("I have no description of this mode yet."), mode.ID);
                    Assert.Fail($"{mode.ID} has no text.");
                    continue;
                }

                Assert.That(text, Has.Length.LessThanOrEqualTo(1100), mode.ID);
                Assert.That(text, Does.StartWith("**What happens:**"), mode.ID);
                Assert.That(page.Text, Does.Contain(text), mode.ID);
            }
        }
    }

    [Test]
    [Description("A mode is chosen on its page. Neither the staff log nor any page of the menu names it, to other staff or to the same person.")]
    public async Task ModeStaysHidden()
    {
        await Prepare();
        await Set(CCVars.GameLobbyDefaultPreset, "Extended");
        await Set(GoobCVars.DisabledGamePresets, string.Empty);
        await InGame(() => _ticker.SetGamePreset("Extended"));
        var before = await ShowModes();

        var card = await AskForMode("Greenshift");
        Assert.That(card.Acknowledged, Is.EqualTo(ClerkAck.Update), "The list is private, so the card is too.");
        Assert.That(card.Text, Does.Contain("Greenshift").And.Contain("the round of this lobby"));
        var done = await ClickIn(card, "Confirm");
        Assert.That(done.Text, Does.Contain("Greenshift"));
        Assert.That(Labels(done), Is.EqualTo(WaysBack));
        Assert.That(_ticker.Preset?.ID, Is.EqualTo("Greenshift"));
        Assert.That(Log[^2], Does.EndWith("sets the game mode of the round of this lobby"));
        Assert.That(await ShowModes(), Is.EqualTo(before), "Neither the lists nor the pages show a difference.");

        await NamesNoMode();
        await InGame(() => _ticker.StartRound());
        Assert.That(_ticker.CurrentPreset?.ID, Is.EqualTo("Greenshift"));
        await NamesNoMode();
        Assert.That(await ShowModes(), Is.EqualTo(before));
        Assert.That(Discord.Messages.SelectMany(m => m.Versions).Select(p => p.Text), Has.None.Contain("Greenshift"));
        return;

        async Task NamesNoMode()
        {
            var page = await OpenPage();
            var title = _loc.GetString(_ticker.FindGamePreset("Greenshift")!.ModeTitle);
            foreach (var text in Labels(page).Append(page.Text!))
            {
                Assert.That(text, Does.Not.Contain("Greenshift").IgnoreCase.And.Not.Contain(title).IgnoreCase);
            }
        }

        async Task<(string, string)> ShowModes()
        {
            var modes = await ClickIn(await OpenPage(), "Next game mode");
            var pages = new List<string?>();
            foreach (var mode in new[] { "Greenshift", "Extended" })
            {
                pages.Add((await ReadMode(mode)).Text);
            }

            return (string.Join('\n', pages.Prepend(modes.Text)), string.Join('\n', modes.Answers.Last().Menus.SelectMany(m => m.Options)));
        }
    }

    #endregion

    #region The server

    [Test]
    [Description("The list of who is online opens below the page, only for this person, and the staff log says so.")]
    public async Task Online()
    {
        await Prepare(AdminFlags.Admin);
        var page = await OpenPage();
        var list = await ClickIn(page, "Who is online");
        CheckLimits(list);
        Assert.That(list.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(list.Answers.Last().Embeds.Single().Title, Is.EqualTo("On the server: 1"));
        Assert.That(Log[^1], Does.Contain("Boss").And.EndsWith("used \"staff-online\"."));

        Clock.Now += TimeSpan.FromSeconds(30);
        var command = await Command(StaffDiscord, "online");
        Assert.That(list.Answers.Last().Embeds.Single().Text, Is.EqualTo(command.Answers.Last().Embeds.Single().Text));
    }

    [Test]
    [Description("An announcement is typed into a form, shown on a card, and only said after the second click.")]
    public async Task Announce()
    {
        await Prepare(AdminFlags.Admin);
        var page = await OpenPage();
        var form = await ClickIn(page, "Announcement");
        Assert.DoesNotThrow(() => NetCordMapping.ToForm(form.Form!));
        var empty = await Submit(form, ("text", "\u200B"));
        Assert.That(empty.Text, Does.StartWith("There is nothing to read"));
        Assert.That(Labels(empty), Is.EqualTo(WaysBack));

        const string text = "Restart at **seven**, says @? again";
        var card = await Submit(form, ("text", "Restart at **seven**,\nsays <@1002> again"));
        CheckLimits(card);
        Assert.That(card.Text, Does.Contain(ClerkText.ToDiscord(text)));
        Assert.That(await Heard(), Has.None.Contain("seven"));
        Assert.That((await ClickIn(card, "Confirm")).Text, Is.EqualTo("I have said it to one player."));
        Assert.That(await Heard(), Has.Exactly(1).Contain(text));
        Assert.That(Log[^2], Does.EndWith(ClerkText.ToDiscord("announces: " + text)));

        card = await Submit(form, ("text", new string('*', 1000)));
        CheckLimits(card);
        var cancelled = await ClickIn(card, "Cancel");
        CheckLimits(cancelled);
        Assert.That(cancelled.Text, Does.StartWith("Nothing happened.").And.Contain(@"\*\*\*"));
        Assert.That(Labels(cancelled), Is.EqualTo(WaysBack.Prepend("Write it again")));
        Assert.That((await ClickIn(cancelled, "Write it again")).Form?.Id, Is.EqualTo(form.Form!.Id));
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
    [Description("The door for new players and the roleplay level change by buttons. The one that is in force is grey, also if the page is old.")]
    public async Task BunkerAndLevel()
    {
        await Prepare(AdminFlags.Server);
        await Set(CCVars.PanicBunkerEnabled, false);
        await Set(RoleplayLevelCVars.Mode, "light");
        var old = await OpenPage();
        Assert.That(old.Text, Does.EndWith("The door is open for new players. Roleplay level of the next rounds: always light."));
        Assert.That(Grey(old), Is.EqualTo(new[] { "Let new players in" }));
        Assert.That((await Do("Keep new players out")).Text, Does.StartWith("The door is shut"));
        Assert.That(Server.CfgMan.GetCVar(CCVars.PanicBunkerEnabled));
        Assert.That(Log[^2], Does.EndWith("closes the server for new players"));
        Assert.That(Grey(await ClickIn(old, "Refresh")), Is.EqualTo(new[] { "Keep new players out" }));
        Assert.That((await ClickIn(old, "Keep new players out")).Text, Does.StartWith("The server is closed for new players already"));
        Assert.That((await Do("Let new players in")).Text, Does.StartWith("The door is open"));
        Assert.That(Server.CfgMan.GetCVar(CCVars.PanicBunkerEnabled), Is.False);

        var levels = await ClickIn(await OpenPage(), "Roleplay level");
        CheckLimits(levels);
        Assert.That(levels.Text, Does.Contain("It is set to \"always light\" now."));
        Assert.That(Labels(levels), Is.EqualTo(new[] { "Light", "Medium", "By schedule", Back, "Main menu" }));
        Assert.That(Grey(levels), Is.EqualTo(new[] { "Light" }));
        var done = await ClickIn(await ClickIn(levels, "By schedule"), "Confirm");
        Assert.That(done.Text, Does.StartWith("The setting is now \"by schedule\"."));
        Assert.That(Labels(done), Is.EqualTo(WaysBack));
        Assert.That(Server.CfgMan.GetCVar(RoleplayLevelCVars.Mode), Is.EqualTo("schedule"));
        Assert.That(Log[^2], Does.EndWith(ClerkText.ToDiscord("sets the roleplay level of the next rounds to \"by schedule\"")));
        Assert.That((await ClickIn(levels, "By schedule")).Text, Is.EqualTo("It is set to \"by schedule\" already."));
        Assert.That((await OpenPage()).Text, Does.EndWith("Roleplay level of the next rounds: by schedule."));
    }

    #endregion
}
