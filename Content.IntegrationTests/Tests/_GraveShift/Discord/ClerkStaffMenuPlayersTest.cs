// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Commands;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.Database;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// What staff can do from the card of a player: warn, note, ban, role ban, unban, look up and links. Kicks are in
/// <see cref="ClerkStaffMenuTest"/>.
/// </summary>
[TestOf(typeof(ClerkPlayerCommandSystem))]
public sealed class ClerkStaffMenuPlayersTest : ClerkMenuTest
{
    private static readonly ProtoId<DepartmentPrototype> Medical = "Medical";
    private static readonly ProtoId<JobPrototype> Captain = "Captain";

    [SidedDependency(Side.Server)] private readonly IPrototypeManager _prototypes = default!;

    #region Helpers

    /// <summary>
    /// Clicks a button on the card of a player and looks whether Discord would take the page.
    /// </summary>
    private async Task<FakeInteraction> OpenPage(string label, string name = "Bob")
    {
        var page = await ClickIn(await OpenCard(name), label);
        Assert.That(page.Acknowledged, Is.EqualTo(ClerkAck.Update));
        CheckLimits(page);
        return page;
    }

    private async Task<FakeInteraction> Pick(FakeInteraction page, string label)
    {
        var next = await Choose(page, label);
        CheckLimits(next);
        return next;
    }

    /// <summary>
    /// Opens the form behind a button, looks whether Discord would take it, and sends it.
    /// </summary>
    private async Task<FakeInteraction> Send(FakeInteraction page, string label, params (string Field, string Text)[] fields)
    {
        var opened = await ClickIn(page, label);
        Assert.That(opened.Form, Is.Not.Null, label);
        Assert.DoesNotThrow(() => NetCordMapping.ToForm(opened.Form!));
        var answer = await Submit(opened, fields);
        if (answer.Answers.Count > 0)
            CheckLimits(answer);
        return answer;
    }

    private async Task<string> Confirm(FakeInteraction card)
    {
        Assert.That(Labels(card), Is.EqualTo(CardButtons), card.Text);
        var done = await ClickIn(card, "Confirm");
        Assert.That(Labels(done), Is.EqualTo(new[] { "Back to the player", "Main menu" }));
        return done.Text!;
    }

    private Task<List<BanDef>> Bans(NetUserId account, BanType type = BanType.Server)
    {
        return OnServer(() => Db.GetBansAsync(null, account, null, null, true, type));
    }

    private async Task<int> AddBan(string reason, params NetUserId[] accounts)
    {
        var ban = await OnServer(() => Db.AddBanAsync(new BanDef(null,
            BanType.Server,
            [.. accounts],
            [],
            [],
            DateTimeOffset.UtcNow - TimeSpan.FromDays(2),
            null,
            [],
            TimeSpan.Zero,
            reason,
            NoteSeverity.High,
            null,
            null)));
        return ban.Id!.Value;
    }

    private Task Switch(bool on)
    {
        return OnServer(() =>
        {
            Clerk.SetStaffActions(on, "test");
            return Task.FromResult(true);
        });
    }

    private static string? ChosenIn(FakeInteraction page) => page.Answers.Last().Menus.Single().Options.SingleOrDefault(o => o.Chosen)?.Label;

    #endregion

    #region Rights

    [TestCase(AdminFlags.EditNotes, "Warn", "Note")]
    [TestCase(AdminFlags.Moderator, "Kick")]
    [TestCase(AdminFlags.Ban, "Ban", "Role ban", "Unban", "Links")]
    [TestCase(AdminFlags.Admin, "Look up")]
    [TestCase(AllRights, "Warn", "Note", "Kick", "Ban", "Role ban", "Unban", "Look up", "Links")]
    [Description("The card has exactly the buttons for the rights of the person.")]
    public async Task ButtonsByRight(AdminFlags rights, params string[] labels)
    {
        await Prepare(rights);
        Assert.That(Labels(await OpenCard("Bob")), Is.EqualTo(labels.Concat(["Refresh", "Another player", "Main menu"])));
    }

