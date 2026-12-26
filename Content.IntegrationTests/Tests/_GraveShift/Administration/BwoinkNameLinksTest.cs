// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Administration.Managers;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Content.Shared.Mind;
using Robust.Client.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Log;
using Robust.Shared.Utility;
using Robust.UnitTesting;
using ClientAdminQuickInfoSystem = Content.Client.Administration.AdminQuickInfoSystem;
using ClientBwoinkSystem = Content.Client.Administration.Systems.BwoinkSystem;

namespace Content.IntegrationTests.Tests._GraveShift.Administration;

/// <summary>
/// Admins can click the names of players in admin help messages. Nobody else can, and nobody can write such a link.
/// </summary>
[TestFixture, TestOf(typeof(BwoinkSystem))]
public sealed class BwoinkNameLinksTest : GameTest
{
    private const string Word = "Quillfeather";
    private const string LinkTag = "cmdlink";

    [SidedDependency(Side.Server)] private BwoinkSystem _bwoink = default!;
    [SidedDependency(Side.Server)] private IAdminManager _admins = default!;
    [SidedDependency(Side.Server)] private SharedMindSystem _minds = default!;
    [SidedDependency(Side.Server)] private MetaDataSystem _meta = default!;
    [SidedDependency(Side.Client)] private ClientBwoinkSystem _clientBwoink = default!;
    [SidedDependency(Side.Client)] private ClientAdminQuickInfoSystem _quickInfo = default!;
    [SidedDependency(Side.Client)] private IClientAdminManager _clientAdmins = default!;
    [SidedDependency(Side.Client)] private IClientConsoleHost _console = default!;

