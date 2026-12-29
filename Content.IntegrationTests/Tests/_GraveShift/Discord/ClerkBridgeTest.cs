// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Systems;
using Content.Server.Discord.DiscordLink;
using Content.Server.GameTicking;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Shared.Log;
using Robust.UnitTesting;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Who brings what happens in the game to Discord: the bot or the older webhooks and links.
/// </summary>
[TestOf(typeof(ClerkSystem))]
public sealed class ClerkBridgeTest : ClerkTest
{
    private const ulong AhelpChannel = 2010;
    private const ulong RoundChannel = 2011;

    [SidedDependency(Side.Server)] private readonly BwoinkSystem _bwoink = default!;
    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly DiscordChatLink _chatLink = default!;

    [Test]
    [Description("The webhooks are silent while the bot works and during a short gap. They step in when it has been away for a minute.")]
    public async Task WebhooksStepIn()
    {
        await Pass(TimeSpan.Zero);
        AssertRelay(BwoinkBotRelay.Off, "No channels are set.");

        await Set(ClerkCVars.AhelpChannel, AhelpChannel.ToString());
        await Set(ClerkCVars.RoundChannel, RoundChannel.ToString());
        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromSeconds(5));
        AssertRelay(BwoinkBotRelay.On, "The bot works.");

        await ChangeState(ClerkState.Connecting);
        AssertRelay(BwoinkBotRelay.Waiting, "A short gap.");
        await Pass(TimeSpan.FromSeconds(50));
        AssertRelay(BwoinkBotRelay.Waiting, "Still a short gap.");
        await Pass(TimeSpan.FromSeconds(20));
        AssertRelay(BwoinkBotRelay.Off, "The bot is away.");

        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromSeconds(5));
        AssertRelay(BwoinkBotRelay.On, "The bot is back.");

        Discord.Channels[AhelpChannel] = ClerkChannelCheck.Missing;
        Discord.Channels[RoundChannel] = ClerkChannelCheck.Missing;
        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromSeconds(5));
        AssertRelay(BwoinkBotRelay.Off, "The channels are gone.");
    }

    [Test]
    [Description("The bot is connected, but Discord does not say whether it may use the channels. After a minute the webhooks step in.")]
    public async Task ChecksFail()
    {
        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Error);
        await ChangeState(ClerkState.Connecting);
        Discord.Fail = method => method == nameof(IClerkDiscord.CheckChannel) ? new ClerkException(ClerkErrorKind.Unreachable, "Not now.") : null;
        await Set(ClerkCVars.AhelpChannel, AhelpChannel.ToString());
        await Set(ClerkCVars.RoundChannel, RoundChannel.ToString());
        await ChangeState(ClerkState.Ready);
        await Pass(TimeSpan.FromSeconds(50));
        AssertRelay(BwoinkBotRelay.Waiting, "A short gap.");
        await Pass(TimeSpan.FromSeconds(20));
        AssertRelay(BwoinkBotRelay.Off, "Nobody knows whether the bot can do it.");
        await Pass(TimeSpan.FromMinutes(5));
        AssertRelay(BwoinkBotRelay.Off, "Still not.");

        Discord.Fail = null;
        await Pass(TimeSpan.FromSeconds(61));
        await Pass(TimeSpan.FromSeconds(5));
        AssertRelay(BwoinkBotRelay.On, "Discord has answered.");
    }

    private void AssertRelay(BwoinkBotRelay relay, string message)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_bwoink.BotRelay, Is.EqualTo(relay), message);
            Assert.That(_ticker.RoundMessagesByBot, Is.EqualTo(relay != BwoinkBotRelay.Off), message);
        }
    }

    [Test]
    [Description("With a bot, nobody gets into admin chat without a check of who they are. A typing mistake in a number stops nothing.")]
    public async Task ChatLink()
    {
        Assert.That(_chatLink.AdminChatByBot);

        var heard = new List<(string, string, ChatChannel)>();
        void Hear(string text, string name, ChatChannel channel) => heard.Add((text, name, channel));
        await Server.WaitPost(() =>
        {
            _chatLink.OnGameMessage += Hear;
            _chatLink.SendMessage("one", "Ann", ChatChannel.OOC);
            _chatLink.SendMessage("two", "Bob", ChatChannel.AdminChat);
            _chatLink.OnGameMessage -= Hear;
        });
        Assert.That(heard, Is.EqualTo(new[] { ("one", "Ann", ChatChannel.OOC), ("two", "Bob", ChatChannel.AdminChat) }));

        await OverrideCVar(Side.Server, RTCVars.FailureLogLevel, LogLevel.Fatal);
        await Set(CCVars.OocDiscordChannelId, "general");
        await Set(CCVars.AdminChatDiscordChannelId, "general");
        await Server.WaitPost(() => _chatLink.SendMessage("three", "Ann", ChatChannel.OOC));
    }
}
