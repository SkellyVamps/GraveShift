// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Utility;
using ClientBwoinkSystem = Content.Client.Administration.Systems.BwoinkSystem;

namespace Content.IntegrationTests.Tests._GraveShift.Administration;

/// <summary>
/// Admin help between the game and the Discord bot, as far as it is the game's part.
/// </summary>
[TestFixture, TestOf(typeof(BwoinkSystem))]
public sealed class BwoinkBotTest : GameTest
{
    private const string Color = "#12AB34FF";
    private static readonly NetUserId Staff = new(new Guid("aaaaaaaa-0000-0000-0000-000000000001"));

    [SidedDependency(Side.Server)] private BwoinkSystem _bwoink = default!;
    [SidedDependency(Side.Server)] private IAdminManager _admins = default!;
    [SidedDependency(Side.Server)] private RecorderSystem _recorder = default!;
    [SidedDependency(Side.Client)] private ClientBwoinkSystem _clientBwoink = default!;

    private readonly List<SharedBwoinkSystem.BwoinkTextMessage> _received = new();
    private List<AHelpMessageEvent> Events => _recorder.Events;

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        Connected = true,
    };

    /// <summary>
    /// The next test gets the same server.
    /// </summary>
    [TearDown]
    public async Task ResetRelay()
    {
        await Server.WaitPost(() => _bwoink.BotRelay = BwoinkBotRelay.Off);
    }

    private NetUserId Player => ServerSession!.UserId;

    private async Task Listen()
    {
        // The local player of a test is a host.
        await SetAdmin(false);
        _received.Clear();
        Events.Clear();
        await Client.WaitPost(() => _clientBwoink.OnBwoinkTextMessageRecieved += (_, message) => _received.Add(message));
    }

    private async Task SetAdmin(bool admin)
    {
        var session = ServerSession!;
        await Server.WaitPost(() =>
        {
            if (_admins.GetAdminData(session, includeDeAdmin: true) == null)
            {
                if (admin)
                    _admins.PromoteHost(session);
            }
            else if (admin)
                _admins.ReAdmin(session);
            else
                _admins.DeAdmin(session);
        });
        await RunTicksSync(10);
        Assert.That(_admins.HasAdminFlag(session, AdminFlags.Adminhelp), Is.EqualTo(admin));
    }

    /// <summary>
    /// A staff member who is not in the game, or has stepped down there.
    /// </summary>
    private async Task Write(string text, bool adminOnly = false, NetUserId? player = null)
    {
        _received.Clear();
        Events.Clear();
        var admin = new AdminData { Active = false, Title = "Night [bold]Shift", Flags = AdminFlags.Adminhelp | AdminFlags.Ban };
        await Server.WaitPost(() => _bwoink.SendFromDiscord(player ?? Player, text, Staff, "Tes[t]er", admin, Color, adminOnly));
        // Messages to staff wait for the look-up of names, on real time.
        for (var i = 0; i < 30; i++)
        {
            await RunTicksSync(1);
            await Task.Delay(10);
        }
    }

    private static string Plain(SharedBwoinkSystem.BwoinkTextMessage message) => FormattedMessage.RemoveMarkupOrThrow(message.Text);

    [Test]
    [Description("Players see the flag, the title and the colour, and what was written is only text.")]
    public async Task AnswersFromDiscord()
    {
        const string text = @"[color=red] \[x\] \";
        await Listen();
        await Write(text);

        var message = _received.Single();
        Assert.That(Plain(message).Trim(), Is.EqualTo($"[Discord] [Night [bold]Shift] Tes[t]er: {text}"));
        Assert.That(message.Text, Does.Contain($"[color={Color}]"));
        Assert.That((message.UserId, message.TrueSender, message.PlaySound, message.AdminOnly), Is.EqualTo((Player, Staff, true, false)));

        var raised = Events.Single();
        Assert.That((raised.Player, raised.FromStaff, raised.Received, raised.ByWebhook), Is.EqualTo((Player, true, true, false)));
        Assert.That(raised.Line.FromBot && raised.Line.FromWebhook, Is.True);
        Assert.That(raised.Line.Message.Text, Is.EqualTo(text));
        Assert.That(raised.Color, Is.EqualTo(Color));
    }

    [Test]
    [Description("The name that hides staff from players works for answers from Discord too.")]
    public async Task HiddenNames()
    {
        await OverrideCVar(Side.Server, CCVars.AdminAhelpOverrideClientName, "Somebody");
        await Listen();
        await Write("Hello");
        Assert.That(Plain(_received.Single()), Is.EqualTo("[Discord] [Night [bold]Shift] Somebody: Hello"));
    }

    [Test]
    [Description("A line for staff only never reaches the player, wherever they are.")]
    public async Task AdminOnlyLines()
    {
        await Listen();
        await Write("He is lying", adminOnly: true);
        Assert.That(_received, Is.Empty);
        Assert.That(Events.Single().Line.Message.AdminOnly, Is.True);

        await SetAdmin(true);
        await Write("He is lying", adminOnly: true);
        var message = _received.Single();
        Assert.That(message.AdminOnly, Is.True);
        Assert.That(Plain(message), Does.EndWith("[Discord] [Night [bold]Shift] Tes[t]er: He is lying"));
        Assert.That(Events, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task AbsentPlayers()
    {
        await Listen();
        var absent = new NetUserId(Guid.NewGuid());
        await Write("Hello", player: absent);
        Assert.That(_received, Is.Empty);
        var raised = Events.Single();
        Assert.That((raised.Player, raised.Received, raised.ActiveStaff), Is.EqualTo((absent, false, 0)));

        var now = new DateTimeOffset(2026, 7, 10, 21, 0, 0, TimeSpan.Zero);
        var answer = new LateAhelpAnswer(Staff, "Tes[t]er", "Admin", Color, true, "[b] Hello", now - TimeSpan.FromHours(3), 5);
        await Server.WaitAssertion(() => Assert.That(_bwoink.DeliverLater(absent, answer, now), Is.False));

        // Also to somebody who is staff now. The others get nothing, and it is no new message.
        foreach (var admin in new[] { false, true })
        {
            await SetAdmin(admin);
            _received.Clear();
            Events.Clear();
            await Server.WaitAssertion(() =>
            {
                Assert.That(_bwoink.DeliverLater(Player, answer, now), Is.True);
                Assert.That(_bwoink.DeliverLater(Player, answer with { FromDiscord = false, Title = null }, now), Is.True);
            });
            await RunTicksSync(10);
            Assert.That(_received.Select(m => Plain(m).Trim()), Is.EqualTo(new[]
            {
                "[Discord] [Admin] Tes[t]er (written 3 hours ago): [b] Hello",
                "Tes[t]er (written 3 hours ago): [b] Hello",
            }));
            Assert.That(Events, Is.Empty);
        }
    }

    [Test]
    [Description("What a player writes is raised once. They hear that nobody is there, unless the bot is.")]
    public async Task LinesFromTheGame()
    {
        await Listen();
        foreach (var relay in new[] { BwoinkBotRelay.Off, BwoinkBotRelay.Waiting, BwoinkBotRelay.On })
        {
            _received.Clear();
            Events.Clear();
            await Server.WaitPost(() => _bwoink.BotRelay = relay);
            await Client.WaitPost(() => _clientBwoink.Send(Player, "Help", true, false));
            await RunTicksSync(20);

            var raised = Events.Single();
            Assert.That((raised.Player, raised.FromStaff, raised.Line.FromBot, raised.ByWebhook, raised.ActiveStaff), Is.EqualTo((Player, false, false, false, 0)));
            var alone = _received.Any(m => m.TrueSender == SharedBwoinkSystem.SystemUserId);
            Assert.That(alone, Is.EqualTo(relay != BwoinkBotRelay.On), $"{relay}");
        }
    }

    private sealed class RecorderSystem : EntitySystem
    {
        public readonly List<AHelpMessageEvent> Events = [];

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<AHelpMessageEvent>(Events.Add);
        }
    }
}