    [Test]
    [Description("Every step asks for the right anew, and stops with the stop switch. Lists and forms from before are no way around that.")]
    public async Task EveryStepIsChecked()
    {
        await Prepare();
        await AddBan("Loud", Bob);
        var card = await OpenCard("Bob");
        var bob = Bob.UserId.ToString("N");
        var forms = new List<(AdminFlags Need, string Id)>
        {
            (AdminFlags.EditNotes, $"nc:staff-warn:{bob}"),
            (AdminFlags.EditNotes, $"nc:staff-note-text:{bob}:High-True"),
            (AdminFlags.Ban, $"nc:staff-ban-reason:{bob}:permanent"),
            (AdminFlags.Ban, $"nc:staff-ban-other:{bob}:other"),
            (AdminFlags.Ban, $"nc:staff-roleban-find:{bob}"),
            (AdminFlags.Ban, $"nc:staff-unban-reason:{bob}:1"),
        };
        var lists = new List<(AdminFlags Need, string Id)>
        {
            (AdminFlags.EditNotes, $"nc:staff-note-severity:{bob}"),
            (AdminFlags.Ban, $"nc:staff-ban-length:{bob}"),
            (AdminFlags.Ban, $"nc:staff-roleban-pick:{bob}"),
            (AdminFlags.Ban, $"nc:staff-unban-pick:{bob}"),
        };
        var buttons = new List<(AdminFlags Need, string Label)>
        {
            (AdminFlags.EditNotes, "Note"),
            (AdminFlags.Ban, "Ban"),
            (AdminFlags.Ban, "Role ban"),
            (AdminFlags.Ban, "Unban"),
            (AdminFlags.Ban, "Links"),
            (AdminFlags.Admin, "Look up"),
        };
        (string, string)[] fields = [("reason", "Because"), ("text", "Because"), ("length", "3 days"), ("role", "Captain")];

        async Task CheckAll(Func<AdminFlags, string> refusal, Func<AdminFlags, Task> before)
        {
            foreach (var need in new[] { AdminFlags.EditNotes, AdminFlags.Ban, AdminFlags.Admin })
            {
                await before(need);

                // Fast clicks are refused too, and that is not meant here.
                Clock.Now += TimeSpan.FromMinutes(6);
                var answers = new List<FakeInteraction>();
                foreach (var (_, id) in forms.Where(f => f.Need == need))
                {
                    answers.Add(await Submit(StaffDiscord, id, StaffChannel, fields));
                }

                foreach (var (_, id) in lists.Where(l => l.Need == need))
                {
                    answers.Add(await Choose(StaffDiscord, id, StaffChannel, "permanent"));
                }

                foreach (var (_, label) in buttons.Where(b => b.Need == need))
                {
                    answers.Add(await ClickIn(card, label));
                }

                foreach (var answer in answers)
                {
                    var text = answer.Text ?? answer.FollowUps.Single().Post.Text;
                    Assert.That(text, Does.StartWith(refusal(need)), answer.Route);
                    Assert.That(answer.Answers.SelectMany(a => a.Buttons), Is.Empty, answer.Route);
                }
            }
        }

        await CheckAll(need => $"That needs the right \"{need}\"", need => GiveRights(Staff, AllRights & ~need));
        await GiveRights(Staff, AllRights);
        await Switch(false);
        await CheckAll(_ => "Staff actions from Discord are switched off.", _ => Task.CompletedTask);
        await Switch(true);

        Assert.That((await Bans(Bob)).Single().Unban, Is.Null);
        Assert.That(await Bans(Bob, BanType.Role), Is.Empty);
        Assert.That((await OnServer(() => Db.GetAllAdminRemarks(Bob))).Where(r => r is not BanNoteRecord), Is.Empty);
    }

    #endregion

    #region Warnings and notes

    [Test]
    [Description("A warning is written after the second click, and its text does not stand in the staff log.")]
    public async Task Warn()
    {
        const string text = "Please read rule 4";
        await Prepare();
        var card = await Send(await OpenCard("Bob"), "Warn", ("text", text));
        Assert.That(card.Text, Does.StartWith("**Write a message to a player.**").And.Contain(Bob.ToString()).And.Contain(text));
        Assert.That(await OnServer(() => Db.GetAllAdminRemarks(Bob)), Is.Empty);

        Assert.That(await Confirm(card), Does.Contain("They will see it when they join."));
        var message = (await OnServer(() => Db.GetAllAdminRemarks(Bob))).OfType<AdminMessageRecord>().Single();
        Assert.That(message.Message, Is.EqualTo(text));
        Assert.That(message.CreatedBy?.UserId, Is.EqualTo((NetUserId?) Staff));
        Assert.That(Log, Has.None.Contains(text));
        Assert.That(Log[^2], Does.Contain("writes a message to Bob"));
        Assert.That(Log[^1], Does.EndWith($"result: number {message.Id}"));
    }

