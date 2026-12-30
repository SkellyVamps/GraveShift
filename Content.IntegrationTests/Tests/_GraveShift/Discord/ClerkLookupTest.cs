// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Reflection;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Lookup;
using Content.Goobstation.Server._GraveShift.Discord.Standing;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Shared.Localization;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// "/record" for players and "/lookup" for staff: what each of them sees, and above all what they don't.
/// </summary>
[TestOf(typeof(ClerkLookupSystem))]
public sealed class ClerkLookupTest : ClerkTest
{
    private const string Engineering = "Engineering";
    private const string HiddenReason = "Hidden reason";
    private const string NoteText = "Watch this one";

    private static readonly DateTimeOffset Past = DateTimeOffset.UtcNow - TimeSpan.FromDays(3);

    // What is shared depends on the round, so there has to be a lobby.
    public override PoolSettings PoolSettings => new()
    {
        InLobby = true,
        Dirty = true,
    };

    [SidedDependency(Side.Server)] private readonly ILocalizationManager _loc = default!;
    [SidedDependency(Side.Server)] private readonly MeritManager _merits = default!;
    [SidedDependency(Side.Server)] private readonly MeritSystem _meritSystem = default!;
    [SidedDependency(Side.Server)] private readonly ClerkStandingSystem _standing = default!;
    [SidedDependency(Side.Server)] private readonly PlayTimeTrackingManager _playTime = default!;
    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;

    #region Helpers

    private Task Do(Func<Task> work)
    {
        return OnServer(async () =>
        {
            await work();
            return true;
        });
    }

    /// <summary>
    /// Makes an account that has been on the server but is not here now.
    /// </summary>
    private async Task<NetUserId> AddAccount(string name)
    {
        var account = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(account);
        await Do(() => Db.UpdatePlayerRecordAsync(account, name, IPAddress.Parse("10.98.76.54"), null));
        return account;
    }

    /// <summary>
    /// Makes an account and links it to the stranger. The first one is the main account.
    /// </summary>
    private async Task<NetUserId> AddLinked(string name = "Away")
    {
        var account = await AddAccount(name);
        await Do(() => Db.AddDiscordLinkAsync(Stranger, account, Player, "test", Clock.Now));
        return account;
    }

    private async Task<int> AddBan(
        NetUserId account,
        string reason,
        NetUserId? admin = null,
        DateTimeOffset? end = null,
        DateTimeOffset? since = null,
        params BanRoleDef[] roles)
    {
        var ban = await OnServer(() => Db.AddBanAsync(new BanDef(null,
            roles.Length > 0 ? BanType.Role : BanType.Server,
            [account],
            [],
            [],
            since ?? Past,
            end,
            [],
            TimeSpan.Zero,
            reason,
            NoteSeverity.High,
            admin,
            null,
            roles: roles.Length > 0 ? roles.ToImmutableArray() : null)));
        return ban.Id!.Value;
    }

    private Task AddNote(NetUserId account, string text)
    {
        return Do(() => Db.AddAdminNote(null, account, TimeSpan.Zero, text, NoteSeverity.Medium, true, Player, Past, null));
    }

    private async Task SetPoints(NetUserId account, string department, int points, int round = 0, bool antagonist = false)
    {
        var result = await OnServer(() => _merits.Apply(new StandingChange
        {
            ReceiverUserId = account,
            Department = department,
            SetValue = points,

            // Only awards and the like are taken back.
            Kind = (int) (antagonist ? StandingChangeKind.Award : StandingChangeKind.Admin),
            Antag = antagonist,
            RoundId = round,
            Status = (int) StandingChangeStatus.Applied,
            Reason = "test",
            IssuedAt = DateTime.UtcNow,
        }));
        Assert.That(result?.Points, Is.EqualTo(points));
    }

    private async Task BecomeStaff(AdminFlags flags)
    {
        await SetRights(flags);
        await LinkPlayer();
    }

    private Task<FakeInteraction> LookUp(string player) => Command(PlayerDiscord, "lookup", ("player", player));

    private string? Field(ClerkPost post, string name)
    {
        var title = _loc.GetString($"clerk-record-field-{name}");
        return post.Embeds.Single().Fields.SingleOrDefault(f => f.Name == title)?.Value;
    }

