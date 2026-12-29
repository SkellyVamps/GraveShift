// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Net;
using Content.Client.UserInterface.Systems.Chat;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Rounds;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Robust.Client.UserInterface;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Utility;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Out-of-character chat between the lobby and the thread of the round.
/// </summary>
[TestOf(typeof(ClerkOocSystem))]
public sealed class ClerkOocTest : ClerkTest
{
    private const ulong Channel = 2021;

    public override PoolSettings PoolSettings => new()
    {
        InLobby = true,
        Dirty = true,
    };

    [SidedDependency(Side.Server)] private readonly AdminSystem _admin = default!;
    [SidedDependency(Side.Server)] private readonly ClerkRoundSystem _rounds = default!;
    [SidedDependency(Side.Server)] private readonly IChatManager _chat = default!;
    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;

    private string Name => ServerSession!.Name;
    private string Start => $"**[Game] {ClerkText.ToDiscord(Name)}:** ";

    #region Helpers

    /// <summary>
    /// Waits until the round has an open thread, and returns its number.
    /// </summary>
    private async Task<ulong> OpenThread()
    {
        await Set(ClerkCVars.RoundChannel, Channel.ToString());
        for (var i = 0; i < 20 && _rounds.OpenThread == null; i++)
        {
            await Pass(TimeSpan.FromSeconds(5));
        }

        Assert.That(_rounds.OpenThread, Is.Not.Null, "The round has no open thread.");
        await Client.WaitPost(() => Client.ResolveDependency<IUserInterfaceManager>().GetUIController<ChatUIController>().History.Clear());
        return _rounds.OpenThread!.Value;
    }

    private async Task WriteInGame(params string[] lines)
    {
        await PostInGame(lines);
        await Settle();
    }

    private Task PostInGame(params string[] lines)
    {
        return Server.WaitPost(() =>
        {
            foreach (var line in lines)
            {
                _chat.TrySendOOCMessage(ServerSession!, line, OOCChatType.OOC);
            }
        });
    }

    /// <summary>
    /// The messages in the thread that carry chat of the game.
    /// </summary>
    private List<string> FromGame(ulong thread) => Texts(thread, "**[Game] ");

    /// <summary>
    /// The messages in the thread that tell somebody why their line was not passed on.
    /// </summary>
    private List<string> Hints(ulong thread) => Texts(thread, "<@");

    private List<string> Texts(ulong thread, string start)
    {
        return Sent(thread).Select(m => m.Post.Text).Where(t => t.StartsWith(start)).ToList();
    }

    /// <summary>
    /// The out-of-character chat that the player has read in the game, as it is shown.
    /// </summary>
    private async Task<List<string>> Read()
    {
        await RunTicksSync(5);
        List<string> lines = [];
        await Client.WaitPost(() => lines = Client.ResolveDependency<IUserInterfaceManager>()
            .GetUIController<ChatUIController>().History
            .Where(h => h.Msg.Channel == ChatChannel.OOC)
            .Select(h => FormattedMessage.RemoveMarkupOrThrow(h.Msg.WrappedMessage))
            .ToList());
        return lines;
    }

    private Task Do(Func<Task> work)
    {
        return OnServer(async () =>
        {
            await work();
            return true;
        });
    }

    #endregion

    [Test]
    [Description("Both ways in the lobby, with the name in the game and a flag. Text stays text, and nothing comes back as an echo.")]
    public async Task BothWays()
    {
        var thread = await OpenThread();
        await LinkPlayer();

        await WriteInGame("@everyone **look**");
        Assert.That(FromGame(thread), Is.EqualTo(new[] { Start + ClerkText.ToDiscord("@everyone **look**") }));

        await Say(PlayerDiscord, thread, "[color=red]one\\\ntwo");
        Assert.That((await Read()).Last(), Is.EqualTo($"OOC: [Discord] {Name}: [color=red]one\\ two"));
        Assert.That(FromGame(thread), Has.Count.EqualTo(1), "The line stands on Discord already.");

        await Say(PlayerDiscord, Channel, "not in the thread");
        Assert.That(await Read(), Has.Count.EqualTo(2));
        Assert.That(Hints(thread), Is.Empty);
    }