    [TestCase("None", NoteSeverity.None, true)]
    [TestCase("Minor", NoteSeverity.Minor, false)]
    [TestCase("Medium", NoteSeverity.Medium, true)]
    [TestCase("High", NoteSeverity.High, false)]
    [Description("The note has the chosen severity and is secret or not. The log says neither.")]
    public async Task Note(string label, NoteSeverity severity, bool secret)
    {
        const string text = "Watch this one";
        await Prepare();
        var page = await OpenPage("Note");
        Assert.That(page.Text, Does.Contain("How bad is it?"));
        Assert.That(Labels(page), Is.EqualTo(new[] { "Back to the player", "Main menu" }));
        page = await Pick(page, label);
        Assert.That(ChosenIn(page), Is.EqualTo(label));

        var card = await Send(page, secret ? "Only staff can read it" : "It is not secret", ("text", text));
        Assert.That(card.Text, Does.Contain($"Severity: {label}.").And.Contain(secret ? "Only staff can read it." : "It is not secret."));
        var done = await Confirm(card);
        var note = (await OnServer(() => Db.GetAllAdminRemarks(Bob))).OfType<AdminNoteRecord>().Single();
        Assert.That(done, Is.EqualTo($"Note {note.Id} about Bob is written."));
        Assert.That((note.Message, note.Severity, note.Secret), Is.EqualTo((text, severity, secret)));
        Assert.That(Log, Has.None.Contains(text).And.None.Contains("secret").And.None.Contains("Only staff"));
    }

    #endregion

    #region Bans

    [TestCase("1 hour", 1, "hours")]
    [TestCase("1 day", 1, "days")]
    [TestCase("3 days", 3, "days")]
    [TestCase("1 week", 1, "weeks")]
    [TestCase("2 weeks", 2, "weeks")]
    [TestCase("1 month (30 days)", 30, "days")]
    [TestCase("Permanent", null, "permanent")]
    [Description("Each length in the list asks for the same ban, and makes the same one, as the slash command.")]
    public async Task BanLengths(string label, int? length, string unit)
    {
        await Prepare();
        var page = await Pick(await OpenPage("Ban"), label);
        Assert.That(ChosenIn(page), Is.EqualTo(label));
        var card = await Send(page, "Write the reason", ("reason", "Set the *bar* on fire"));

        List<(string, string)> options = [("player", "Bob"), ("reason", "Set the *bar* on fire"), ("unit", unit)];
        if (length != null)
            options.Add(("length", length.Value.ToString()));
        var command = await Command(StaffDiscord, "ban", [.. options]);
        Assert.That(card.Text, Is.EqualTo(command.Text));
        Assert.That(await Bans(Bob), Is.Empty, "Nothing happens before the second click.");

        Assert.That(await Confirm(card), Does.StartWith("Bob is banned from the server, "));
        var fromMenu = (await Bans(Bob)).Single();
        await ClickIn(command, "Confirm");
        var fromCommand = (await Bans(Bob)).Single(b => b.Id != fromMenu.Id);
        using (Assert.EnterMultipleScope())
        {
            Assert.That((fromMenu.ExpirationTime == null, fromMenu.Severity, fromMenu.Reason, fromMenu.BanningAdmin),
                Is.EqualTo((length == null, NoteSeverity.High, "Set the *bar* on fire", (NetUserId?) Staff)));
            Assert.That((fromCommand.ExpirationTime == null, fromCommand.Severity, fromCommand.Reason, fromCommand.BanningAdmin),
                Is.EqualTo((length == null, NoteSeverity.High, "Set the *bar* on fire", (NetUserId?) Staff)));
            if (length != null)
                Assert.That(fromMenu.ExpirationTime, Is.EqualTo(fromCommand.ExpirationTime!.Value).Within(TimeSpan.FromMinutes(5)));
            Assert.That(Log.Count(line => line.Contains("bans Bob") && line.Contains("Severity")), Is.EqualTo(2));
            Assert.That(Log, Has.None.Contains("the *bar*"), "Nothing that was typed is formatted in the log.");
        }
    }

    [Test]
    [Description("The list has the lengths that the owner has named, and nothing is chosen for anybody.")]
    public async Task BanPage()
    {
        await Prepare();
        var page = await OpenPage("Ban");
        Assert.That(page.Text, Does.StartWith("**Ban from the server.**").And.Contain(Bob.ToString()));
        Assert.That(page.Answers.Last().Menus.Single().Options.Select(o => o.Label),
            Is.EqualTo(new[] { "1 hour", "1 day", "3 days", "1 week", "2 weeks", "1 month (30 days)", "Permanent", "Another length" }));
        Assert.That(ChosenIn(page), Is.Null);
        Assert.That(Labels(page), Is.EqualTo(new[] { "Back to the player", "Main menu" }));

        // Another choice changes the button, and closing the form changes nothing.
        page = await Pick(await Pick(page, "Permanent"), "1 day");
        Assert.That(ChosenIn(page), Is.EqualTo("1 day"));
        await ClickIn(page, "Write the reason");
        Assert.That((await Send(page, "Write the reason", ("reason", "Because"))).Text, Does.Contain("for 1 day."));
        Assert.That((await Send(page, "Write the reason", ("reason", "\u200B"))).Text, Does.StartWith("There is nothing in that text"));
    }