    private readonly List<SharedBwoinkSystem.BwoinkTextMessage> _received = new();

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        Connected = true,
    };

    [Test]
    public async Task OnlyAdminsGetLinks()
    {
        var body = await SpawnNamed();
        await Listen();

        await SetAdmin(true);
        var forAdmin = await Send($"{Word} hit me");
        Assert.That(GetLinks(forAdmin), Is.EqualTo(new[] { $"{QuickInfoShared.CommandName} {body}" }));
        Assert.That(PlainText(forAdmin), Does.EndWith($": {Word}  hit me"));
        Assert.That(forAdmin.Text, Does.Contain("[color="), "The sender's name has lost its colour.");
        Assert.That(GetLinks(await Send("Ann hit me")), Is.Empty, "A word of three letters.");

        await SetAdmin(false);
        var forPlayer = await Send($"{Word} hit me");
        Assert.That(forPlayer.Text, Does.EndWith($": {Word} hit me"));
        Assert.That(Tags(forPlayer), Is.Empty);
    }

    [Test]
    [Description("A message to an admin keeps everything but its text.")]
    public async Task SoundAndKindOfMessageStay()
    {
        await SpawnNamed();
        await Listen();
        await SetAdmin(true);

        var normal = await Send(Word);
        var silent = await Send(Word, playSound: false);
        var adminOnly = await Send(Word, adminOnly: true);
        Assert.Multiple(() =>
        {
            Assert.That(normal.PlaySound, Is.True);
            Assert.That(silent.PlaySound, Is.False);
            Assert.That(adminOnly.PlaySound, Is.False);
            Assert.That(normal.AdminOnly, Is.False);
            Assert.That(adminOnly.AdminOnly, Is.True);
            foreach (var message in new[] { normal, silent, adminOnly })
            {
                Assert.That(message.UserId, Is.EqualTo(ServerSession!.UserId));
                Assert.That(message.TrueSender, Is.EqualTo(ServerSession!.UserId));
                Assert.That(GetLinks(message), Has.Length.EqualTo(1));
            }
        });
    }

    [Test]
    public async Task WrittenMarkupStaysText([Values] bool admin)
    {
        var body = await SpawnNamed();
        await Listen();
        await SetAdmin(admin);

        const string text = "[cmdlink=\"x\" command=\"quit\"/] \\[bold]" + Word + "[/bold] \\\\[color=red] [";
        var message = await Send(text);
        if (admin)
        {
            Assert.That(GetLinks(message), Is.EqualTo(new[] { $"{QuickInfoShared.CommandName} {body}" }), "Only our own link.");
            Assert.That(PlainText(message), Does.EndWith(": " + text.Replace(Word, Word + " ")));
        }
        else
        {
            Assert.That(Tags(message), Is.Empty);
            Assert.That(PlainText(message), Does.EndWith(": " + text));
        }
    }

    [Test]
    [Description("Names from the Discord relay are only text as well.")]
    public async Task MarkupInNamesFromDiscordStaysText()
    {
        const string name = "[cmdlink=\"x\" command=\"quit\"/]";
        await Listen();
        await SetAdmin(true);
        await OverrideCVar(Side.Server, CCVars.AhelpAdminPrefix, true);

        await Server.WaitPost(() => SendFromDiscord("Hello", name, name));
        var message = await WaitForMessage();
        Assert.That(GetLinks(message), Is.Empty);
        Assert.That(PlainText(message), Does.EndWith($"[{name}] {name}: Hello"));
    }

    [Test]
    [Description("The names of a long message take longer to look up, but nothing overtakes it.")]
    public async Task MessagesStayInOrder()
    {
        await SpawnNamed();
        await Listen();
        await SetAdmin(true);

        await Server.WaitPost(() =>
        {
            SendFromDiscord("first " + string.Concat(Enumerable.Repeat(Word + " x ", 300)));
            SendFromDiscord("second");
            SendFromDiscord("third");
        });
        await WaitFor(() => _received.Count == 3, "Not every message arrived.");
        Assert.That(_received.Select(m => PlainText(m).Split(": ", 2)[1].Split(' ')[0]), Is.EqualTo(new[] { "first", "second", "third" }));
    }

    [Test]
    public async Task ALinkShowsThePlayerToAdminsOnly()
    {
        var body = await SpawnNamed();
        await Listen();
        await SetAdmin(true);
        var answers = new List<QuickInfoShared.SingleEntityInfo>();
        await Client.WaitPost(() => _quickInfo.EntityResponseReceived += answers.Add);

        var command = GetLinks(await Send(Word)).Single();
        await Client.WaitPost(() => _console.ExecuteCommand(command));
        await WaitFor(() => answers.Count > 0, "The link did nothing.");
        Assert.Multiple(() =>
        {
            Assert.That(answers, Has.Count.EqualTo(1));
            Assert.That(answers[0].Entity, Is.EqualTo(body));
            Assert.That(answers[0].Exists, Is.True);
            Assert.That(answers[0].Name, Is.EqualTo($"Ann {Word}"));
        });

        // The server warns about players who ask.
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error);
        await SetAdmin(false);
        answers.Clear();
        await Client.WaitPost(() => _console.ExecuteCommand(command));
        await RunTicksSync(20);
        Assert.That(answers, Is.Empty);
    }

    private async Task<NetEntity> SpawnNamed()
    {
        var map = await Pair.CreateTestMap();
        var body = NetEntity.Invalid;
        await Server.WaitPost(() =>
        {
            var uid = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            _meta.SetEntityName(uid, $"Ann {Word}");
            _minds.TransferTo(_minds.CreateMind(null).Owner, uid);
            body = SEntMan.GetNetEntity(uid);
        });
        return body;
    }

    private async Task Listen()
    {
        _received.Clear();
        await Client.WaitPost(() => _clientBwoink.OnBwoinkTextMessageRecieved += (_, message) =>
        {
            // Not the answer that nobody is there.
            if (message.TrueSender != SharedBwoinkSystem.SystemUserId || message.Text.Contains("(DISCORD)"))
                _received.Add(message);
        });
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
        await WaitFor(() => _admins.HasAdminFlag(session, AdminFlags.Adminhelp) == admin
                            && _clientAdmins.HasFlag(AdminFlags.Adminhelp) == admin,
            "The player's rights did not change.");
    }

    /// <summary>
    /// The player writes in their own admin help and gets the message back.
    /// </summary>
    private async Task<SharedBwoinkSystem.BwoinkTextMessage> Send(string text, bool playSound = true, bool adminOnly = false)
    {
        _received.Clear();
        await Client.WaitPost(() => _clientBwoink.Send(ServerSession!.UserId, text, playSound, adminOnly));
        return await WaitForMessage();
    }

    private void SendFromDiscord(string text, string name = "Tester", string role = "")
    {
        var user = ServerSession!.UserId;
        _bwoink.OnWebhookBwoinkTextMessage(
            new SharedBwoinkSystem.BwoinkTextMessage(user, SharedBwoinkSystem.SystemUserId, text),
            new ServerApi.BwoinkActionBody
            {
                Text = text,
                Username = name,
                Guid = user.UserId,
                WebhookUpdate = false,
                RoleName = role,
                RoleColor = "#ffffff",
            });
    }

    private async Task<SharedBwoinkSystem.BwoinkTextMessage> WaitForMessage()
    {
        await WaitFor(() => _received.Count > 0, "The message did not arrive.");
        await RunTicksSync(10);
        Assert.That(_received, Has.Count.EqualTo(1), "The message arrived more than once.");
        return _received[0];
    }

    /// <summary>
    /// Names are looked up beside the game, on real time.
    /// </summary>
    private async Task WaitFor(Func<bool> condition, string message)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await RunTicksSync(1);
            await Task.Delay(10);
        }

        Assert.That(condition(), Is.True, message);
    }

    private static string PlainText(SharedBwoinkSystem.BwoinkTextMessage message)
    {
        return FormattedMessage.RemoveMarkupOrThrow(message.Text);
    }

    private static string[] Tags(SharedBwoinkSystem.BwoinkTextMessage message)
    {
        return FormattedMessage.FromMarkupOrThrow(message.Text).Nodes
            .Where(node => node.Name != null)
            .Select(node => node.Name!)
            .ToArray();
    }

    /// <summary>
    /// The commands of all links in a message.
    /// </summary>
    private static string[] GetLinks(SharedBwoinkSystem.BwoinkTextMessage message)
    {
        return FormattedMessage.FromMarkupOrThrow(message.Text).Nodes
            .Where(node => node.Name == LinkTag && !node.Closing)
            .Select(node => node.Attributes["command"].StringValue!)
            .ToArray();
    }
}