    [Test]
    [Description("While the round is running nothing goes either way, not even from staff, who can write in the game then. Afterwards it goes on.")]
    public async Task NothingDuringTheRound()
    {
        var thread = await OpenThread();
        await LinkPlayer();
        await Server.WaitPost(() => _ticker.StartRound());
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        await Pass(TimeSpan.FromSeconds(5));

        await WriteInGame("the captain is a traitor");
        Assert.That((await Read()).Last(), Does.EndWith("the captain is a traitor"), "Staff can write, or this proves nothing.");
        await Say(PlayerDiscord, thread, "is he");
        await Say(Stranger, thread, "really");
        Assert.That(await Read(), Has.None.Contains("[Discord]"));
        Assert.That(FromGame(thread), Is.Empty);
        Assert.That(Hints(thread), Is.Empty, "The bot says nothing in the thread.");

        await Server.WaitPost(() => _ticker.EndRound());
        thread = await OpenThread();
        await WriteInGame("good round");
        await Say(PlayerDiscord, thread, "it was");
        Assert.That(FromGame(thread), Is.EqualTo(new[] { Start + "good round" }));
        Assert.That((await Read()).Last(), Is.EqualTo($"OOC: [Discord] {Name}: it was"));
    }

    [Test]
    [Description("What is said while a message is under way goes together into the next. What still waits when the round starts is dropped.")]
    public async Task JoinedLines()
    {
        var thread = await OpenThread();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Discord.Wait = method => method == nameof(IClerkDiscord.Send) ? gate.Task : Task.CompletedTask;
        await PostInGame("one");
        await Server.WaitRunTicks(5);
        await PostInGame("two", "three");
        await Server.WaitRunTicks(5);
        gate.SetResult();
        await Settle();
        Assert.That(FromGame(thread), Is.EqualTo(new[] { Start + "one", $"{Start}two\n{Start}three" }));

        gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await PostInGame("four");
        await Server.WaitRunTicks(5);
        await PostInGame("five");
        await Server.WaitRunTicks(5);
        await Server.WaitPost(() => _ticker.StartRound());
        gate.SetResult();
        await Settle();
        Assert.That(FromGame(thread), Has.None.Contains("five"));
    }

    [Test]
    [Description("A line that Discord did not take in the lobby is not tried again during the round.")]
    public async Task NotLater()
    {
        var thread = await OpenThread();
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error);
        var tries = 0;
        Discord.Fail = method =>
        {
            if (method != nameof(IClerkDiscord.Send))
                return null;

            tries++;
            return new ClerkException(ClerkErrorKind.Unreachable, "Not now.");
        };

        // The bot does not come to rest here, it waits for the next try.
        await PostInGame("one");
        for (var i = 0; i < 100 && tries == 0; i++)
        {
            await Server.WaitRunTicks(1);
            await Task.Delay(1);
        }