    /// <summary>
    /// Everything that can be read on a post, also what the buttons say and carry.
    /// </summary>
    private static string All(ClerkPost post)
    {
        return string.Join('\n',
            post.Embeds.SelectMany(e => new[] { e.Title, e.Text, e.Footer }.Concat(e.Fields.SelectMany(f => new[] { f.Name, f.Value })))
                .Append(post.Text)
                .Concat(post.Buttons.SelectMany(b => new[] { b.Label, b.Id })));
    }

    private static string[] Labels(ClerkPost post) => post.Buttons.Select(b => b.Label).ToArray();

    private static string[] Lines(ClerkPost post) => post.Embeds.Single().Text!.Split('\n');

    private static List<string> PrivateHints(FakeInteraction click)
    {
        return click.FollowUps.Where(f => f.Private).Select(f => f.Post.Text).ToList();
    }

    private static List<ClerkPost> Shared(FakeInteraction click)
    {
        return click.FollowUps.Where(f => !f.Private).Select(f => f.Post).ToList();
    }

    #endregion

    #region Players

    [Test]
    [Description("A player sees their playtime, standing, exams, jobs and active bans, but never notes, hidden bans or who gave a ban.")]
    public async Task OwnRecord()
    {
        var away = await AddLinked();
        var admin = await AddAccount("Bossy");
        await SetPoints(away, Engineering, 120);
        await Do(() => Db.UpdatePlayTimes(
        [
            new PlayTimeUpdate(away, PlayTimeTrackingShared.TrackerOverall, TimeSpan.FromMinutes(200)),
            new PlayTimeUpdate(away, "JobChiefEngineer", TimeSpan.FromMinutes(70)),
            new PlayTimeUpdate(away, "JobStationEngineer", TimeSpan.FromMinutes(50)),
        ]));
        await AddBan(away, "Set the *bar* on fire", admin, DateTimeOffset.UtcNow + TimeSpan.FromDays(1));
        await AddBan(away, "Opened every door", admin, roles: [new BanRoleDef("Job", "Captain"), new BanRoleDef("Antag", "Traitor")]);
        await AddBan(away, "Over long ago", admin, DateTimeOffset.UtcNow - TimeSpan.FromDays(1));
        var hidden = await AddBan(away, HiddenReason, admin);
        await Do(() => Db.HideBanFromNotes(hidden, Player, Past));
        await AddNote(away, NoteText);

        var answer = await CommandIn(Stranger, OtherChannel, "record");
        var post = answer.Answers.Single();
        var all = All(post);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Acknowledged, Is.EqualTo(ClerkAck.Private));
            Assert.That(post.Embeds.Single().Title, Is.EqualTo("Away"));
            Assert.That(Field(post, "time")!.Split('\n'), Is.EqualTo(new[] { "Altogether: 3 h 20 min", "Engineering: 2 h 0 min" }),
                "The chief engineer also belongs to Command, but that time counts once.");
            Assert.That(Field(post, "standing")!.Split('\n'), Has.Length.EqualTo(8)
                .And.Contains("Engineering: 120, Night Hand")
                .And.Contains("Medical: 0"));
            Assert.That(Field(post, "exams"), Is.EqualTo("none yet"));
            Assert.That(Field(post, "jobs"), Is.EqualTo("Atmospheric Technician, Station Engineer"));
            Assert.That(Field(post, "next"), Does.Contain("**Chief Engineer**: Engineering 120/200, Engineering exam"));
            Assert.That(Field(post, "bans"), Does.Contain(@"Set the \*bar\* on fire").And.Contain("Opened every door"));
            Assert.That(Field(post, "bans"), Does.Contain("(Captain, Traitor)").And.Contain("with no end date"));
            Assert.That(all, Does.Not.Contain("Over long ago"));
            Assert.That(all, Does.Not.Contain(HiddenReason));
            Assert.That(all, Does.Not.Contain("idden"), "Nor that there is something hidden.");
            Assert.That(all, Does.Not.Contain("Bossy").And.Not.Contain(admin.ToString()));
            Assert.That(all, Does.Not.Contain(NoteText).And.Not.Contain("ote"), "Not a word about notes.");
            Assert.That(all, Does.Not.Contain("10.98.76.54"));
            Assert.That(Labels(post), Is.EqualTo(new[] { "Show my standing here", "My bans" }));
            Assert.That(Sent(StaffLogChannel), Is.Empty, "Players may look at themselves without being watched.");
        }

        Assert.DoesNotThrow(() => NetCordMapping.ToMessage(post));

        var bans = await ClickIn(answer, "My bans");
        all = All(bans.Answers.Single());
        using (Assert.EnterMultipleScope())
        {
            Assert.That(bans.Acknowledged, Is.EqualTo(ClerkAck.Update));
            Assert.That(Lines(bans.Answers.Single()), Has.Length.EqualTo(2));
            Assert.That(all, Does.Not.Contain(HiddenReason).And.Not.Contain("Bossy"));
        }

        var back = await ClickIn(bans, "Back");
        Assert.That(back.Answers.Single().Embeds.Single().Title, Is.EqualTo("Away"));
    }

    [Test]
    [Description("Somebody who only has a hidden ban does not read that they have none, and whoever is not linked reads nothing.")]
    public async Task NothingToShow()
    {
        Assert.That((await Command(Stranger, "record")).Text, Does.StartWith("I don't know who you are in the game."));

        var away = await AddLinked();
        var hidden = await AddBan(away, HiddenReason);
        await Do(() => Db.HideBanFromNotes(hidden, Player, Past));
        var post = (await Command(Stranger, "record")).Answers.Single();
        Assert.That(Field(post, "bans"), Is.Null);
        Assert.That(Labels(post), Is.EqualTo(new[] { "Show my standing here" }));
    }

    [Test]
    [Description("The playtime of somebody in the game counts up to now, although the database does not know it yet.")]
    public async Task PlaytimeNow()
    {
        await LinkPlayer();
        var old = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            _playTime.FlushTracker(ServerSession!);
            old = _playTime.GetOverallPlaytime(ServerSession!);
            _playTime.AddTimeToOverallPlaytime(ServerSession!, TimeSpan.FromMinutes(400) - old);
        });
        var post = (await Command(PlayerDiscord, "record")).Answers.Single();
        await Server.WaitPost(() => _playTime.AddTimeToOverallPlaytime(ServerSession!, old - TimeSpan.FromMinutes(400)));
        Assert.That(Field(post, "time"), Does.StartWith("Altogether: 6 h 4"));
    }

    [Test]
    [Description("Without the exam a head's job stays under what is missing, and with it the job counts as earned.")]
    public async Task ExamMakesTheDifference()
    {
        var away = await AddLinked();
        await SetPoints(away, Engineering, 200);
        var post = (await Command(Stranger, "record")).Answers.Single();
        Assert.That(Field(post, "next")!.Split('\n').First(), Is.EqualTo("**Chief Engineer**: Engineering exam"), "The nearest comes first.");
        Assert.That(Field(post, "jobs"), Does.Not.Contain("Chief Engineer"));

        await Do(() => _merits.RecordExam(away, Engineering, true, "10/10"));
        post = (await Command(Stranger, "record")).Answers.Single();
        Assert.That(Field(post, "next"), Does.Not.Contain("Chief Engineer"));
        Assert.That(Field(post, "jobs"), Does.Contain("Chief Engineer"));
        Assert.That(Field(post, "exams"), Is.EqualTo("Engineering exam"));
        Assert.That(Field(post, "standing"), Does.Contain("Engineering: 200, Old Guard"));
    }

    [Test]
    [Description("With standing switched off, neither the record nor the button says anything about it.")]
    public async Task StandingSwitchedOff()
    {
        await AddLinked();
        var before = await Command(Stranger, "record");
        await Set(MeritCVars.Enabled, false);
        var post = (await Command(Stranger, "record")).Answers.Single();
        Assert.That(post.Embeds.Single().Fields, Has.Count.EqualTo(1));
        Assert.That(post.Buttons, Is.Empty);

        var click = await ClickIn(before, "Show my standing here");
        Assert.That(PrivateHints(click), Has.Some.StartsWith("Nobody keeps standing at the moment."));
        Assert.That(Shared(click), Is.Empty);
    }

    [Test]
    [Description("The button shows the standing of whoever clicks, and nothing else of their record.")]
    public async Task ShareStanding()
    {
        var away = await AddLinked();
        await SetPoints(away, Engineering, 120);
        await Do(() => _merits.RecordExam(away, "Medical", true, "10/10"));
        await AddBan(away, "Set the bar on fire");
        await LinkPlayer();

        var answer = await CommandIn(Stranger, OtherChannel, "record");
        var click = await ClickIn(answer, "Show my standing here");
        var post = Shared(click).Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(click.Acknowledged, Is.EqualTo(ClerkAck.Update));
            Assert.That(click.Answers, Is.Empty, "Their own card stays.");
            Assert.That(post.Embeds.Single().Title, Is.EqualTo("Away"));
            Assert.That(post.Embeds.Single().Fields, Has.Count.EqualTo(1));
            Assert.That(Field(post, "standing"), Does.Contain("Engineering: 120, Night Hand"));
            Assert.That(All(post), Does.Not.Contain("ban").IgnoreCase);
            Assert.That(post.Buttons, Is.Empty);
            Assert.That(post.PingRole, Is.Null);
        }

        // Again and again would fill the channel.
        var again = await ClickIn(answer, "Show my standing here");
        Assert.That(Shared(again), Is.Empty);
        Assert.That(PrivateHints(again), Has.Some.StartsWith("I hung yours up not long ago"));

        // A button that somebody else got hold of shows their own record.
        var foreign = await ClickIn(answer, "Show my standing here", PlayerDiscord);
        Assert.That(Shared(foreign).Single().Embeds.Single().Title, Is.EqualTo(ClerkText.ToDiscord(ServerSession!.Name)));

        Clock.Now += ClerkLookupSystem.SharePause;
        Assert.That(Shared(await ClickIn(answer, "Show my standing here")), Has.Count.EqualTo(1));
    }

    /// <summary>
    /// Clicks the button after its pause, and reads the points of these two departments from what everybody sees.
    /// </summary>
    private async Task<(string Engineering, string Medical)> ReadShared(FakeInteraction answer, ulong? user = null)
    {
        Clock.Now += ClerkLookupSystem.SharePause;
        var click = await ClickIn(answer, "Show my standing here", user);
        Assert.That(PrivateHints(click), Is.Empty, "Nobody is refused.");
        var lines = Field(Shared(click).Single(), "standing")!.Split('\n');
        return (lines.Single(line => line.StartsWith("Engineering: ")), lines.Single(line => line.StartsWith("Medical: ")));
    }

    [Test]
    [Description("The button works at any time, but what a round moves only shows when it is over and settled. Until then everybody shows the same as before.")]
    public async Task SharingDuringARound()
    {
        var away = await AddLinked();
        await LinkPlayer();
        await SetPoints(away, Engineering, 120);
        var answer = await Command(Stranger, "record");
        var before = ("Engineering: 120, Night Hand", "Medical: 0");
        Assert.That(await ReadShared(answer), Is.EqualTo(before));

        await Server.WaitPost(() => _ticker.StartRound());
        var round = _ticker.RoundId;
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        await SetPoints(away, Engineering, 30, round);
        await SetPoints(away, "Medical", 40, round);

        var own = (await Command(Stranger, "record")).Answers.Single();
        Assert.That(Field(own, "standing"), Does.Contain("Engineering: 30, Newcomer").And.Contain("Medical: 40"), "They themselves see it, as in the game.");
        Assert.That(await ReadShared(answer), Is.EqualTo(before));
        Assert.That(await ReadShared(answer, PlayerDiscord), Is.EqualTo(("Engineering: 0", "Medical: 0")), "It works for others just the same.");

        await Server.WaitPost(() => _ticker.EndRound());
        await WaitUntilFinal();
        var after = ("Engineering: 30, Newcomer", "Medical: 40, Newcomer");
        Assert.That(await ReadShared(answer), Is.EqualTo(after));

        await Server.WaitPost(() => _ticker.RestartRound());
        await Settle();
        Assert.That(await ReadShared(answer), Is.EqualTo(after), "In the next lobby at once.");
        await Server.WaitPost(() => _ticker.StartRound());
        await SetPoints(away, Engineering, 0, _ticker.RoundId);
        Assert.That(await ReadShared(answer), Is.EqualTo(after), "And during the next round.");
    }

    [Test]
    [Description("After 'restart now' the points of the broken off round count in the new lobby.")]
    public async Task SharingAfterRestartNow()
    {
        var away = await AddLinked();
        var answer = await Command(Stranger, "record");
        await Server.WaitPost(() => _ticker.StartRound());
        await SetPoints(away, Engineering, 30, _ticker.RoundId);
        Assert.That((await ReadShared(answer)).Engineering, Is.EqualTo("Engineering: 0"));

        await Server.WaitPost(() => _ticker.RestartRound());
        await Settle();
        await RunTicksSync(10);
        Assert.That((await ReadShared(answer)).Engineering, Is.EqualTo("Engineering: 30, Newcomer"));
    }

    [Test]
    [Description("While points of an antagonist are not taken back, their whole round is missing for everybody, so nothing tells whose they are.")]
    public async Task SharingWithPointsOfAnAntagonist()
    {
        var antagonist = await AddLinked();
        var other = await AddAccount("Other");
        await Do(() => Db.AddDiscordLinkAsync(PlayerDiscord, other, Player, "test", Clock.Now));
        await SetPoints(antagonist, Engineering, 120);
        var answer = await Command(Stranger, "record");

        // The service record does not know this change, as after a crash.
        await Server.WaitPost(() => _ticker.StartRound());
        var round = _ticker.RoundId;
        await SetPoints(antagonist, Engineering, 200, round, true);
        await SetPoints(other, Engineering, 30, round);
        await Server.WaitPost(() => _ticker.EndRound());
        await WaitUntilFinal();
        Assert.That((await ReadShared(answer)).Engineering, Is.EqualTo("Engineering: 120, Night Hand"));
        Assert.That((await ReadShared(answer, PlayerDiscord)).Engineering, Is.EqualTo("Engineering: 0"));

        await Server.WaitPost(() => _ticker.RestartRound());
        await Settle();
        await Do(() => _meritSystem.RoundStartHousekeeping(_ticker.RoundId));
        Assert.That((await ReadShared(answer)).Engineering, Is.EqualTo("Engineering: 120, Night Hand"));
        Assert.That((await ReadShared(answer, PlayerDiscord)).Engineering, Is.EqualTo("Engineering: 30, Newcomer"));
    }

    private async Task WaitUntilFinal()
    {
        for (var i = 0; i < 600 && !_standing.PointsAreFinal; i++)
        {
            await Server.WaitRunTicks(1);
            await Task.Delay(1);
        }

        Assert.That(_standing.PointsAreFinal);
    }

    [Test]
    [Description("If the word that a round is settled never comes, its points are missing until the next lobby. Sharing itself still works.")]
    public async Task SharingWithoutSettlement()
    {
        var away = await AddLinked();
        await Server.WaitPost(() => _ticker.StartRound());
        await SetPoints(away, Engineering, 30, _ticker.RoundId);
        var answer = await Command(Stranger, "record");

        // The service record believes that it has given the word for this round.
        var field = typeof(MeritSystem).GetField("_settledRound", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        await Server.WaitPost(() =>
        {
            field!.SetValue(_meritSystem, _ticker.RoundId);
            _ticker.EndRound();
        });
        await Settle();
        Assert.That(_meritSystem.IsSettling, Is.False);
        Assert.That((await ReadShared(answer)).Engineering, Is.EqualTo("Engineering: 0"));

        await Server.WaitPost(() => _ticker.RestartRound());
        await Settle();
        Assert.That(_standing.PointsAreFinal, Is.False, "Roles wait longer.");
        Assert.That((await ReadShared(answer)).Engineering, Is.EqualTo("Engineering: 30, Newcomer"));
    }

    #endregion

    #region Staff

    [Test]
    [Description("Staff see all bans with names, linked accounts and notes. The log says who was looked up, and nothing of the answer.")]
    public async Task StaffLookup()
    {
        await BecomeStaff(AdminFlags.Admin | AdminFlags.ViewNotes);
        var away = await AddLinked();
        await AddLinked("Second");
        var admin = await AddAccount("Bossy");
        await SetPoints(away, Engineering, 30);
        await AddBan(away, "Set the bar on fire", admin);
        await AddBan(away, "Over long ago", admin, DateTimeOffset.UtcNow - TimeSpan.FromDays(1));
        var lifted = await AddBan(away, "A mistake", admin);
        await Do(() => Db.AddUnbanAsync(new UnbanDef(lifted, admin, DateTimeOffset.UtcNow)));
        var hidden = await AddBan(away, HiddenReason, admin);
        await Do(() => Db.HideBanFromNotes(hidden, Player, Past));
        await AddNote(away, NoteText);

        var answer = await LookUp("Away");
        var post = answer.Answers.Single();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(answer.Acknowledged, Is.EqualTo(ClerkAck.Private));
            Assert.That(post.Embeds.Single().Text, Does.Contain(away.ToString()).And.Contain("first seen <t:").And.Contain("came in last <t:"));
            Assert.That(Field(post, "standing"), Does.Contain("Engineering: 30, Newcomer"));
            Assert.That(Field(post, "links")!.Split('\n'),
                Is.EqualTo(new[] { ClerkText.Person(Stranger), "- Away, main account", "- Second, extra account" }));
            Assert.That(Field(post, "bans"), Does.StartWith("2 active, 4 altogether"));
            Assert.That(Field(post, "bans"), Does.Contain("by Bossy").And.Contain("Set the bar on fire"));
            Assert.That(Field(post, "bans"), Does.Not.Contain("Over long ago").And.Not.Contain("A mistake"));
            Assert.That(Labels(post), Is.EqualTo(new[] { "Bans (4)", "Notes (1)" }));
            Assert.That(All(post), Does.Not.Contain("10.98.76.54"));
        }

        Assert.DoesNotThrow(() => NetCordMapping.ToMessage(post));

        var bans = await ClickIn(answer, "Bans (4)");
        var text = bans.Answers.Single().Embeds.Single().Text;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Lines(bans.Answers.Single()), Has.Length.EqualTo(4));
            Assert.That(text, Does.Contain("Over long ago").And.Contain("lifted <t:").And.Contain("Hidden from the notes"));
        }

        var notes = await ClickIn(await ClickIn(bans, "Back"), "Notes (1)");
        text = notes.Answers.Single().Embeds.Single().Text;
        Assert.That(text, Does.Contain(NoteText).And.Contain("(medium, secret)"));
        Assert.That(text, Does.Contain($"by {ClerkText.ToDiscord(ServerSession!.Name)}"));

        var byPerson = await Command(PlayerDiscord, "lookup", ("user", Stranger.ToString()));
        Assert.That(byPerson.Answers.Single().Embeds.Single().Title, Is.EqualTo("Away"));

        var log = Sent(StaffLogChannel).Select(m => m.Post.Text).ToList();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(log, Has.Some.Contains("the record of Away").And.Some.Contains($"the record of {ClerkText.Person(Stranger)}"));
            Assert.That(log, Has.None.Contains(NoteText).And.None.Contains("on fire").And.None.Contains("altogether"));
        }
    }

    [Test]
    [Description("Without the right to read notes there is neither a button nor a number, and its page stays closed.")]
    public async Task NotesNeedTheirRight()
    {
        await BecomeStaff(AdminFlags.Admin);
        var away = await AddAccount("Away");
        await AddNote(away, NoteText);

        var answer = await LookUp("Away");
        Assert.That(All(answer.Answers.Single()), Does.Not.Contain("ote"));
        Assert.That(Field(answer.Answers.Single(), "links"), Is.EqualTo("not linked"));

        var click = await Click(PlayerDiscord, ClerkId.Make("lookup-notes", $"{away}:0"));
        Assert.That(PrivateHints(click), Has.Some.Contains("ViewNotes"));
        Assert.That(click.Answers, Is.Empty);
    }

    [Test]
    [Description("Long lists have pages of ten that fit into a message of Discord, whatever the reasons look like.")]
    public async Task Pages()
    {
        await BecomeStaff(AdminFlags.Admin);
        var away = await AddAccount("Away");
        for (var i = 1; i <= 23; i++)
        {
            await AddBan(away, $"Reason{i:00} {new string('*', 1500)}", since: Past + TimeSpan.FromMinutes(i));
        }

        var answer = await LookUp("Away");
        Assert.That(Field(answer.Answers.Single(), "bans"), Does.EndWith("and 20 more"));
        Assert.DoesNotThrow(() => NetCordMapping.ToMessage(answer.Answers.Single()));

        var page = await ClickIn(answer, "Bans (23)");
        CheckPage(page.Answers.Single(), 1, 10, "Reason23");
        Assert.That(page.Answers.Single().Buttons.Select(b => b.Disabled), Is.EqualTo(new[] { true, false, false }));
        page = await ClickIn(page, "Older");
        CheckPage(page.Answers.Single(), 2, 10, "Reason13");
        page = await ClickIn(page, "Older");
        CheckPage(page.Answers.Single(), 3, 3, "Reason03");
        Assert.That(page.Answers.Single().Buttons.Select(b => b.Disabled), Is.EqualTo(new[] { false, true, false }));
        page = await ClickIn(page, "Newer");
        CheckPage(page.Answers.Single(), 2, 10, "Reason13");

        // Pages that do not exist become the nearest one, and an id of nonsense gets a polite answer.
        CheckPage((await Click(PlayerDiscord, ClerkId.Make("lookup-bans", $"{away}:99999"))).Answers.Single(), 3, 3, "Reason03");
        CheckPage((await Click(PlayerDiscord, ClerkId.Make("lookup-bans", $"{away}:-7"))).Answers.Single(), 1, 10, "Reason23");
        foreach (var id in new[] { "", "7", $"{Guid.NewGuid()}:0" })
        {
            var click = await Click(PlayerDiscord, ClerkId.Make("lookup-bans", id));
            Assert.That(PrivateHints(click), Has.Some.EqualTo("I have no form for that."), id);
        }

        // The rights count at each click.
        await SetRights(AdminFlags.Ban);
        var refused = await ClickIn(page, "Older");
        Assert.That(PrivateHints(refused), Has.Some.StartsWith("That needs the right \"Admin\""));
        Assert.That(refused.Answers, Is.Empty);
        return;

        static void CheckPage(ClerkPost post, int number, int lines, string first)
        {
            using var _ = Assert.EnterMultipleScope();
            Assert.That(post.Embeds.Single().Title, Does.EndWith($"page {number} of 3"));
            Assert.That(Lines(post), Has.Length.EqualTo(lines));
            Assert.That(Lines(post)[0], Does.Contain(first));
            Assert.That(post.Buttons.Select(b => b.Id), Is.Unique);
            Assert.DoesNotThrow(() => NetCordMapping.ToMessage(post));
        }
    }

    [Test]
    [Description("Who may look, where, and what happens if there is nobody to look at.")]
    public async Task WhoMayLook()
    {
        await AddAccount("Away");
        Assert.That((await Command(Stranger, "lookup", ("player", "Away"))).Text, Does.StartWith("I don't know who you are"));

        await BecomeStaff(AdminFlags.Moderator);
        Assert.That((await LookUp("Away")).Text, Does.StartWith("That needs the right \"Admin\""));

        await SetRights(AdminFlags.Admin);
        Assert.That((await CommandIn(PlayerDiscord, OtherChannel, "lookup", ("player", "Away"))).Text, Does.StartWith("Not in here."));
        Assert.That((await LookUp("Nobody_here")).Text, Is.EqualTo(@"I have no file on anybody called Nobody\_here. Mind the capital letters."));
        Assert.That((await Command(PlayerDiscord, "lookup")).Text, Does.StartWith("Name a player or a person on Discord."));
        Assert.That((await Command(PlayerDiscord, "lookup", ("user", Stranger.ToString()))).Text,
            Does.StartWith($"{ClerkText.Person(Stranger)} is not linked"));

        Assert.That((await LookUp("Away")).Answers.Single().Embeds, Has.Count.EqualTo(1));
        await Server.WaitPost(() => Clerk.SetStaffActions(false, "test"));
        Assert.That((await LookUp("Away")).Text, Does.StartWith("Staff actions from Discord are switched off."));
    }

    #endregion
}