    [TestCase("3 days", "for 3 days")]
    [TestCase(" 1 DAY ", "for 1 day")]
    [TestCase("90min", "for 90 minutes")]
    [TestCase("12 h", "for 12 hours")]
    [TestCase("2w", "for 2 weeks")]
    [TestCase("6 months", "for 180 days")]
    [TestCase("Permanent", "with no end date")]
    [Description("A typed length is a number with a unit, or the word for a ban without an end.")]
    public async Task TypedLength(string typed, string shown)
    {
        await Prepare();
        var page = await Pick(await OpenPage("Ban"), "Another length");
        var card = await Send(page, "Write the length and the reason", ("length", typed), ("reason", "Because"));
        Assert.That(card.Text, Does.StartWith($"**Ban from the server, {shown}.**"));
        Assert.That(await Confirm(card), Does.StartWith("Bob is banned from the server, "));
    }

    [Test]
    [Description("Everything else is refused, so nobody guesses with bans. The reason is shown again, and a button opens the form again.")]
    public async Task UnclearLength()
    {
        await Prepare();
        var page = await Pick(await OpenPage("Ban"), "Another length");
        foreach (var typed in new[] { "3", "days", "3 m", "0 days", "-3 days", "1.5 days", "3 years", "4000 months", "999999 weeks", "3 days 2 hours", "*x*", "\u200B" })
        {
            Clock.Now += TimeSpan.FromMinutes(1);
            var answer = await Send(page, "Write the length and the reason", ("length", typed), ("reason", "Set the *bar* on fire"));
            Assert.That(answer.Text, Does.StartWith("I can't read ").And.Contain(@"Set the \*bar\* on fire"), typed);
            Assert.That(answer.Text, Does.Not.Contain("*x*"));
            Assert.That(Labels(answer), Is.EqualTo(new[] { "Write it again", "Back to the player", "Main menu" }), typed);
        }

        var again = await Send(page, "Write the length and the reason", ("length", "x"), ("reason", new string('*', 500)));
        var card = await Send(again, "Write it again", ("length", "3 days"), ("reason", "Because"));
        Assert.That(card.Text, Does.Contain("for 3 days"));
        Assert.That(await Bans(Bob), Is.Empty);
    }

    [Test]
    [Description("The rank rule, the limit per hour and the exception for owners are those of the slash command.")]
    public async Task RulesOfTheCommand()
    {
        await Prepare();
        await Set(ClerkCVars.StaffActionsPerHour, 1);
        var host = await AddAccount("Chief");
        await GiveRights(host, AllRights | AdminFlags.Host);

        async Task<FakeInteraction> TryBan(string name)
        {
            return await Send(await Pick(await OpenPage("Ban", name), "Permanent"), "Write the reason", ("reason", "Because"));
        }

        Assert.That((await TryBan("Chief")).Text, Does.StartWith("This person has the same rights as you"));
        Assert.That((await TryBan("Boss")).Text, Does.StartWith("This person has the same rights as you"), "Oneself.");
        await Confirm(await TryBan("Bob"));
        var limited = await TryBan("Bob");
        Assert.That(limited.Text, Does.StartWith("That was your last ban, role ban or kick").And.EndsWith("You had written:\nBecause"));
        Assert.That(Labels(limited), Is.EqualTo(new[] { "Back to the player", "Main menu" }));
        Assert.That(Log.Last(), Does.Contain("refused: That was your last ban"));

        await Set(ClerkCVars.OwnerIds, StaffDiscord.ToString());
        await Confirm(await TryBan("Bob"));
        await Confirm(await TryBan("Chief"));
        Assert.That(((await Bans(Bob)).Count, (await Bans(host)).Count), Is.EqualTo((2, 1)));
        Assert.That((await TryBan("Boss")).Text, Does.StartWith("This person has the same rights as you"), "Owners can't ban themselves.");
    }

    [Test]
    [Description("The second click still does nothing after the stop switch, or without the right.")]
    public async Task WaitingClicks()
    {
        await Prepare();
        var page = await Pick(await OpenPage("Ban"), "Permanent");
        var card = await Send(page, "Write the reason", ("reason", "Because"));
        await Switch(false);
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("Staff actions from Discord are switched off."));
        await Switch(true);

