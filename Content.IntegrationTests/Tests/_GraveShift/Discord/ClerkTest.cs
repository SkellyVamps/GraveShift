// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Standing;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Microsoft.Data.Sqlite;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Shared set-up of the tests of the Discord bot: a fake Discord in the place of the real one, a clock that only moves when it is told
/// to, and people who write, click and send forms. Nothing goes to the real Discord.
/// </summary>
public abstract class ClerkTest : GameTest
{
    /// <summary>
    /// The test player on Discord. They are linked after <see cref="LinkPlayer"/>.
    /// </summary>
    protected const ulong PlayerDiscord = 1001;

    /// <summary>
    /// Somebody on Discord who is not linked.
    /// </summary>
    protected const ulong Stranger = 1002;

    protected const ulong StaffLogChannel = 2001;
    protected const ulong StaffChannel = 2002;
    protected const ulong LinkChannel = 2003;

    /// <summary>
    /// For cards about updates. A test that wants them sets "discord.update_channel_id".
    /// </summary>
    protected const ulong UpdateChannel = 2004;

    /// <summary>
    /// A channel that no setting names.
    /// </summary>
    protected const ulong OtherChannel = 2099;

    // Dirty: the test player gets a link in the database, and tests change settings.
    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
    };

    [SidedDependency(Side.Server)] protected readonly ClerkSystem Clerk = default!;
    [SidedDependency(Side.Server)] protected readonly IServerDbManager Db = default!;
    [SidedDependency(Side.Server)] protected readonly IAdminManager Admins = default!;

    protected FakeClerkDiscord Discord = default!;
    protected readonly TestClock Clock = new();

    /// <summary>
    /// Accounts that a test has made in the database. They are removed after it.
    /// </summary>
    protected readonly List<NetUserId> MadeAccounts = new();

    // What the bot stores, patrons, and bans and notes, which these tests also make. What depends on a row has to come before it.
    private static readonly string[] Tables =
    [
        "gs_ahelp_outbox",
        "gs_ahelp_pending",
        "gs_ban_appeal",
        "gs_discord_action",
        "gs_discord_message",
        "gs_discord_role",
        "gs_discord_role_post",
        "gs_discord_settings",
        "gs_link_reward",
        "rmc_patron_lobby_messages",
        "rmc_patron_round_end_nt_shoutouts",
        "rmc_patrons",
        "rmc_linking_codes",
        "rmc_linked_accounts",
        "rmc_linked_accounts_logs",
        "rmc_discord_accounts",
        "ban",
        "admin_messages",
        "admin_notes",
    ];

    private readonly Dictionary<string, object> _oldSettings = new();
    private bool _hasEntry;
    private IClerkDiscord? _realDiscord;

    /// <summary>
    /// A clock that stands still until <see cref="Now"/> is changed. Its timers go off at that moment.
    /// </summary>
    protected sealed class TestClock : TimeProvider
    {
        private readonly object _lock = new();
        private readonly HashSet<TestTimer> _timers = new();
        private DateTimeOffset _now = new(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);

        public DateTimeOffset Now
        {
            get
            {
                lock (_lock)
                {
                    return _now;
                }
            }
            set
            {
                List<TestTimer> due;
                lock (_lock)
                {
                    _now = value;
                    due = _timers.Where(t => t.Due <= value).OrderBy(t => t.Due).ToList();
                    _timers.ExceptWith(due);
                }

                foreach (var timer in due)
                {
                    timer.Ring();
                }
            }
        }

        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new TestTimer(this, () => callback(state));
            timer.Change(dueTime, period);
            return timer;
        }

        private sealed class TestTimer(TestClock clock, Action ring) : ITimer
        {
            public DateTimeOffset Due { get; private set; }

            public void Ring() => ring();

            // Timers that ring again and again are not needed here.
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                lock (clock._lock)
                {
                    clock._timers.Remove(this);
                    if (dueTime < TimeSpan.Zero)
                        return true;

                    Due = clock._now + dueTime;
                    clock._timers.Add(this);
                    return true;
                }
            }

            public void Dispose()
            {
                lock (clock._lock)
                {
                    clock._timers.Remove(this);
                }
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    /// <summary>
    /// Whether the clock moves on by itself when the bot waits for another try after a fault at Discord. Otherwise a handler that waits for the
    /// outbox would never come to an end. For features with such handlers.
    /// </summary>
    protected virtual bool ClockGoesOn => false;

    /// <summary>
    /// The account of the test player.
    /// </summary>
    protected NetUserId Player => ServerSession!.UserId;

    public override async Task DoSetup()
    {
        await base.DoSetup();

        Discord = new FakeClerkDiscord();
        Discord.Join(PlayerDiscord, "Discord name of the player");
        Discord.Join(Stranger, "Discord name of a stranger");

        await Set(ClerkCVars.StaffLogChannel, StaffLogChannel.ToString());
        await Set(ClerkCVars.StaffCommandChannels, StaffChannel.ToString());
        await Set(ClerkCVars.LinkChannel, LinkChannel.ToString());
        await Server.WaitPost(() =>
        {
            ForgetRounds();
            Clerk.Clock = Clock;
            _realDiscord = Clerk.UseDiscord(Discord);
        });
        await Settle();
    }

    public override async Task DoTeardown()
    {
        if (_realDiscord != null)
        {
            await Server.WaitPost(() =>
            {
                // Takes the file of the stop switch away too.
                if (!Clerk.StaffActionsAllowed)
                    Clerk.SetStaffActions(true, "test");
                Clerk.UseDiscord(_realDiscord);
                Clerk.Clock = TimeProvider.System;
                foreach (var (name, value) in _oldSettings)
                {
                    Server.CfgMan.SetCVar(name, value);
                }
            });

            // The database goes on to the next test.
            await OnServer(async () =>
            {
                if (_hasEntry && await Db.GetAdminDataForAsync(Player) != null)
                    await Db.RemoveAdminAsync(Player);
                return true;
            });
            await Server.WaitPost(ClearDatabase);
            if (_hasEntry)
                await Server.WaitPost(() => Admins.ReloadAdmin(ServerSession!));
        }

        await base.DoTeardown();
    }

    /// <summary>
    /// An earlier test on this server may have ended a round whose points were never settled. The bot would wait for that.
    /// </summary>
    private void ForgetRounds()
    {
        var standing = SEntMan.System<ClerkStandingSystem>();
        foreach (var name in new[] { "_played", "_settled" })
        {
            var field = typeof(ClerkStandingSystem).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null);
            field!.SetValue(standing, 0);
        }
    }

    private void ClearDatabase()
    {
        var field = Db.GetType().GetField("_sqliteInMemoryConnection", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field?.GetValue(Db) is not SqliteConnection connection)
            throw new InvalidOperationException("The test server has no in-memory database, so the traces of this test can't be removed.");

        void Run(string text, NetUserId? account = null)
        {
            using var command = connection.CreateCommand();
            command.CommandText = text;
            if (account is { } id)
                command.Parameters.AddWithValue("$account", id.UserId);
            command.ExecuteNonQuery();
        }

        foreach (var table in Tables)
        {
            Run($"DELETE FROM {table};");
        }

        // Other tests on this server expect that the first ban they make has the number 1, and the first that they lift too.
        Run("DELETE FROM sqlite_sequence WHERE name IN ('ban', 'unban');");

        foreach (var account in MadeAccounts)
        {
            Run("DELETE FROM admin WHERE user_id = $account;", account);
            Run("DELETE FROM play_time WHERE player_id = $account;", account);
            Run("DELETE FROM player WHERE user_id = $account;", account);
        }
    }

    /// <summary>
    /// Changes a setting until the end of the test.
    /// </summary>
    protected async Task Set<T>(CVarDef<T> setting, T value) where T : notnull
    {
        await Server.WaitPost(() =>
        {
            _oldSettings.TryAdd(setting.Name, Server.CfgMan.GetCVar(setting));
            Server.CfgMan.SetCVar(setting, value);
        });
    }

    /// <summary>
    /// Links the test player to a person on Discord as their main account, as a player does with a code from the lobby.
    /// </summary>
    /// <param name="confirm">Whether they have also confirmed in the game that this person may use their staff rights.</param>
    protected async Task LinkPlayer(ulong user = PlayerDiscord, bool confirm = true)
    {
        await OnServer(async () =>
        {
            var code = Guid.NewGuid();
            await Db.SetLinkingCode(Player, code);

            // The database notes the time of a code with the real clock.
            var result = await Db.RedeemLinkCodeAsync(user, code, TimeSpan.FromHours(1), DateTimeOffset.UtcNow);
            Assert.That(result.Status, Is.EqualTo(RedeemLinkCodeStatus.Linked));
            if (confirm)
                Assert.That(await Db.ConfirmDiscordRightsAsync(Player, user, Clock.Now));
            return true;
        });
    }

    /// <summary>
    /// Puts a server ban on an account, without the game doing anything about it.
    /// </summary>
    protected async Task Ban(NetUserId account, DateTimeOffset? end = null)
    {
        await OnServer(() => Db.AddBanAsync(new BanDef(null,
            BanType.Server,
            [account],
            [],
            [],
            DateTimeOffset.UtcNow - TimeSpan.FromDays(2),
            end,
            [],
            TimeSpan.Zero,
            "test",
            NoteSeverity.High,
            null,
            null)));
    }

    /// <summary>
    /// Gives the test player an admin entry with exactly these rights, or takes it away with <see cref="AdminFlags.None"/>. Without this,
    /// the player is a host, because they play on the same computer as the server.
    /// </summary>
    protected Task SetRights(AdminFlags flags)
    {
        return SetEntry(flags == AdminFlags.None
            ? null
            : new Admin
            {
                Flags = AdminFlagsHelper.FlagsToNames(flags).Select(f => new AdminFlag { Flag = f }).ToList(),
            });
    }

    /// <summary>
    /// Puts this entry in the place of the present one, and has the game read it. The account is filled in here.
    /// </summary>
    protected async Task SetEntry(Admin? entry)
    {
        _hasEntry = true;
        await Set(CCVars.ConsoleLoginLocal, false);
        await OnServer(async () =>
        {
            if (await Db.GetAdminDataForAsync(Player) != null)
                await Db.RemoveAdminAsync(Player);

            if (entry != null)
            {
                entry.UserId = Player.UserId;
                await Db.AddAdminAsync(entry);
            }

            return true;
        });

        // It gives no sign when it is done, but always sends this event at the end if there was or is something.
        var done = false;
        void OnChanged(AdminPermsChangedEventArgs args) => done = true;
        await Server.WaitPost(() =>
        {
            Admins.OnPermsChanged += OnChanged;
            Admins.ReloadAdmin(ServerSession!);
        });
        for (var i = 0; i < 100 && !done; i++)
        {
            await Server.WaitRunTicks(1);
            await Task.Delay(1);
        }

        await Server.WaitPost(() => Admins.OnPermsChanged -= OnChanged);
    }

    #region What people do on Discord. Each waits until the bot is done.

    /// <summary>
    /// An answer that can be longer than one message, with all of its parts.
    /// </summary>
    protected static string WholeText(FakeInteraction answer) => string.Join('\n', answer.FollowUps.Select(f => f.Post.Text).Prepend(answer.Text));

    /// <summary>
    /// Uses a slash command.
    /// </summary>
    /// <param name="name">"link" or "links show".</param>
    protected Task<FakeInteraction> Command(ulong user, string name, params (string Name, string Value)[] options)
    {
        return CommandIn(user, StaffChannel, name, options);
    }

    /// <inheritdoc cref="Command"/>
    protected Task<FakeInteraction> CommandIn(ulong user, ulong channel, string name, params (string Name, string Value)[] options)
    {
        // Nobody types faster than the bot allows.
        Clock.Now += TimeSpan.FromSeconds(2);
        return Interact(new FakeInteraction(Discord)
        {
            User = user,
            Channel = channel,
            Kind = ClerkInteractionKind.Command,
            Route = name,
            Values = options.ToDictionary(o => o.Name, o => o.Value),
        });
    }

    /// <summary>
    /// Clicks a button with this id, whether it exists somewhere or not.
    /// </summary>
    protected Task<FakeInteraction> Click(ulong user, string id, ulong channel = StaffChannel, ulong? message = null)
    {
        return Interact(new FakeInteraction(Discord)
        {
            User = user,
            Channel = channel,
            Message = message,
            Kind = ClerkInteractionKind.Button,
            Route = id,
        });
    }

    /// <summary>
    /// Clicks the button with this label in the last answer to a command or click.
    /// </summary>
    protected Task<FakeInteraction> ClickIn(FakeInteraction answer, string label, ulong? user = null)
    {
        var button = answer.Answers.Last().Buttons.Single(b => b.Label == label);
        return Click(user ?? answer.User, button.Id, answer.Channel);
    }

    /// <summary>
    /// Chooses in the drop-down lists of the last answer, by the text that people see.
    /// </summary>
    protected Task<FakeInteraction> Choose(FakeInteraction answer, string label, ulong? user = null)
    {
        var found = answer.Answers.Last().Menus.SelectMany(m => m.Options.Where(o => o.Label == label).Select(o => (m.Id, o.Value))).ToList();
        Assert.That(found, Has.Count.EqualTo(1), answer.Text);
        return Choose(user ?? answer.User, found[0].Id, answer.Channel, found[0].Value);
    }

    /// <summary>
    /// Sends a choice in a list with this id, whether it exists somewhere or not.
    /// </summary>
    protected Task<FakeInteraction> Choose(ulong user, string id, ulong channel, params string[] values)
    {
        return Interact(new FakeInteraction(Discord)
        {
            User = user,
            Channel = channel,
            Kind = ClerkInteractionKind.Menu,
            Route = id,
            Selected = values,
        });
    }

    /// <summary>
    /// Fills in the form that a click has opened, and sends it.
    /// </summary>
    protected Task<FakeInteraction> Submit(FakeInteraction opened, params (string Field, string Text)[] fields)
    {
        Assert.That(opened.Form, Is.Not.Null, "No form was opened.");
        Assert.That(fields.Select(f => f.Field), Is.SubsetOf(opened.Form!.Fields.Select(f => f.Id)));
        return Submit(opened.User, opened.Form.Id, opened.Channel, fields);
    }

    /// <summary>
    /// Sends a form with this id, whether it was opened or not.
    /// </summary>
    protected Task<FakeInteraction> Submit(ulong user, string id, ulong channel, params (string Field, string Text)[] fields)
    {
        return Interact(new FakeInteraction(Discord)
        {
            User = user,
            Channel = channel,
            Kind = ClerkInteractionKind.Form,
            Route = id,
            Values = fields.ToDictionary(f => f.Field, f => f.Text),
        });
    }

    protected async Task<FakeInteraction> Interact(FakeInteraction interaction)
    {
        Discord.Interact(interaction);
        await Settle();
        return interaction;
    }

    /// <summary>
    /// Writes a message in a channel or thread.
    /// </summary>
    protected async Task<ClerkMessage> Say(ulong user, ulong channel, string text, bool attachments = false)
    {
        var message = Discord.Write(user, channel, text, attachments);
        await Settle();
        return message;
    }

    #endregion

    /// <summary>
    /// The messages of the bot that can be seen in a channel or thread now, oldest first.
    /// </summary>
    protected List<FakeMessage> Sent(ulong channel)
    {
        return Discord.Messages.Where(m => m.Channel == channel && !m.Private && !m.Deleted).ToList();
    }

    /// <summary>
    /// The private messages that somebody got from the bot.
    /// </summary>
    protected List<FakeMessage> SentPrivately(ulong user)
    {
        return Discord.Messages.Where(m => m.Channel == user && m.Private).ToList();
    }

    /// <summary>
    /// The connection to Discord changes, and the bot has noticed it.
    /// </summary>
    protected async Task ChangeState(ClerkState state)
    {
        Discord.SetState(state);
        await Settle();
    }

    /// <summary>
    /// Moves the clock and lets the bot do what it does every few seconds.
    /// </summary>
    protected async Task Pass(TimeSpan time)
    {
        Clock.Now += time;
        await Server.WaitPost(() => _ = Clerk.Beat());
        await Settle();
    }

    /// <summary>
    /// Runs work on the server's main thread to its end. While it waits, the server goes on.
    /// </summary>
    protected async Task<T> OnServer<T>(Func<Task<T>> work)
    {
        Task<T>? task = null;
        await Server.WaitPost(() => task = work());
        for (var i = 0; i < 600 && !task!.IsCompleted; i++)
        {
            await Server.WaitRunTicks(1);
            await Task.Delay(1);
        }

        Assert.That(task!.IsCompleted, "The work on the server did not come to an end.");
        return await task;
    }

    /// <summary>
    /// Waits until the bot has nothing left to do.
    /// </summary>
    protected async Task Settle()
    {
        // Something new can start at the end of something else, so it has to be idle for a few ticks.
        var idle = 0;
        var waiting = 0;
        for (var i = 0; i < 2000 && idle < 3; i++)
        {
            await Server.WaitRunTicks(1);
            if (Clerk.IsIdle)
            {
                idle++;
                continue;
            }

            idle = 0;
            await Task.Delay(1);

            // Some ticks, because what the outbox has done may not have come back to the handler yet.
            waiting = ClockGoesOn && Clerk.Outbox is { AtRest: true, Waiting: > 0 } ? waiting + 1 : 0;
            if (waiting < 20)
                continue;

            waiting = 0;
            Clock.Now += TimeSpan.FromSeconds(1);
        }

        Assert.That(idle, Is.EqualTo(3), "The bot did not come to rest.");
    }
}
