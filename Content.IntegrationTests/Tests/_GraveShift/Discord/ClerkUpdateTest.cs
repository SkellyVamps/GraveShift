// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Updates;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Updates;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;
using Robust.Shared.Log;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// The cards for new versions of the server on Discord. Version 41 runs. GitHub, the start script and Discord are made up.
/// </summary>
[TestOf(typeof(ClerkUpdateSystem))]
public sealed class ClerkUpdateTest : UpdateSystemTest
{
    private const string InstallLabel = "Install";
    private const string CancelLabel = "Cancel the update";
    private const string Link = "All changes on GitHub";

    [SidedDependency(Side.Server)] private readonly ClerkUpdateSystem _cardSystem = default!;

    private List<FakeMessage> Cards => Sent(UpdateChannel);

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await ForgetCards();
        await SetRights(AdminFlags.Server);
        await LinkPlayer();
        await Set(UpdateCVars.Channel, UpdateChannel.ToString());
        await Settle();
    }

    public override async Task DoTeardown()
    {
        await base.DoTeardown();
        await ForgetCards();
    }

    #region Helpers

    /// <summary>
    /// What the bot keeps in memory is gone, as after a restart. The files stay.
    /// </summary>
    private async Task ForgetCards()
    {
        await Server.WaitPost(() =>
        {
            var field = typeof(ClerkUpdateSystem).GetField("_cards", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ((IDictionary) field.GetValue(_cardSystem)!).Clear();
            typeof(ClerkUpdateSystem).GetField("_places", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_cardSystem, null);
        });
    }

    /// <summary>
    /// The whole program starts again: the updates, and the bot with a new login.
    /// </summary>
    private async Task Restart()
    {
        await Server.WaitPost(() => Discord.SetState(ClerkState.Connecting));
        await Settle();
        await ForgetCards();
        await Boot();
        await Server.WaitPost(() => Discord.SetState(ClerkState.Ready));
        await Rest();
        await LetPass();
    }

    /// <summary>
    /// So much time that every card may be changed.
    /// </summary>
    private async Task LetPass(int seconds = 21)
    {
        await Step(TimeSpan.FromSeconds(seconds));
        await Pass(TimeSpan.Zero);
        await Rest();
    }

    private static string All(FakeMessage message)
    {
        var embed = message.Post.Embeds.Single();
        return string.Join('\n', embed.Fields.Select(f => $"{f.Name}: {f.Value}").Prepend(embed.Text).Prepend(embed.Title));
    }

    /// <summary>
    /// The text as it can be read, without the signs that keep Discord from formatting it.
    /// </summary>
    private static string Plain(string? text) => text?.Replace("\\", "") ?? "";

    private static string State(FakeMessage message) => Plain(message.Post.Embeds.Single().Text);

    private static List<string> Labels(FakeMessage message) => message.Post.Buttons.Select(b => b.Label).ToList();

    private static ClerkButton Button(FakeMessage message, string label) => message.Post.Buttons.Single(b => b.Label == label);

    private async Task<FakeInteraction> Press(FakeMessage card, string label, ulong user = PlayerDiscord)
    {
        var click = await Click(user, Button(card, label).Id, card.Channel, card.Id);
        await Rest();
        return click;
    }

    private async Task<FakeInteraction> Confirm(FakeInteraction asked, ulong? user = null)
    {
        var click = await ClickIn(asked, "Confirm", user);
        await Rest();
        return click;
    }

    /// <summary>
    /// Version 42 is out and has a card.
    /// </summary>
    private async Task<FakeMessage> MakeCard(Action<JsonObject>? change = null)
    {
        Publish(Next, change: change);
        await Boot();
        await LetPass();
        return Cards.Single();
    }

    private async Task<FakeMessage> MakeReadyCard()
    {
        var card = await MakeCard();
        var answer = await Confirm(await Press(card, InstallLabel));
        Assert.That(Plain(answer.Text), Does.StartWith("graveshift-42 is approved."));
        AssertReady(Next);
        await LetPass();
        return card;
    }

    /// <summary>
    /// Where the bot has written down that the card is.
    /// </summary>
    private ClerkUpdateSystem.Place Place(UpdateVersion version)
    {
        return JsonSerializer.Deserialize<List<ClerkUpdateSystem.Place>>(Host.Cards!)!
            .Single(p => p.Guild == FakeClerkDiscord.Guild && p.Version == version.ToString());
    }

    private string Log => Plain(string.Join('\n', Sent(StaffLogChannel).Select(m => m.Post.Text)));

    #endregion

    #region What a card says

    [Test]
    [Description("One card for each release, with everything that staff have to know.")]
    public async Task Card()
    {
        Publish(Next, steps: 3);
        await Boot();
        await LetPass();
        var card = Cards.Single();
        var text = Plain(All(card));
        Assert.That(text, Does.Contain("New version: graveshift-42")
            .And.Contain("Running now: graveshift-41")
            .And.Contain("Change number 42.")
            .And.Not.Contain("Change number 41.")
            .And.Contain("It changes the database, 1 step.")
            .And.Contain("Download: 300 MB")
            .And.Contain("Built from the branch \"test\", commit 0000000000."));
        Assert.That(Labels(card), Is.EqualTo(new[] { InstallLabel, Link }));
        Assert.That(Button(card, InstallLabel).Style, Is.EqualTo(ClerkButtonStyle.Green));
        Assert.That(Button(card, Link).Url,
            Is.EqualTo($"https://github.com/{SignedRelease.Repository}/compare/{41.ToString("x40")}...{42.ToString("x40")}"));
        Assert.That(card.Post.PingRole, Is.Null);

        await Wait(11);
        await LetPass();
        Assert.That(Cards.Single().Versions, Has.Count.EqualTo(1), "Nothing has changed.");

        Publish(Later, steps: 3);
        await Wait(11);
        await LetPass();
        Assert.That(Cards, Has.Count.EqualTo(2));
        Assert.That(All(Cards[1]), Does.Contain("graveshift-43"));
    }

    [Test]
    [Description("What stands in a release is only text: no pings, no formatting, no links, and it always fits.")]
    public async Task TextsOfOthers()
    {
        const string evil = "@everyone <@&1> [free](https://evil.example) **loud** `code`";
        var card = await MakeCard(json =>
        {
            json["branch"] = $"x{evil}";
            json["changelog"] = new JsonArray(Enumerable.Range(1, 60)
                .Select(i => (JsonNode) new JsonObject
                {
                    ["id"] = 100 + i,
                    ["time"] = "2027-01-01T00:00:00.0000000+00:00",
                    ["author"] = evil,
                    ["changes"] = new JsonArray(Enumerable.Range(0, 40)
                        .Select(_ => (JsonNode) new JsonObject { ["type"] = "Other", ["message"] = evil + new string('*', 400) })
                        .ToArray()),
                })
                .ToArray());
        });

        var text = All(card);
        Assert.That(text, Does.Not.Contain(" @everyone").And.Not.Contain("<@&1>").And.Not.Contain("](").And.Not.Contain("**loud").And.Not.Contain(" `code"));
        Assert.That(text, Does.Contain("\\@everyone"));
        Assert.That(text, Does.Match("and \\d+ more"));
        Assert.DoesNotThrow(() => NetCordMapping.ToMessage(card.Post), "Discord's limits");

        // The question before the second click has the same texts in it.
        var asked = await Press(card, InstallLabel);
        Assert.That(asked.Text, Does.Contain("\\@everyone").And.Not.Contain("<@&1>").And.Not.Contain("]("));
        Assert.That(asked.Text!.Length, Is.LessThanOrEqualTo(ClerkText.MaxLength));
    }

    [Test]
    [Description("A release that is not signed by us gets no card, however often it changes.")]
    public async Task NotSigned()
    {
        using var other = new ReleaseMaker();
        Source.Releases[42] = other.Release(42);
        await Boot();
        await LetPass();
        await Wait(11);
        await LetPass();
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.Rejected));
        Assert.That(Cards, Is.Empty);

        // Not even its button works, if somebody makes one.
        var click = await Click(PlayerDiscord, ClerkId.Make(ClerkUpdateSystem.InstallButton, "graveshift-42"), UpdateChannel);
        Assert.That(Plain(click.Text), Does.Contain("signature"));
        Assert.That(click.Answers.Last().Buttons, Is.Empty);
    }

    [Test]
    [Description("A release that is exchanged or deleted later loses its button, and gets it back if it returns.")]
    public async Task GoneFromGitHub()
    {
        var card = await MakeCard();
        var files = Source.Releases[42];
        Source.Releases.Remove(42);
        await Wait(11);
        await LetPass();
        Assert.That(Labels(card), Is.Empty);
        Assert.That(State(card), Does.StartWith("GitHub does not list this version any more"));

        Source.Releases[42] = files;
        await Wait(11);
        await LetPass();
        Assert.That(Labels(card), Does.Contain(InstallLabel));
        Assert.That(Cards, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task UpdatesSwitchedOff()
    {
        var card = await MakeReadyCard();
        await Set(UpdateCVars.Watch, false);
        await Rest();
        await LetPass();
        Assert.That(Labels(card), Is.Empty);
        Assert.That(State(card), Does.Contain("Cancelled").And.Contain("Updates are switched off"));
        AssertNoOrder();
    }

    #endregion

    #region From the click to the running version

    [Test]
    [Description("The whole way over a restart, on one card.")]
    public async Task WholeWay()
    {
        var card = await MakeCard();
        var asked = await Press(card, InstallLabel);
        Assert.That(asked.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(Plain(asked.Text), Does.Contain("Install **graveshift-42**?").And.Contain("runs graveshift-41").And.Contain("does not change the database"));
        Assert.That(asked.Answers.Last().Buttons[0].Style, Is.EqualTo(ClerkButtonStyle.Green));
        Assert.That(Report(Next).Approval, Is.Null, "One click is not enough.");

        var done = await Confirm(asked);
        Assert.That(Plain(done.Text), Does.StartWith("graveshift-42 is approved."));
        AssertReady(Next);
        Assert.That(Report(Next).Approval!.By,
            Is.EqualTo(new UpdateApprover(ApproverKind.Discord, ServerSession!.Name, Player, PlayerDiscord)));
        Assert.That(Log, Does.Contain("Install the update graveshift-42.").And.Contain("result: graveshift-42 is approved."));

        await LetPass();
        Assert.That(Labels(card), Is.EqualTo(new[] { CancelLabel, Link }));
        Assert.That(State(card), Does.StartWith($"Approved by {ServerSession!.Name}. Ready."));
        Assert.That(Plain(All(card)), Does.Contain($"Last approval: {ServerSession!.Name}, on Discord, <t:"));

        // The bot goes off together with the server.
        await SayGoodbye();
        Assert.That(State(card), Does.StartWith("The server is ending. This version goes in"));
        Assert.That(Labels(card), Is.Empty);

        Assert.That(await EndRound());
        Host.RunScript();
        await Restart();
        Assert.That(Cards.Single().Id, Is.EqualTo(card.Id));
        Assert.That(State(card), Is.EqualTo("It is running, and still on trial."));
        Assert.That(Labels(card), Is.Empty);
        Assert.That(Plain(All(card)), Does.Contain("Version graveshift-42").And.Contain($"Last approval: {ServerSession!.Name}"));
        Assert.That(Place(Next).Closed, Is.False);

        File.Delete(Host.Folder.At("update/trial/not-proven"));
        await Restart();
        Assert.That(State(card), Is.EqualTo("It is running."));
        Assert.That(Place(Next).Closed);
        Assert.That(Cards, Has.Count.EqualTo(1));
    }

    /// <summary>
    /// What the bot does on Discord when the server stops.
    /// </summary>
    private async Task SayGoodbye()
    {
        var field = typeof(ClerkSystem).GetField("_goodbyes", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var work = ((Dictionary<string, Func<IClerkDiscord, Task>>) field.GetValue(Clerk)!).GetValueOrDefault(ClerkUpdateSystem.Goodbye);
        Assert.That(work, Is.Not.Null);
        await work!(Discord);
    }

    private bool HasGoodbye()
    {
        var field = typeof(ClerkSystem).GetField("_goodbyes", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return ((IDictionary) field.GetValue(Clerk)!).Contains(ClerkUpdateSystem.Goodbye);
    }

    [Test]
    [Description("An ordinary restart makes no second card and takes nothing away from the first.")]
    public async Task RestartKeepsCard()
    {
        var card = await MakeCard();
        Source.Fail = new ReleaseSourceException(ReleaseSourceError.Unreachable);
        await Restart();
        Assert.That(card.Versions, Has.Count.EqualTo(1), "GitHub does not answer, so nothing is known.");

        Source.Fail = null;
        await Wait(3);
        await LetPass();
        Assert.That(Cards.Single().Id, Is.EqualTo(card.Id));
        Assert.That(Labels(card), Is.EqualTo(new[] { InstallLabel, Link }));
        Assert.That(Plain((await Confirm(await Press(card, InstallLabel))).Text), Does.StartWith("graveshift-42 is approved."));
    }

    [Test]
    [Description("After an update the cards of older versions lose their buttons.")]
    public async Task OldCards()
    {
        Publish(Next);
        Publish(Later);
        await Boot();
        await LetPass();
        Assert.That(Cards.Select(c => Labels(c)[0]), Is.EqualTo(new[] { InstallLabel, InstallLabel }));

        await Confirm(await Press(Cards[1], InstallLabel));
        AssertReady(Later);
        await LetPass();
        Assert.That(Labels(Cards[0]), Has.None.EqualTo(InstallLabel), "A newer one is approved.");
        Assert.That(await EndRound());
        Host.RunScript();
        await Restart();
        Assert.That(Cards, Has.Count.EqualTo(2));
        Assert.That(Labels(Cards[0]), Is.Empty);
        Assert.That(State(Cards[0]), Does.StartWith("The server runs graveshift-43 now"));
        Assert.That(Place(Next).Closed);
    }

    [Test]
    [Description("The owner has gone back. The same card says so, and only a red button leads there again.")]
    public async Task WentBack()
    {
        var card = await MakeReadyCard();
        Assert.That(await EndRound());
        Host.RunScript();
        await Restart();
        Host.GoBack();
        await Restart();
        Assert.That(Cards.Single().Id, Is.EqualTo(card.Id));
        Assert.That(State(card), Does.StartWith("It was installed and taken back.").And.Contain("Careful:"));
        Assert.That(Button(card, InstallLabel).Style, Is.EqualTo(ClerkButtonStyle.Red));

        var asked = await Press(card, InstallLabel);
        Assert.That(asked.Answers.Last().Buttons[0].Style, Is.EqualTo(ClerkButtonStyle.Red));
        Assert.That(Plain(asked.Text), Does.Contain("was installed before and was taken back"));
        Assert.That(Plain((await Confirm(asked)).Text), Does.StartWith("graveshift-42 is approved."));
    }

    [Test]
    [Description("A newer version comes out while 42 runs, and then the owner goes back. The database is one from before that card, but it is found again.")]
    public async Task WentBackAfterNewerCard()
    {
        var card = await MakeReadyCard();
        Assert.That(await EndRound());
        Host.RunScript();
        File.Delete(Host.Folder.At("update/trial/not-proven"));
        await Restart();
        Assert.That(Place(Next).Closed);
        Publish(Later);
        await Wait(11);
        await LetPass();
        Assert.That(Cards, Has.Count.EqualTo(2));
        var newer = Cards[1];

        // The rows of the bot are gone or old then, so nothing about a card may stand there.
        Assert.That(await OnServer(() => Db.GetOpenDiscordMessagesAsync(FakeClerkDiscord.Guild, "update")), Is.Empty);
        Host.GoBack();
        await Restart();
        Assert.That(Cards, Is.EqualTo(new[] { card, newer }));
        Assert.That(State(card), Does.StartWith("It was installed and taken back."), "A closed card comes back to life.");
        Assert.That(Place(Next).Closed, Is.False);
        Assert.That(Labels(newer), Does.Contain(InstallLabel));

        await Confirm(await Press(newer, InstallLabel));
        AssertReady(Later);
        Assert.That(await EndRound());
        Host.RunScript();
        await Restart();
        Assert.That(Cards, Has.Count.EqualTo(2));
        Assert.That(State(newer), Does.StartWith("It is running"));
        Assert.That(Labels(newer), Is.Empty);
    }

    [Test]
    [Description("If the bot can't write down where a card is, it takes the card away again and tries it later.")]
    public async Task PlaceNotWritten()
    {
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Fatal); // The bot writes the error into the log.
        Host.Fail = what => what == "cards" ? new IOException("full") : null;
        Publish(Next);
        await Boot();
        await LetPass();
        Assert.That(Cards, Is.Empty);

        Host.Fail = null;
        await LetPass(61);
        await LetPass(61);
        Assert.That(Cards, Has.Count.EqualTo(1));
        Assert.That(Place(Next).Message, Is.EqualTo(Cards[0].Id));
    }

    [Test]
    [Description("The start script has not installed it. The card says why.")]
    public async Task NotInstalled()
    {
        var card = await MakeReadyCard();
        Assert.That(await EndRound());
        Host.RunScript("copy");
        await Restart();
        Assert.That(State(card), Does.StartWith("Not installed: the copy of the database failed."));
        Assert.That(Labels(card), Does.Contain(InstallLabel));
    }

    [Test]
    [Description("A download changes all the time, but the card at most every 20 seconds.")]
    public async Task NotTooOften()
    {
        var card = await MakeCard();
        var gate = new TaskCompletionSource();
        Host.Wait = gate.Task;
        var asked = await Press(card, InstallLabel);
        await ClickIn(asked, "Confirm");
        await Server.WaitRunTicks(10);
        var before = card.Versions.Count;
        for (var i = 1; i <= 12; i++)
        {
            Host.Progress = new FetchProgress(i * 3_000_000L, false);
            await Step(TimeSpan.FromSeconds(5), rest: false);
            await Pass(TimeSpan.Zero);
        }

        Assert.That(card.Versions.Count - before, Is.InRange(2, 4));
        Assert.That(State(card), Does.Match("Downloading, \\d+ %"));
        Assert.That(Labels(card), Does.Contain(CancelLabel));
        gate.SetResult();
        await Rest();
        await LetPass();
        Assert.That(State(card), Does.Contain("Ready."));
    }

    #endregion

    #region Rights and the stop switch

    [Test]
    [Description("Only somebody with the right \"Server\", on a confirmed main account, and only in the channel of the cards.")]
    public async Task Rights()
    {
        var card = await MakeCard();
        Assert.That((await Press(card, InstallLabel, Stranger)).Text, Does.StartWith("I don't know who you are"));
        var elsewhere = await Click(PlayerDiscord, Button(card, InstallLabel).Id, StaffChannel);
        Assert.That(elsewhere.Text, Does.StartWith("Not in here."));

        await SetRights(AdminFlags.Admin | AdminFlags.Ban);
        Assert.That((await Press(card, InstallLabel)).Text, Does.Contain("needs the right"));
        await SetRights(AdminFlags.Server);

        // Somebody else confirms, and then the right is gone at the second click.
        var asked = await Press(card, InstallLabel);
        var foreign = await Confirm(asked, Stranger);
        Assert.That(foreign.FollowUps.Single().Post.Text, Does.StartWith("That is not your paper."));
        await SetRights(AdminFlags.Admin);
        Assert.That((await Confirm(asked)).Text, Does.Contain("needs the right"));
        Assert.That(Report(Next).Approval, Is.Null);
        Assert.That(Log, Does.Contain("refused:"));

        // Cancel needs the same right.
        var cancel = await Click(PlayerDiscord, ClerkId.Make(ClerkUpdateSystem.CancelButton, "graveshift-42"), UpdateChannel);
        Assert.That(cancel.Text, Does.Contain("needs the right"));
    }

    [Test]
    [Description("Whoever has lost the right after the approval holds the update back, and the card says why.")]
    public async Task ApproverLosesRight()
    {
        var card = await MakeReadyCard();
        await SetRights(AdminFlags.Admin);
        await Wait(2);
        await LetPass();
        AssertNoOrder();
        Assert.That(State(card), Does.StartWith("On hold.").And.Contain("does not have the right"));
        Assert.That(Labels(card), Does.Contain(InstallLabel).And.Contain(CancelLabel), "Somebody else can put their name to it.");
    }

    [Test]
    [Description("The stop switch counts at the first click, at the second one, and for what is approved. Cancel works in spite of it.")]
    public async Task StopSwitch()
    {
        var card = await MakeCard();
        var asked = await Press(card, InstallLabel);
        await Server.WaitPost(() => Clerk.SetStaffActions(false, "test"));
        Assert.That((await Confirm(asked)).Text, Does.StartWith("Staff actions from Discord are switched off."));
        Assert.That((await Press(card, InstallLabel)).Text, Does.StartWith("Staff actions from Discord are switched off."));
        Assert.That(Report(Next).Approval, Is.Null);

        await Server.WaitPost(() => Clerk.SetStaffActions(true, "test"));
        await Confirm(await Press(card, InstallLabel));
        AssertReady(Next);
        await LetPass();
        Assert.That(HasGoodbye());
        await Server.WaitPost(() => Clerk.SetStaffActions(false, "test"));
        AssertNoOrder();
        Assert.That(HasGoodbye(), Is.False, "It would say that the version goes in.");
        await Rest();
        await LetPass();
        Assert.That(State(card), Does.StartWith("On hold.").And.Contain("staff actions from there are stopped"));

        // Without a staff log too.
        await Set(ClerkCVars.StaffLogChannel, "");
        await Settle();
        var cancel = await Press(card, CancelLabel);
        Assert.That(Plain(cancel.Text), Is.EqualTo("graveshift-42 will not be installed."));
        Assert.That(Report(Next).Step, Is.EqualTo(UpdateStep.Cancelled));
        await LetPass();
        Assert.That(State(card), Is.EqualTo("Cancelled."));
        Assert.That(Labels(card), Is.EqualTo(new[] { InstallLabel, Link }));
    }

    [Test]
    public async Task CancelIsWrittenDown()
    {
        var card = await MakeReadyCard();
        var button = Button(card, CancelLabel).Id;
        Assert.That(Plain((await Press(card, CancelLabel)).Text), Is.EqualTo("graveshift-42 will not be installed."));
        AssertNoOrder();
        Assert.That(Log, Does.Contain("Cancel the update graveshift-42.").And.Contain("result: graveshift-42 will not be installed."));

        // Twice, or on an old card.
        Assert.That(Plain((await Click(PlayerDiscord, button, UpdateChannel)).Text), Is.EqualTo("There is nothing to cancel."));
        Assert.That((await Click(PlayerDiscord, ClerkId.Make(ClerkUpdateSystem.CancelButton, "graveshift-42; rm"), UpdateChannel)).Text,
            Is.EqualTo("I have no form for that."));
    }

    [Test]
    [Description("Another branch needs a red confirmation. If that is new since the question, nothing is approved.")]
    public async Task WarningCounts()
    {
        var card = await MakeCard();
        var asked = await Press(card, InstallLabel);
        Publish(Next, change: json => json["branch"] = "trial");
        var refused = await Confirm(asked);
        Assert.That(Plain(refused.Text), Does.Contain("from the branch \"trial\"").And.Contain("press \"Install\" again"));

        await Wait(11);
        await LetPass();
        Assert.That(State(card), Does.Contain("Careful:").And.Contain("\"trial\""));
        asked = await Press(card, InstallLabel);
        Assert.That(asked.Answers.Last().Buttons[0].Style, Is.EqualTo(ClerkButtonStyle.Red));

        // A warning was confirmed, but not this one.
        Publish(Next, change: json => json["branch"] = "other");
        Assert.That(Plain((await Confirm(asked)).Text), Does.Contain("from the branch \"other\"").And.Contain("press \"Install\" again"));
        Assert.That(Report(Next).Approval, Is.Null);

        Assert.That(Plain((await Confirm(await Press(card, InstallLabel))).Text), Does.StartWith("graveshift-42 is approved."));
        Assert.That(Log, Does.Contain("The warning was shown."));
    }

    [Test]
    [Description("Somebody exchanges the release between the two clicks.")]
    public async Task ExchangedRelease()
    {
        var card = await MakeCard();
        var asked = await Press(card, InstallLabel);
        Publish(Next, change: json => json["sha256"] = new string('b', 64));
        Assert.That(Plain((await Confirm(asked)).Text), Does.StartWith("The release has changed since you looked at it."));
        Assert.That(Report(Next).Approval, Is.Null);
    }

    [Test]
    public async Task ConfirmTooLate()
    {
        var card = await MakeCard();
        var asked = await Press(card, InstallLabel);
        await LetPass(61);
        Assert.That((await Confirm(asked)).Text, Does.StartWith("That paper is too old"));
        Assert.That(Report(Next).Approval, Is.Null);
    }

    #endregion

    #region The channel

    [Test]
    [Description("Without a channel there is no card. As soon as there is one, it comes.")]
    public async Task ChannelComesLater()
    {
        await Set(UpdateCVars.Channel, "");
        Publish(Next);
        await Boot();
        await LetPass();
        Assert.That(Discord.Messages.Where(m => m.Post.Embeds.Count > 0), Is.Empty);
        Assert.That((await Click(PlayerDiscord, ClerkId.Make(ClerkUpdateSystem.InstallButton, "graveshift-42"), UpdateChannel)).Text,
            Does.StartWith("Not in here."));

        await Set(UpdateCVars.Channel, UpdateChannel.ToString());
        await Settle();
        await LetPass();
        Assert.That(Cards, Has.Count.EqualTo(1));
    }

    [Test]
    [Description("In a new channel there is a new card, and the old one loses its buttons.")]
    public async Task ChannelMoves([Values] bool restart)
    {
        var card = await MakeCard();
        await Set(UpdateCVars.Channel, OtherChannel.ToString());
        await Settle();
        if (restart)
            await Restart();
        await LetPass();
        await LetPass();
        Assert.That(Labels(card), Is.Empty);
        Assert.That(All(card), Does.Contain($"<#{OtherChannel}>"));
        Assert.That(card.Versions, Has.Count.EqualTo(2));
        Assert.That(Labels(Sent(OtherChannel).Single()), Does.Contain(InstallLabel));

        // And back again.
        await Set(UpdateCVars.Channel, UpdateChannel.ToString());
        await Settle();
        await LetPass();
        Assert.That(Cards, Has.Count.EqualTo(2));
        Assert.That(Labels(Cards[1]), Does.Contain(InstallLabel));
        Assert.That(Labels(Sent(OtherChannel).Single()), Is.Empty);
    }

    [Test]
    [Description("A card that somebody has deleted does not come back.")]
    public async Task DeletedCard()
    {
        var card = await MakeCard();
        card.Deleted = true;
        await Restart();
        await Restart();
        Assert.That(Cards, Is.Empty);
        Assert.That(Place(Next).Message, Is.Null);
    }

    [Test]
    [Description("The answer of Discord gets lost, or Discord is away: there is still only one card.")]
    public async Task PostedOnce()
    {
        await Boot();
        var lost = 8;
        Discord.FailAfter = method => method == nameof(IClerkDiscord.Send) && lost-- > 0 ? new ClerkException(ClerkErrorKind.Unreachable, "test") : null;
        Publish(Next);
        await Step(TimeSpan.FromMinutes(11), rest: false);

        // The bot waits for Discord here, so it does not come to rest.
        for (var i = 0; i < 40 && lost > 0; i++)
        {
            await Step(TimeSpan.FromSeconds(61), rest: false);
            await Task.Delay(50);
        }

        await Step(TimeSpan.FromSeconds(61));
        await LetPass();
        Assert.That(lost, Is.LessThanOrEqualTo(0));
        Assert.That(Cards, Has.Count.EqualTo(1));
        Assert.That(Place(Next).Message, Is.EqualTo(Cards[0].Id));
    }

    [Test]
    [Description("The check names the channel, the rights that are missing, and what keeps updates from being approved.")]
    public async Task CheckNamesFaults()
    {
        await Boot();
        await Set(UpdateCVars.DiskLimitMb, -1);
        Assert.That(await CheckText(), Does.Contain($"\u2713 updates of the server: <#{UpdateChannel}>")
            .And.Contain("\u2713 updates: The webhook for messages about updates works.")
            .And.Contain("\u2717 updates: It is not known how much space the panel allows."));

        Discord.Channels[UpdateChannel] = new ClerkChannelCheck(true, ClerkChannelKind.Text, "updates", ClerkPermissions.ViewChannel);
        Assert.That(await CheckText(), Does.Contain("\u2717 updates of the server: I am missing these rights: Send Messages, Embed Links."));

        Publish(Next);
        await Wait(11);
        await LetPass();
        Assert.That(Cards, Is.Empty);
        Discord.Channels.Remove(UpdateChannel);
        await CheckText();
        await LetPass();
        Assert.That(Cards, Has.Count.EqualTo(1), "It comes as soon as the rights are there.");

        await Set(UpdateCVars.Channel, "");
        Assert.That(await CheckText(), Does.Contain("updates of the server: switched off, the setting discord.update_channel_id is empty."));
    }

    private async Task<string> CheckText()
    {
        Clock.Now += TimeSpan.FromSeconds(3);
        var check = await Interact(new FakeInteraction(Discord)
        {
            User = Stranger,
            Channel = StaffChannel,
            Kind = ClerkInteractionKind.Command,
            Route = "clerk check",
            DiscordAdministrator = true,
        });
        return Plain(string.Join('\n', check.FollowUps.Select(f => f.Post.Text).Prepend(check.Text)));
    }

    #endregion
}