        card = await Send(page, "Write the reason", ("reason", "Because"));
        await GiveRights(Staff, AllRights & ~AdminFlags.Ban);
        Assert.That((await ClickIn(card, "Confirm")).Text, Does.StartWith("That needs the right \"Ban\""));
        Assert.That(await Bans(Bob), Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    [Description("Whoever cancels a card, or confirms it too late, gets the typed text back and a button for the same form. The staff log knows of the card.")]
    public async Task WriteAgain(bool late)
    {
        await Prepare();
        var page = await Pick(await OpenPage("Ban"), "3 days");
        var card = await Send(page, "Write the reason", ("reason", "Set the *bar* on fire"));
        Assert.That(Log.Last(), Does.Contain("Boss").And.EndsWith("used \"staff-ban-reason\"."));
        if (late)
            Clock.Now += TimeSpan.FromMinutes(1);

        var ended = await ClickIn(card, late ? "Confirm" : "Cancel");
        CheckLimits(ended);
        Assert.That(ended.Text,
            Does.StartWith(late ? "That paper is too old" : "Nothing happened.").And.EndsWith("You had written:\nSet the \\*bar\\* on fire"));
        Assert.That(Labels(ended), Is.EqualTo(new[] { "Write it again", "Back to the player", "Main menu" }));
        Assert.That((await Send(ended, "Write it again", ("reason", "Because"))).Text, Does.Contain("for 3 days.").And.Contain("Because"));

        // The longest text that fits into a form, with nothing but signs that need another one before them.
        card = await Send(await OpenCard("Bob"), "Warn", ("text", new string('*', 1500)));
        CheckLimits(await ClickIn(card, "Cancel"));
        Assert.That(await Bans(Bob), Is.Empty);
    }

    [Test]
    [Description("A card whose two buttons are dead, as after a restart, still has a way back. The card of a slash command has none.")]
    public async Task DeadCard()
    {
        await Prepare();
        var page = await Pick(await OpenPage("Ban"), "Permanent");
        var card = await Send(page, "Write the reason", ("reason", "Because"));
        await Confirm(card);
        foreach (var label in new[] { "Confirm", "Cancel" })
        {
            var dead = await ClickIn(card, label);
            Assert.That(dead.Answers, Is.Empty, label);
            Assert.That(dead.FollowUps.Single().Post.Text, Does.StartWith("That paper is too old"), label);
        }

        Assert.That((await ClickIn(card, "Back to the player")).Text, Does.Contain(Bob.ToString()));
        Assert.That(await Bans(Bob), Has.Count.EqualTo(1));

        var command = await Command(StaffDiscord, "ban", ("player", "Bob"), ("reason", "Because"), ("unit", "permanent"));
        Assert.That(Labels(command), Is.EqualTo(new[] { "Confirm", "Cancel" }));
        var cancelled = await ClickIn(command, "Cancel");
        Assert.That((cancelled.Text, Labels(cancelled).Count), Is.EqualTo(("Nothing happened. I like those best.", 0)));
    }

    #endregion

    #region Role bans

    [Test]
    [Description("All roles are in the list, however many there are, and every one leads to its own page.")]
    public async Task AllRoles()
    {
        await Prepare();
        var page = await OpenPage("Role ban");
        Assert.That(Labels(page), Is.EqualTo(new[] { "Previous page", "Next page", "Find a role by name", "Back to the player", "Main menu" }));
        var values = new List<string>();
        while (true)
        {
            // The clicks have a limit.
            Clock.Now += TimeSpan.FromMinutes(1);
            values.AddRange(page.Answers.Last().Menus.Single().Options.Select(o => o.Value));
            if (page.Answers.Last().Buttons.Single(b => b.Label == "Next page").Disabled)
                break;
            page = await ClickIn(page, "Next page");
            CheckLimits(page);
        }

        Assert.That(values, Is.Unique);
        await Server.WaitAssertion(() =>
        {
            var expected = _prototypes.EnumeratePrototypes<JobPrototype>().Select(j => $"job:{j.ID}")
                .Concat(_prototypes.EnumeratePrototypes<AntagPrototype>().Select(a => $"antag:{a.ID}"))
                .Concat(_prototypes.EnumeratePrototypes<DepartmentPrototype>().Where(d => d.Roles.Count > 0).Select(d => $"department:{d.ID}"));
            Assert.That(values, Is.EquivalentTo(expected));
        });

        var lists = new List<string>();
        foreach (var value in values)
        {
            Clock.Now += TimeSpan.FromSeconds(10);
            var lengths = await Choose(StaffDiscord, page.Answers.Last().Menus.Single().Id, StaffChannel, value);
            CheckLimits(lengths);
            lists.Add(lengths.Answers.Last().Menus.Single().Id);
        }

        Assert.That(lists, Is.Unique, "No two roles share a key.");
    }

    [Test]
    [Description("A role ban goes over role, length and reason, with a length from the list or a typed one.")]
    public async Task RoleBan()
    {
        await Prepare();
        var page = await Pick(await OpenPage("Role ban"), "Medical (whole department)");
        Assert.That(page.Text, Does.StartWith(@"**Ban from Medical \(whole department\).**"));
        page = await Pick(page, "1 week");
        Assert.That(page.Text, Does.StartWith(@"**Ban from Medical \(whole department\).**"));
        Assert.That(Labels(page), Is.EqualTo(new[] { "Write the reason", "Another role", "Back to the player", "Main menu" }));
        var card = await Send(page, "Write the reason", ("reason", "Because"));
        Assert.That(card.Text, Does.StartWith(@"**Ban from Medical \(whole department\), for 1 week.**"));
        Assert.That(await Confirm(card), Does.Contain("is banned from Medical"));
        var ban = (await Bans(Bob, BanType.Role)).Single();
        await Server.WaitAssertion(() =>
            Assert.That(ban.Roles!.Value.Select(r => r.RoleId), Is.EquivalentTo(_prototypes.Index(Medical).Roles.Select(j => j.Id))));
        Assert.That(await Bans(Bob), Is.Empty, "It is no ban from the server.");

        // By name, and with a typed length. A wrong length keeps the role.
        var found = await Send(await ClickIn(page, "Another role"), "Find a role by name", ("role", "captain"));
        Assert.That(found.Text, Does.Contain("These roles have that in their name.").And.Not.Contain("there may be more"));
        var jobs = await Send(found, "Find a role by name", ("role", "(job)"));
        Assert.That(jobs.Answers.Last().Menus.Single().Options, Has.Count.EqualTo(25));
        Assert.That(jobs.Text, Does.EndWith("type a longer part of the name."));
        page = await Pick(await Pick(found, "Captain (job)"), "Another length");
        var unclear = await Send(page, "Write the length and the reason", ("length", "x"), ("reason", "Because"));
        card = await Send(unclear, "Write it again", ("length", "5 days"), ("reason", "Because"));
        Assert.That(card.Text, Does.StartWith(@"**Ban from Captain \(job\), for 5 days.**"));
        await Confirm(card);
        Assert.That((await Bans(Bob, BanType.Role)).Single(b => b.Id != ban.Id).Roles!.Value.Single(),
            Is.EqualTo(new BanRoleDef(BanManager.DbTypeJob, Captain.Id)));

        var none = await Send(found, "Find a role by name", ("role", "*nobody*"));
        Assert.That(none.Text, Does.Contain("No role has that in its name."));
        Assert.That(none.Answers.Last().Menus.Single().Options, Has.Count.EqualTo(25));
        Assert.That((await ClickIn(found, "All roles")).Answers.Last().Menus.Single().Options, Has.Count.EqualTo(25));
    }

    #endregion

    #region Lifting bans

    [Test]
    [Description("Server bans and role bans stand in one list. A chosen one is lifted with a reason. Without any there is no list.")]
    public async Task Unban()
    {
        await Prepare();
        var none = await OpenPage("Unban");
        Assert.That(none.Text, Does.StartWith("There is no active ban to lift."));
        Assert.That(none.Answers.Last().Menus, Is.Empty);
        Assert.That(Labels(none), Is.EqualTo(new[] { "Back to the player", "Main menu" }));

        var loud = await AddBan("Loud **@everyone**", Bob);
        var role = await Command(StaffDiscord, "roleban", ("player", "Bob"), ("role", "Captain"), ("reason", "Rude"), ("unit", "permanent"));
        await ClickIn(role, "Confirm");
        await AddBan("Somebody else", await AddAccount("Eve"));

        var page = await OpenPage("Unban");
        var options = page.Answers.Last().Menus.Single().Options;
        Assert.That(options.Select(o => o.Label),
            Is.EqualTo(new[] { $"{loud + 1}: role ban, no end date: Rude", $"{loud}: server ban, no end date: Loud **@everyone**" }));
        Assert.That(Labels(page), Does.Not.Contain("Write the reason"));

        var picked = await Pick(page, options[1].Label);
        Assert.That(ChosenIn(picked), Is.EqualTo(options[1].Label));
        var card = await Send(picked, "Write the reason", ("reason", "A mistake"));
        Assert.That(card.Text, Does.StartWith($"**Lift server ban {loud}.**").And.Contain("A mistake").And.Not.Contain("**@everyone**"));

        // The command lifts it before the second click here.
        var command = await Command(StaffDiscord, "unban", ("player", "Bob"), ("ban", loud.ToString()), ("reason", "Faster"));
        await ClickIn(command, "Confirm");
        const string again = "You had written:\nA mistake";
        Assert.That(await Confirm(card), Is.EqualTo($"Somebody has lifted ban {loud} already.\n{again}"));
        Assert.That((await Send(picked, "Write the reason", ("reason", "A mistake"))).Text,
            Is.EqualTo($"Somebody has lifted ban {loud} already.\n{again}"));
        var gone = await Choose(page, options[1].Label);
        Assert.That(gone.Text, Does.Contain("over or lifted already"));
        Assert.That(gone.Answers.Last().Menus.Single().Options, Has.Count.EqualTo(1));

        card = await Send(await Pick(gone, options[0].Label), "Write the reason", ("reason", "Enough"));
        Assert.That(await Confirm(card), Is.EqualTo($"Ban {loud + 1} is lifted."));
        Assert.That((await Bans(Bob, BanType.Role)).Single().Unban?.UnbanningAdmin, Is.EqualTo((NetUserId?) Staff));
        Assert.That(Log[^2], Does.Contain($"lifts role ban {loud + 1} of Bob").And.Contain("Enough"));
        Assert.That((await ClickIn(page, "Back to the player")).Text, Does.Contain(Bob.ToString()));
        Assert.That((await OpenPage("Unban")).Answers.Last().Menus, Is.Empty);
    }

    [Test]
    [Description("More bans than fit into one list have pages, and the page stays when one is chosen.")]
    public async Task ManyBans()
    {
        await Prepare();
        for (var i = 0; i < 27; i++)
        {
            await AddBan($"Reason {i} {new string('x', 200)}", Bob);
        }

        var page = await OpenPage("Unban");
        Assert.That(page.Answers.Last().Menus.Single().Options, Has.Count.EqualTo(25));
        page = await ClickIn(page, "Next page");
        CheckLimits(page);
        var options = page.Answers.Last().Menus.Single().Options;
        Assert.That(options, Has.Count.EqualTo(2));
        var picked = await Pick(page, options[1].Label);
        Assert.That(picked.Answers.Last().Menus.Single().Options.Select(o => o.Value), Is.EqualTo(options.Select(o => o.Value)));
        Assert.That(Labels(picked), Is.EqualTo(new[] { "Previous page", "Next page", "Write the reason", "Back to the player", "Main menu" }));
    }

    #endregion

    #region Looking things up

    [Test]
    [Description("Record and links open below the card, which stays, and the staff log says who was looked up.")]
    public async Task LookupAndLinks()
    {
        await Prepare();
        await Link(PlayerDiscord, Bob);
        var card = await OpenCard("Bob");
        var record = await ClickIn(card, "Look up");
        CheckLimits(record);
        Assert.That(record.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(record.Answers.Last().Embeds.Single().Title, Is.EqualTo("Bob"));
        Assert.That(Log.Last(), Does.Contain("the record of Bob"));

        var links = await ClickIn(card, "Links");
        CheckLimits(links);
        Assert.That(links.Acknowledged, Is.EqualTo(ClerkAck.Private));
        Assert.That(links.Text, Is.EqualTo((await Command(StaffDiscord, "links show", ("player", "Bob"))).Text));
        Assert.That(Log.Count(line => line.Contains("\"staff-links\"") && line.Contains("Bob")), Is.EqualTo(1));
    }

    #endregion

    #region Odd ids and names

    [Test]
    [Description("Ids that no button has lead to a plain answer: no player, no severity, no length, no role, a ban of somebody else.")]
    public async Task ForgedIds()
    {
        await Prepare();
        var foreign = await AddBan("Other", await AddAccount("Eve"));
        var bob = Bob.UserId.ToString("N");
        (string, string)[] fields = [("reason", "Because"), ("text", "Because"), ("length", "3 days"), ("role", "Captain")];
        (string Id, string Answer)[] forms =
        [
            ("staff-warn:Bob", "I have no form for that."),
            ($"staff-warn:{Guid.NewGuid():N}", "I know nobody called "),
            ($"staff-note-text:{bob}", "I have no form for that."),
            ($"staff-note-text:{bob}:7-True", "I have no form for that."),
            ($"staff-note-text:{bob}:High-maybe", "I have no form for that."),
            ($"staff-ban-reason:{bob}", "Say how long:"),
            ($"staff-ban-reason:{bob}:3-years", "Say how long:"),
            ($"staff-ban-reason:{bob}:0-days", "Say how long:"),
            ($"staff-ban-reason:{bob}:3", "Say how long:"),
            ($"staff-ban-reason:{bob}:3-days:", "I know no role"),
            ($"staff-ban-reason:{bob}:3-days:00000000", "I know no role"),
            ($"staff-ban-other:{bob}:other:Captain", "I know no role"),
            ("staff-roleban-find:Bob", "I have no form for that."),
            ($"staff-unban-reason:{bob}:{foreign}", "There is no ban with that number that names Bob."),
            ($"staff-unban-reason:{bob}", "There is no ban with that number that names Bob."),
        ];
        foreach (var (id, text) in forms)
        {
            Clock.Now += TimeSpan.FromMinutes(1);
            var answer = await Submit(StaffDiscord, $"nc:{id}", StaffChannel, fields);
            Assert.That(answer.Text, Does.StartWith(text), id);
            Assert.That(Labels(answer), Does.Contain("Main menu").And.Not.Contain("Confirm"), id);
        }

        foreach (var route in new[] { "staff-note", "staff-ban", "staff-roleban", "staff-unban" })
        {
            Assert.That((await Click(StaffDiscord, $"nc:{route}:Bob")).Text, Is.EqualTo("I have no form for that."), route);
        }

        // Choices that are not in the list.
        Assert.That(ChosenIn(await Choose(StaffDiscord, $"nc:staff-note-severity:{bob}", StaffChannel, "7")), Is.Null);
        Assert.That(ChosenIn(await Choose(StaffDiscord, $"nc:staff-ban-length:{bob}", StaffChannel, "9-days")), Is.Null);
        Assert.That((await Choose(StaffDiscord, $"nc:staff-ban-length:{bob}:00000000", StaffChannel, "1-days")).Text, Does.StartWith("I know no role"));
        Assert.That((await Choose(StaffDiscord, $"nc:staff-roleban-pick:{bob}", StaffChannel, "job:Nobody")).Text, Does.StartWith("I know no role"));
        Assert.That((await Click(StaffDiscord, $"nc:staff-lookup:{Guid.NewGuid():N}")).Text, Does.StartWith("I have no file on anybody"));
        Assert.That(await Bans(Bob), Is.Empty);
    }

    [Test]
    [Description("Names with signs that Discord interprets stand as they are on every page and in the staff log.")]
    public async Task OddNames()
    {
        const string name = "**@everyone** `x` <@1>";
        await Prepare();
        var account = await AddAccount(name);
        var card = await OpenCard(account.ToString());
        var ban = await Pick(await ClickIn(card, "Ban"), "Permanent");
        var pages = new List<FakeInteraction>
        {
            await ClickIn(card, "Note"),
            await ClickIn(card, "Role ban"),
            await ClickIn(card, "Unban"),
            await ClickIn(card, "Links"),
            ban,
            await Send(ban, "Write the reason", ("reason", "<@1> `y`")),
        };
        pages.Add(await ClickIn(pages[^1], "Confirm"));
        pages.Add(await ClickIn(card, "Unban"));
        foreach (var text in pages.Select(p => p.Text!).Concat(Log))
        {
            Assert.That(text, Does.Not.Contain("**@everyone**").And.Not.Contain("<@1>").And.Not.Contain(" `x`").And.Not.Contain(" `y`"));
        }

        Assert.That((await Bans(account)).Single().Reason, Does.Contain("`y`"));
    }

    [Test]
    [Description("The account counts, not the name: a menu that is open for hours still means the same player after a change of names.")]
    public async Task OldMenu()
    {
        await Prepare();
        var page = await Pick(await OpenPage("Ban"), "Permanent");
        await OnServer(async () =>
        {
            await Db.UpdatePlayerRecordAsync(Bob, "Robert", System.Net.IPAddress.Loopback, null);
            return true;
        });
        var other = await AddAccount("Bob");
        Clock.Now += TimeSpan.FromHours(10);
        await ChangeState(ClerkState.Connecting);
        await ChangeState(ClerkState.Ready);

        var card = await Send(page, "Write the reason", ("reason", "Because"));
        Assert.That(card.Text, Does.Contain("Robert").And.Contain(Bob.ToString()));
        await Confirm(card);
        Assert.That(((await Bans(Bob)).Count, (await Bans(other)).Count), Is.EqualTo((1, 0)));
    }

    #endregion
}