        Assert.That(tries, Is.EqualTo(1));
        await Server.WaitPost(() => _ticker.StartRound());
        Discord.Fail = null;
        await Settle();
        await Pass(TimeSpan.FromMinutes(1));
        Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(FromGame(thread), Is.Empty);
        Assert.That(tries, Is.EqualTo(1));
        Assert.That(Discord.Threads.Single(t => t.Id == thread).Locked);
    }

    [Test]
    [Description("People without a link can only read. They hear it once in ten minutes.")]
    public async Task NeedsLink()
    {
        var thread = await OpenThread();
        await Say(Stranger, thread, "one");
        await Say(Stranger, thread, "two");
        Assert.That(Hints(thread).Single(), Does.StartWith("<@1002> I can't pass that on, because I don't know who you are"));

        await Pass(TimeSpan.FromMinutes(11));
        await Say(Stranger, thread, "three");
        Assert.That(Hints(thread), Has.Count.EqualTo(2));
        Assert.That(await Read(), Is.Empty);
    }

    [Test]
    [Description("A server ban on a former account counts too, a ban that is over does not. The answer does not speak of a ban, since everybody reads it.")]
    public async Task BannedOnFormerLink()
    {
        var thread = await OpenThread();
        await LinkPlayer();
        var other = new NetUserId(Guid.NewGuid());
        MadeAccounts.Add(other);
        await Do(() => Db.UpdatePlayerRecordAsync(other, "Other", IPAddress.Loopback, null));
        await Do(() => Db.AddDiscordLinkAsync(PlayerDiscord, other, Player, "test", Clock.Now));
        await Do(() => Db.RemoveDiscordLinkAsync(other, Player, "test", Clock.Now));

        await Ban(other, DateTimeOffset.UtcNow - TimeSpan.FromDays(1));
        await Say(PlayerDiscord, thread, "one");
        Assert.That(await Read(), Has.Count.EqualTo(1));

        await Ban(other);
        await Say(PlayerDiscord, thread, "two");
        Assert.That(await Read(), Has.Count.EqualTo(1));
        Assert.That(Hints(thread).Single(), Is.EqualTo("<@1001> That line stays here. I did not pass it on."));
    }

    [Test]
    [Description("When staff switch OOC off, lines from Discord stay out, unless the setting of the game says otherwise.")]
    public async Task Closed()
    {
        var thread = await OpenThread();
        await LinkPlayer();
        await Set(CCVars.OocEnabled, false);
        await Say(PlayerDiscord, thread, "one");
        await Say(PlayerDiscord, thread, "two");
        Assert.That(await Read(), Is.Empty);
        Assert.That(Hints(thread).Single(), Does.Contain("Staff closed OOC."));

        await Set(CCVars.DisablingOOCDisablesRelay, false);
        await Say(PlayerDiscord, thread, "three");
        Assert.That(await Read(), Has.Count.EqualTo(1));
    }

    [Test]
    [Description("The limits of the game's chat count for lines from Discord.")]
    public async Task Limits()
    {
        var thread = await OpenThread();
        await LinkPlayer();
        await Say(PlayerDiscord, thread, new string('a', 1500));
        Assert.That((await Read()).Single(), Does.EndWith($": {new string('a', 1000)}"));
        Assert.That(Hints(thread).Single(), Does.Contain("That is more than the game lets me carry."));

        await Pass(TimeSpan.FromMinutes(1));
        var limit = Server.CfgMan.GetCVar(CCVars.ChatRateLimitCount);
        for (var i = 0; i < limit + 3; i++)
        {
            await Say(PlayerDiscord, thread, $"line {i}");
        }

        Assert.That(await Read(), Has.Count.EqualTo(1 + limit));
        Assert.That(Hints(thread).Skip(1).Single(), Does.Contain("You write faster than I can carry."));
    }

    [Test]
    [Description("When staff erase somebody, their lines go in the game and on Discord, and those of others stay.")]
    public async Task Erased()
    {
        var thread = await OpenThread();
        await LinkPlayer();

        var other = (await Server.AddDummySessions(1)).Single();
        await RunTicksSync(5);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Discord.Wait = method => method == nameof(IClerkDiscord.Send) ? gate.Task : Task.CompletedTask;
        await PostInGame("alone");
        await Server.WaitRunTicks(5);
        await PostInGame("together");
        await Server.WaitPost(() => _chat.TrySendOOCMessage(other, "innocent", OOCChatType.OOC));
        await Server.WaitRunTicks(5);
        gate.SetResult();
        await Settle();
        await Say(PlayerDiscord, thread, "from Discord");
        Assert.That(FromGame(thread), Has.Count.EqualTo(2));
        Assert.That(await Read(), Has.Count.EqualTo(4));

        await Server.WaitPost(() => _admin.Erase(Player));
        await Settle();
        Assert.That(FromGame(thread), Is.EqualTo(new[] { $"**[Game] {ClerkText.ToDiscord(other.Name)}:** innocent" }));
        Assert.That((await Read()).Single(), Does.EndWith("innocent"));
    }

    [Test]
    [Description("Somebody is erased while their line is on its way to Discord.")]
    public async Task ErasedUnderWay()
    {
        var thread = await OpenThread();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Discord.Wait = method => method == nameof(IClerkDiscord.Send) ? gate.Task : Task.CompletedTask;
        await PostInGame("one");
        await Server.WaitRunTicks(5);
        await PostInGame("two");
        await Server.WaitRunTicks(5);
        await Server.WaitPost(() => _admin.Erase(Player));
        gate.SetResult();
        await Settle();
        Assert.That(FromGame(thread), Is.Empty);
    }

    [Test]
    [Description("What is said while the bot is away is not sent later.")]
    public async Task Away()
    {
        var thread = await OpenThread();
        await ChangeState(ClerkState.Connecting);
        await WriteInGame("one");
        await ChangeState(ClerkState.Ready);
        await OpenThread();
        await WriteInGame("two");
        Assert.That(FromGame(thread), Is.EqualTo(new[] { Start + "two" }));
    }
}
