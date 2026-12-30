// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Reflection;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Connection;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Connection;
using Content.Server.Database;
using Content.Shared.CCVar;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Analyzers;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Codes for appeals on the ban screen.
/// </summary>
[TestOf(typeof(AppealCodeManager))]
public sealed class AppealCodeTest : ClerkAppealTest
{
    private const string Link = "https://example.invalid/appeals";

    [SidedDependency(Side.Server)] private readonly IConnectionManager _connections = default!;
    [SidedDependency(Side.Server)] private readonly IPlayerManager _players = default!;

    private readonly NetUserId _newcomer = new(Guid.NewGuid());

    private static BanDef Ban(int number, DateTimeOffset? end = null)
    {
        return new BanDef(number,
            BanType.Server,
            [new NetUserId(Guid.NewGuid())],
            [],
            [],
            DateTimeOffset.UtcNow,
            end,
            [],
            TimeSpan.Zero,
            "test",
            NoteSeverity.High,
            null,
            null);
    }

    /// <summary>
    /// What a refused person reads, if the text of the ban is "BANNED".
    /// </summary>
    private async Task<string> Show(NetUserId account, LoginType login, params BanDef[] bans)
    {
        var text = string.Empty;
        await Server.WaitPost(() => text = Codes.AddTo("BANNED", account, "Newcomer", login, bans));
        return text;
    }

    private async Task<AppealCode?> Find(string typed)
    {
        AppealCode? found = null;
        await Server.WaitPost(() => found = Codes.Find(typed));
        return found;
    }

