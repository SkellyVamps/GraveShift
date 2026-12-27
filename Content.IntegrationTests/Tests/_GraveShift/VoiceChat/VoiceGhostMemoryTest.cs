// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Body.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Ghosts that hear only the channels their radio had when they died.
/// </summary>
[TestOf(typeof(VoiceGhostSystem))]
public sealed class VoiceGhostMemoryTest : VoiceGhostGameTest
{
    [SidedDependency(Side.Server)] private ServerSurgicalBodySystem _bodies = default!;
    [SidedDependency(Side.Server)] private SharedMindSystem _minds = default!;
    [SidedDependency(Side.Server)] private WoundSystem _wounds = default!;

    private ICommonSession _engineer = default!;
    private ICommonSession _guard = default!;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await OverrideCVar(Side.Server, GhostVoiceCVars.Channels, "alive");
        (_engineer, _) = await AddWearer(0f);
        await AlwaysOn(_engineer, Channel);
        (_guard, _) = await AddWearer(1f, Security);
        await AlwaysOn(_guard, SecurityChannel);
    }

    [Test]
    public async Task ALaterDeathReplacesTheChannels()
    {
        var (player, body) = await AddWearer(Far);
        await Die(body);
        await Haunt(player, Ghost);
        await AssertHears(player, true, false, "after the first death");
        await AlwaysOn(_engineer, SubChannel);
        await AssertHears(player, true, false, "on a voice-only channel");

        var second = await Spawn(player);
        await Wear(second, Security);
        await Die(second);
        await Haunt(player, Ghost);
        await AssertHears(player, false, true, "after the second death");

        // Someone who had no radio in their last life hears none.
        var third = await Spawn(player);
        await RunRefresh();
        await Die(third);
        await Haunt(player, Ghost);
        await AssertHears(player, false, false, "after a life without a radio");
    }

    [Test]
    public async Task ListenOnlyChannelsCountToo()
    {
        var (player, _) = await AddPlayer(Far, prototype: "MobCosmicAstralProjection");
        await RunRefresh();
        var ghost = await Haunt(player, Ghost);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<VoiceTuningComponent>(ghost).Listen, Is.EqualTo(new[] { "CosmicRadio" })));
    }

    /// <summary>
    /// The channels go with the player and not with the ghost, but only for this round.
    /// </summary>
    [Test]
    public async Task ReconnectingKeepsThemAndANewRoundDoesNot()
    {
        var (player, body) = await AddWearer(Far);
        await Die(body);
        await Haunt(player, Ghost);

        var name = player.Name;
        await Server.RemoveDummySession(player);
        await RunTicksSync(5);
        player = await Server.AddDummySession(name);
        await RunTicksSync(5);
        await Server.WaitPost(() => Players.JoinGame(player));
        await Haunt(player, Ghost);
        await AssertHears(player, true, false, "after reconnecting");

        await Server.WaitPost(() => SEntMan.EventBus.RaiseEvent(EventSource.Local, new RoundRestartCleanupEvent()));
        await Haunt(player, Ghost);
        await RunRefresh();
        await AssertHears(player, false, false, "in a new round");
    }

    /// <summary>
    /// A body that is torn apart drops the headset before the player leaves it.
    /// </summary>
    /// <param name="organs">The organs come out too.</param>
    /// <param name="brain">The player goes along with the brain. In a changeling, for one, they do not.</param>
    [TestCase(false, true)]
    [TestCase(true, true)]
    [TestCase(false, false)]
    public async Task ATornApartBodyCountsAsItWas(bool organs, bool brain)
    {
        var (player, body) = await AddWearer(Far);
        await Server.WaitPost(() =>
        {
            if (brain)
            {
                var mind = _minds.CreateMind(player.UserId, "Gibbed");
                _minds.TransferTo(mind, body);
            }

            _bodies.GibBody(body, organs);
            // The look that the server takes at every radio once a second may come before the body is gone.
            if (player.AttachedEntity is { } attached)
                Ghosts.RememberChannels(player, attached);
        });
        await RunRefresh();
        await Haunt(player, Ghost);
        await AssertHears(player, true, false, "after being torn apart");
    }

    /// <summary>
    /// The headset falls off before the player goes along with the brain, and the body is not dead yet.
    /// </summary>
    [Test]
    public async Task ALostHeadCountsAsItWas()
    {
        var (player, body) = await AddWearer(Far);
        await Server.WaitAssertion(() =>
        {
            var mind = _minds.CreateMind(player.UserId, "Headless");
            _minds.TransferTo(mind, body);
            var head = _bodies.GetBodyChildrenOfType(body, BodyPartType.Head).Single().Id;
            _wounds.AmputateWoundableSafely(SEntMan.GetComponent<WoundableComponent>(head).ParentWoundable!.Value, head);
            Assert.Multiple(() =>
            {
                Assert.That(SEntMan.HasComponent<WearingHeadsetComponent>(body), Is.False);
                Assert.That(Mobs.IsDead(body), Is.False);
                Assert.That(SEntMan.HasComponent<BrainComponent>(player.AttachedEntity), Is.True);
            });
        });
        await RunRefresh();
        await Haunt(player, Ghost);
        await AssertHears(player, true, false, "after losing the head");
    }

    private async Task<EntityUid> Spawn(ICommonSession player)
    {
        var body = EntityUid.Invalid;
        await Server.WaitPost(() => body = SpawnBody(Human, Far));
        await Attach(player, body);
        return body;
    }

    private async Task AssertHears(ICommonSession ghost, bool engineer, bool guard, string when)
    {
        Assert.That(await Routes(_engineer, ghost), Is.EqualTo(engineer ? ByRadio : Nothing), $"Engineering, {when}.");
        Assert.That(await Routes(_guard, ghost), Is.EqualTo(guard ? ByRadio : Nothing), $"Security, {when}.");
    }
}
