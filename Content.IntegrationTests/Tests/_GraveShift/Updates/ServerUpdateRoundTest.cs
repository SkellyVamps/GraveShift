// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.IO;
using System.Linq;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Discord.Rounds;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Discord;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// What an update has to do with real rounds: the trial of a new version, and what players hear.
/// </summary>
[TestOf(typeof(ServerUpdateSystem))]
public sealed class ServerUpdateRoundTest : UpdateSystemTest
{
    private const ulong RoundChannel = 2031;

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        Dirty = true,
        DummyTicker = false,
        InLobby = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;

    private bool HasMark(string name) => File.Exists(Host.Folder.At($"update/trial/{name}"));

    private string Where => File.ReadAllText(Host.Folder.At("update/trial/where")).Trim();

    [Test]
    [Description("A version proves itself by 10 minutes and one round of 5 minutes, also with the updates switched off.")]
    public async Task Trial([Values] bool watch)
    {
        await Set(UpdateCVars.Watch, watch);
        Host.Folder.Trial();
        Host.Folder.Write("update/trial/not-started", "");
        await Boot();
        Assert.That(HasMark("not-started"), Is.False);
        Assert.That(Where, Is.EqualTo("lobby"));
        Assert.That(Updates.GetOverview().OnTrial);

        await Wait(30);
        Assert.That(HasMark("not-proven"), "Without a round nothing is proven.");

        await Server.WaitPost(() => _ticker.StartRound());
        Assert.That(Where, Is.EqualTo("round"), "At once, or a crash at the start would be told as one in the lobby.");
        await Wait(4);
        Assert.That(HasMark("not-proven"));

        await Wait(1);
        Assert.That(HasMark("not-proven"), Is.False);
        Assert.That(Updates.GetOverview().OnTrial, Is.False);
    }

    [Test]
    [Description("What players hear, in the chat and in the thread of the round.")]
    public async Task PlayersHear()
    {
        var role = await Discord.CreateRole("New Lobby", 0, true);
        await OnServer(async () =>
        {
            await Db.SetDiscordRoleAsync(FakeClerkDiscord.Guild, ClerkRoundSystem.LobbyRole, role);
            return true;
        });
        await Set(ClerkCVars.RoundChannel, RoundChannel.ToString());
        await Settle();
        await Pass(TimeSpan.FromSeconds(5));
        await Server.WaitPost(() => _ticker.StartRound());
        await Settle();
        var thread = Discord.Threads.Single();

        // A copy of 4 minutes.
        Host.Copy = new CopySize(1_000_000, 240);
        await MakeReady(steps: 3);
        var ready = Loc.GetString("server-update-ready-long", ("minutes", "6"));
        Assert.That(Heard, Is.EqualTo(new[] { ready }));
        Assert.That(Sent(thread.Id).Select(m => m.Post.Text), Is.EqualTo(new[] { ready }));
        Assert.That(Sent(thread.Id).Select(m => m.Post.PingRole), Is.All.Null);

        Assert.That((await Cancel()).Done);
        await Settle();
        var off = Text("server-update-put-off");
        Assert.That(Heard, Is.EqualTo(new[] { ready, off }));
        Assert.That(Sent(thread.Id).Select(m => m.Post.Text), Is.EqualTo(new[] { ready, off }));

        Assert.That((await Install(Next)).Done);
        Heard.Clear();
        await Server.WaitPost(() => _ticker.EndRound());
        Assert.That(Heard, Is.EqualTo(new[] { Text("server-update-round-end") }));

        // The end screen is over: no new lobby, the server ends.
        await Server.WaitPost(() => _ticker.RestartRound());
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        Assert.That(Parts.Shutdowns, Is.EqualTo(new[] { Text("server-updates-shutdown") }));

        // The next test wants a normal server again.
        await Server.WaitPost(() =>
        {
            Parts.Restart();
            _ticker.RestartRound();
        });
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));
        await Settle();
    }
}