    /// <summary>
    /// Somebody tries to join, with everything that the server does then.
    /// </summary>
    private async Task<NetConnectingArgs> Join(NetUserId account, LoginType login, params ImmutableArray<byte>[] computers)
    {
        var data = new NetUserData(account, "Newcomer") { HWId = [], ModernHWIds = [..computers] };
        var args = new NetConnectingArgs(data, new IPEndPoint(IPAddress.Parse("192.0.2.1"), 1000), login);
        var method = typeof(ConnectionManager).GetMethod("NetMgrOnConnecting", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(method, Is.Not.Null);
        await OnServer(async () =>
        {
            await (Task) method!.Invoke(_connections, [args])!;
            return true;
        });
        return args;
    }

    [Test]
    [Description("The code stays the same as long as it can be used, also when a second ban comes. It is found however it was copied.")]
    public async Task SameCode()
    {
        var first = await Show(_newcomer, LoginType.LoggedIn, Ban(11));
        var code = CodeIn(first);
        Assert.That(first, Does.StartWith("BANNED\n"));
        Assert.That(code, Is.Not.Null);
        Assert.That(CodeIn(await Show(_newcomer, LoginType.LoggedIn, Ban(12), Ban(11))), Is.EqualTo(code));
        Assert.That(CodeIn(await Show(new NetUserId(Guid.NewGuid()), LoginType.LoggedIn, Ban(11))), Is.Not.EqualTo(code), "Another account.");

        foreach (var typed in new[] { code!, code!.ToLowerInvariant(), code.Replace("-", ""), $" {code.Replace('-', ' ')} ", first })
        {
            var found = await Find(typed);
            Assert.That(found?.Account, Is.EqualTo(_newcomer), typed);
            Assert.That(found!.Bans, Is.EquivalentTo(new[] { 11, 12 }));
        }

        foreach (var typed in new[] { "", "ABCDE-FGHJK", code[..^1], code + "A" })
        {
            Assert.That(await Find(typed), Is.Null, typed);
        }
    }

    [Test]
    [Description("A code ends after 24 hours or with the appeal. After that there is a new one.")]
    public async Task CodeEnds()
    {
        var code = CodeIn(await Show(_newcomer, LoginType.LoggedIn, Ban(11)));
        Clock.Now += TimeSpan.FromHours(24) - TimeSpan.FromSeconds(1);
        Assert.That(await Find(code!), Is.Not.Null);
        Clock.Now += TimeSpan.FromSeconds(1);
        Assert.That(await Find(code!), Is.Null);

        var second = CodeIn(await Show(_newcomer, LoginType.LoggedIn, Ban(11)));
        Assert.That(second, Is.Not.Null.And.Not.EqualTo(code));
        var found = await Find(second!);
        await Server.WaitPost(() => Codes.UseUp(found!));
        Assert.That(await Find(second!), Is.Null);

        // Using up an old one must not take away the new one.
        var third = CodeIn(await Show(_newcomer, LoginType.LoggedIn, Ban(11)));
        await Server.WaitPost(() => Codes.UseUp(found!));
        Assert.That(await Find(third!), Is.Not.Null);
    }

    [Test]
    [Description("Guests get no code, and nobody does while the bot is away or a channel is missing.")]
    public async Task NoCode()
    {
        Assert.That(await Show(_newcomer, LoginType.Guest, Ban(11)), Is.EqualTo("BANNED"));
        Assert.That(await Show(_newcomer, LoginType.GuestAssigned, Ban(11)), Is.EqualTo("BANNED"));
        Assert.That(await Show(_newcomer, LoginType.LoggedIn), Is.EqualTo("BANNED"));

        await ChangeState(ClerkState.Refused);
        Assert.That(await Show(_newcomer, LoginType.LoggedIn, Ban(11)), Is.EqualTo("BANNED"));
        await ChangeState(ClerkState.Connecting);
        Assert.That(CodeIn(await Show(_newcomer, LoginType.LoggedIn, Ban(11))), Is.Not.Null, "A short gap.");
        await ChangeState(ClerkState.Ready);

        await Set(ClerkCVars.AppealForum, string.Empty);
        Assert.That(await Show(_newcomer, LoginType.LoggedIn, Ban(11)), Is.EqualTo("BANNED"));
    }

    [Test]
    [Description("The real way in, for somebody without a player row: the address stands there once, for a ban with and without an end.")]
    public async Task AtTheDoor([Values] bool ends)
    {
        await Set(CCVars.InfoLinksAppeal, Link);
        var ban = await PutBan([_newcomer], ends ? DateTimeOffset.UtcNow.AddDays(3) : null);
        var text = (await Join(_newcomer, LoginType.LoggedIn, [1, 2, 3])).DenyReason;
        Assert.That(text, Does.Contain(BanReason));
        Assert.That(text!.Split(Link), Has.Length.EqualTo(2));
        Assert.That((await Find(CodeIn(text)!))?.Bans, Is.EqualTo(new[] { ban.Id!.Value }));

        var guest = (await Join(_newcomer, LoginType.GuestAssigned, [1, 2, 3])).DenyReason;
        Assert.That(guest, Does.Contain(BanReason));
        Assert.That(CodeIn(guest!), Is.Null);
    }

    [Test]
    [Description("A new account on a banned computer gets a code of its own, which knows the ban.")]
    public async Task MatchedAtTheDoor()
    {
        ImmutableArray<byte> computer = [7, 7, 7, 7];
        var ban = await PutBan([Player], computers: [new ImmutableTypedHwid(computer, HwidType.Modern)]);
        var text = (await Join(_newcomer, LoginType.LoggedIn, computer)).DenyReason;
        var code = await Find(CodeIn(text!)!);
        Assert.That(code?.Account, Is.EqualTo(_newcomer));
        Assert.That(code!.Bans, Is.EqualTo(new[] { ban.Id!.Value }));
    }

    [Test]
    [Description("If the code goes wrong, the banned person reads the usual text and stays outside.")]
    public async Task FaultStillRefuses()
    {
        await PutBan([_newcomer]);
        var field = typeof(AppealCodeManager).GetField("_now", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        var clock = field!.GetValue(Codes);
        var errors = 0;
        bool Expected(string sawmill, Serilog.Events.LogEvent log)
        {
            if (!log.RenderMessage().StartsWith("A banned player got no code for an appeal:"))
                return false;

            errors++;
            return true;
        }

        Pair.ServerLogHandler.JudgeLog += Expected;
        await Server.WaitPost(() => field.SetValue(Codes, new Func<DateTimeOffset>(() => throw new InvalidOperationException("test"))));
        try
        {
            var refused = await Join(_newcomer, LoginType.LoggedIn, [1, 2, 3]);
            Assert.That(refused.IsDenied);
            Assert.That(refused.DenyReason, Does.Contain(BanReason));
            Assert.That(CodeIn(refused.DenyReason!), Is.Null);
            Assert.That(errors, Is.EqualTo(1));
        }
        finally
        {
            Pair.ServerLogHandler.JudgeLog -= Expected;
            await Server.WaitPost(() => field.SetValue(Codes, clock));
        }
    }

    [Test]
    [Description("Somebody who is banned while they play hears how to get a code. The code itself is not there, because the engine logs what they read.")]
    public async Task KickedWithHint()
    {
        // The account of the test player is not confirmed by the account service, so a made-up one plays for a moment.
        var kicked = new List<string>();
        var channel = DispatchProxy.Create<INetChannel, FakeProxy>();
        ((FakeProxy) (object) channel).Handler = (method, args) =>
        {
            switch (method.Name)
            {
                case "get_UserId":
                    return _newcomer;
                case "get_UserName":
                    return "Newcomer";
                case "get_AuthType":
                    return LoginType.LoggedIn;
                case "get_RemoteEndPoint":
                    return new IPEndPoint(IPAddress.Parse("192.0.2.1"), 1000);
                case "get_UserData":
                    return new NetUserData(_newcomer, "Newcomer") { HWId = [], ModernHWIds = [] };
                case "get_Ping":
                    return (short) 0;
                case "get_IsConnected":
                    return true;
                case "SendMessage":
                    return null;
                case "Disconnect":
                    kicked.Add((string) args![0]!);
                    return null;
                default:
                    throw new NotSupportedException(method.Name);
            }
        };

        await Server.WaitPost(() => _players.CreateAndAddSession(channel));
        try
        {
            var info = new CreateServerBanInfo("kicked");
            info.AddUser(_newcomer, "Newcomer");
            await OnServer(() => Bans.CreateServerBanAsync(info));
        }
        finally
        {
            await Server.WaitPost(() => _players.RemoveSession(_newcomer, true));
        }

        Assert.That(kicked, Has.Count.EqualTo(1));
        Assert.That(kicked[0], Does.Contain("join the game once more"));
        Assert.That(CodeIn(kicked[0]), Is.Null);

        var text = (await Join(_newcomer, LoginType.LoggedIn, [1, 2, 3])).DenyReason;
        Assert.That(await Find(CodeIn(text!)!), Is.Not.Null);
    }

    /// <summary>
    /// Stands in the place of an interface of the engine. It has to be public and open.
    /// </summary>
    [Virtual]
    public class FakeProxy : DispatchProxy
    {
        public Func<MethodInfo, object?[]?, object?> Handler { get; set; } = (_, _) => null;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);
    }
}
