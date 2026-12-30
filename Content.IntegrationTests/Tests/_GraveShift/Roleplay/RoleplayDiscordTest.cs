// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.Roleplay;
using Content.Goobstation.Server._GraveShift.Roleplay;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Discord;
using Content.Server.GameTicking;
using Robust.Shared.ContentPack;

namespace Content.IntegrationTests.Tests._GraveShift.Roleplay;

/// <summary>
/// What Discord is told when the roleplay level of new rounds changes. Nothing is really sent.
/// </summary>
[TestOf(typeof(RoleplayLevelSystem))]
public sealed class RoleplayDiscordTest : GameTest
{
    private static readonly DateTimeOffset LightTime = new(2026, 7, 10, 17, 59, 0, TimeSpan.FromHours(-4));
    private static readonly DateTimeOffset MediumTime = new(2026, 7, 10, 18, 0, 0, TimeSpan.FromHours(-4));
    private static readonly DateTimeOffset Monday = new(2026, 7, 13, 0, 0, 0, TimeSpan.FromHours(-4));

    private const string Url = "https://example.invalid/webhook";

    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        InLobby = true,
        Dirty = true,
    };

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly RoleplayLevelSystem _roleplay = default!;
    [SidedDependency(Side.Server)] private readonly IResourceManager _resources = default!;

    private readonly TestClock _clock = new();
    private readonly List<WebhookEmbed> _sent = new();
    private readonly List<string> _own = new();
    private bool _arrives = true;
    private int _tries;

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now;

        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await Server.WaitPost(() =>
        {
            _clock.Now = LightTime;
            _roleplay.Clock = _clock;
            _roleplay.SendToDiscord = (url, payload) =>
            {
                Assert.That(url, Is.EqualTo(Url));
                _tries++;
                if (_arrives)
                {
                    _sent.AddRange(payload.Embeds ?? new List<WebhookEmbed>());
                    if (payload.Content != null)
                        _own.Add(payload.Content);
                }

                return Task.FromResult(_arrives);
            };
        });
    }

    public override async Task DoTeardown()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(RoleplayLevelCVars.DiscordWebhook, string.Empty);
            Server.CfgMan.SetCVar(RoleplayLevelCVars.DiscordMediumMessage, string.Empty);
            _roleplay.Clock = TimeProvider.System;
            _resources.UserData.Delete(RoleplayLevelSystem.AnnouncedFile);
        });
        await base.DoTeardown();
    }

    private async Task CheckAt(DateTimeOffset now)
    {
        await Server.WaitPost(() =>
        {
            _clock.Now = now;
            _roleplay.CheckDiscord();
        });
    }

    private async Task UseWebhook()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(RoleplayLevelCVars.DiscordWebhook, Url));
    }

    [Test]
    [Description("Each change is announced once, and says when the current round keeps its old level.")]
    public async Task AnnouncesEachChangeOnce()
    {
        await CheckAt(LightTime);
        await CheckAt(MediumTime);
        Assert.That(_tries, Is.Zero, "No webhook is set.");

        await UseWebhook();
        await Server.WaitPost(() =>
        {
            _clock.Now = LightTime;
            _ticker.RestartRound();
            _ticker.StartRound();
        });
        await CheckAt(LightTime);
        Assert.That(_tries, Is.Zero, "The first start with a webhook is no change.");

        await CheckAt(MediumTime);
        await CheckAt(MediumTime);
        Assert.That(_sent, Has.Count.EqualTo(1));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_sent[0].Title, Is.EqualTo("New rounds are now medium roleplay"));
            Assert.That(_sent[0].Description, Does.Contain("The current round stays light roleplay until it is over."));
            Assert.That(_sent[0].Description, Does.Contain("The server is medium from Friday 6:00 PM to Monday 12:00 AM (US Eastern time), and light the rest of the week."));
            Assert.That(_sent[0].Description, Does.Contain($"Next change: <t:{Monday.ToUnixTimeSeconds()}:F>"));
        }

        await Server.WaitPost(() => Assert.That(_resources.UserData.ReadAllText(RoleplayLevelSystem.AnnouncedFile),
            Is.EqualTo("Medium"),
            "A restarted server has to know what was announced."));

        // The next round is medium too, so nothing is said about it.
        await Server.WaitPost(() => _ticker.RestartRound());
        await CheckAt(MediumTime);
        Assert.That(_sent, Has.Count.EqualTo(1));

        await CheckAt(Monday);
        Assert.That(_sent, Has.Count.EqualTo(2));
        Assert.That(_sent[1].Title, Is.EqualTo("New rounds are now light roleplay"));
    }

    [Test]
    [Description("The server owner's own message replaces the built-in one, for its level only.")]
    [TestCase("\n")]
    [TestCase("\\n")]
    public async Task OwnMessage(string lineBreak)
    {
        await UseWebhook();
        await Server.WaitPost(() =>
        {
            _clock.Now = LightTime;
            Server.CfgMan.SetCVar(RoleplayLevelCVars.DiscordMediumMessage, $"Medium!{lineBreak}Until {{next}}. {{round}}");
            _ticker.RestartRound();
            _ticker.StartRound();
        });
        await CheckAt(LightTime);
        await CheckAt(MediumTime);
        Assert.That(_own, Is.EqualTo(new[]
        {
            $"Medium!\nUntil <t:{Monday.ToUnixTimeSeconds()}:F>. The current round stays light roleplay until it is over.",
        }));
        Assert.That(_sent, Is.Empty, "The built-in message must not come as well.");

        await CheckAt(Monday);
        Assert.That(_own, Has.Count.EqualTo(1));
        Assert.That(_sent.Select(e => e.Title), Is.EqualTo(new[] { "New rounds are now light roleplay" }));
    }

    [Test]
    [Description("A message that does not arrive is tried again after a while, and given up after three times.")]
    public async Task TriesAgain()
    {
        await UseWebhook();
        await CheckAt(LightTime);
        _arrives = false;

        await CheckAt(MediumTime);
        await CheckAt(MediumTime.AddMinutes(1));
        Assert.That(_tries, Is.EqualTo(1), "It must not flood Discord.");

        _arrives = true;
        await CheckAt(MediumTime.AddMinutes(6));
        await CheckAt(MediumTime.AddMinutes(12));
        Assert.That(_tries, Is.EqualTo(2));
        Assert.That(_sent.Select(e => e.Title), Is.EqualTo(new[] { "New rounds are now medium roleplay" }));
    }
}
