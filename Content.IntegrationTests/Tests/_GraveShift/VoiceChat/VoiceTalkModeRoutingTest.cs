// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.Loudspeaker.Components;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Shared.Administration;
using Content.Shared.Bed.Sleep;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using ServerVoiceSystem = Content.Goobstation.Server.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Who hears whom in each talking mode.
/// </summary>
[TestOf(typeof(ServerVoiceSystem))]
public sealed class VoiceTalkModeRoutingTest : VoiceGameTest
{
    private const string Ghost = "MobObserver";
    private const string Headset = "ClothingHeadsetEngineering";
    private const string Channel = "Engineering";

    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private SleepingSystem _sleeping = default!;
    [SidedDependency(Side.Server)] private Content.Shared.StatusEffectNew.StatusEffectsSystem _effects = default!;
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = default!;
    [SidedDependency(Side.Server)] private IAdminManager _admins = default!;

    [Test]
    public async Task EachModeCarriesItsOwnDistance()
    {
        Assert.Multiple(() =>
        {
            Assert.That(Server.CfgMan.GetCVar(GoobCVars.VoiceChatWhisperRange), Is.EqualTo(3f));
            Assert.That(Server.CfgMan.GetCVar(GoobCVars.VoiceChatRange), Is.EqualTo(10f));
            Assert.That(Server.CfgMan.GetCVar(GoobCVars.VoiceChatShoutRange), Is.EqualTo(16f));
            Assert.That(Server.CfgMan.GetCVar(GoobCVars.VoiceChatDynamicRange), Is.False);
        });

        var (speaker, _) = await AddPlayer(0f);
        var (listener, listenerBody) = await AddPlayer(9f);

        // Talk is the default, so the first two cases set nothing.
        await Check(9f, true, 10f);
        await Check(11f, false, 10f);

        await SetMode(speaker, VoiceTalkMode.Whisper);
        await Check(2f, true, 3f);
        await Check(4f, false, 3f);

        await SetMode(speaker, VoiceTalkMode.Shout);
        await Check(15f, true, 16f);
        await Check(17f, false, 16f);

        // Nothing carries to another map.
        var other = MapId.Nullspace;
        await Server.WaitPost(() => _maps.CreateMap(out other));
        await Move(listenerBody, 1f, map: other);
        foreach (var mode in Enum.GetValues<VoiceTalkMode>())
        {
            await SetMode(speaker, mode);
            Assert.That(await Audience(speaker, listener), Is.Empty, $"{mode} reached another map.");
        }

        return;

        async Task Check(float distance, bool hears, float range)
        {
            await Move(listenerBody, distance);
            var entries = await Audience(speaker, listener);

            if (!hears)
            {
                Assert.That(entries, Is.Empty, $"Range {range}, listener at {distance}.");
                return;
            }

            Assert.That(entries, Has.Count.EqualTo(1), $"Range {range}, listener at {distance}.");
            Assert.That(entries[0].Route, Is.EqualTo(VoiceRoute.Direct));
            Assert.That(entries[0].Range, Is.EqualTo(range));
        }
    }

    [Test]
    public async Task AnActiveMegaphoneShoutsThroughAWhisper()
    {
        var (speaker, body) = await AddPlayer(0f);
        var (listener, _) = await AddPlayer(15f);
        await SetMode(speaker, VoiceTalkMode.Whisper);
        Assert.That(await Audience(speaker, listener), Is.Empty);

        await Server.WaitAssertion(() =>
        {
            var megaphone = SpawnBody("Megaphone", 0f);
            Assert.That(_hands.TryPickupAnyHand(body, megaphone, checkActionBlocker: false), Is.True);
            Assert.That(SEntMan.GetComponent<LoudspeakerHolderComponent>(body).Loudspeakers, Does.Contain(megaphone));
        });
        await RunTicksSync(5);

        var entries = await Audience(speaker, listener);
        Assert.That(entries, Has.Count.EqualTo(1));
        Assert.That(entries[0].Range, Is.EqualTo(16f));

        // The choice is kept for when the megaphone is put down.
        await Server.WaitAssertion(() => Assert.That(Voice.GetTalkMode(speaker.UserId), Is.EqualTo(VoiceTalkMode.Whisper)));
    }

    [Test]
    public async Task GhostsUseTheModesAmongThemselvesOnly()
    {
        var (ghost, _) = await AddPlayer(0f, prototype: Ghost);
        var (living, _) = await AddPlayer(12f);
        var (otherGhost, _) = await AddPlayer(12f, 1f, Ghost);

        Assert.That(await Audience(ghost, otherGhost), Is.Empty, "Talking carried 12 tiles.");

        await SetMode(ghost, VoiceTalkMode.Shout);
        Assert.That(await Audience(ghost, living), Is.Empty, "The living heard a ghost.");
        Assert.That(await Audience(ghost, otherGhost), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TheClientReceivesWhatTheRoutingSays()
    {
        var listener = await EmbodyClient(9f);
        var (speaker, _) = await AddPlayer(0f);

        var frames = await Speak(speaker);
        Assert.That(frames, Has.Count.EqualTo(1));
        Assert.That(frames[0].Route, Is.EqualTo(VoiceRoute.Direct));
        Assert.That(frames[0].Range, Is.EqualTo(10f));
        // The client knows a source this close by itself.
        Assert.That(frames[0].FallbackPosition, Is.Null);

        await Move(listener, 11f);
        Assert.That(await Speak(speaker), Is.Empty);
    }

    [Test]
    public async Task ShoutingDoesNotGetPastWhatStopsSpeech()
    {
        await EmbodyClient(1f);

        // A fresh speaker for each case, at the same spot. Each is heard first, so that silence means something.
        await Silenced("critical", (_, body) =>
        {
            _mobState.ChangeMobState(body, MobState.Critical);
            Assert.That(_mobState.IsCritical(body), Is.True);
        });
        await Silenced("muted", (_, body) =>
            Assert.That(_effects.TrySetStatusEffectDuration(body, "StatusEffectMuted"), Is.True));
        await Silenced("asleep", (_, body) =>
        {
            _sleeping.TrySleeping(body);
            Assert.That(SEntMan.HasComponent<SleepingComponent>(body), Is.True);
        });
        await Silenced("muted by an admin", (session, _) => Voice.ToggleAdminMute(session.UserId));

        return;

        async Task Silenced(string what, Action<ICommonSession, EntityUid> silence)
        {
            foreach (var mode in new[] { VoiceTalkMode.Whisper, VoiceTalkMode.Shout })
            {
                var (speaker, body) = await AddPlayer(0f);
                await SetMode(speaker, mode);
                Assert.That(await Speak(speaker), Has.Count.EqualTo(1), $"Not heard before being {what} ({mode}).");

                await Server.WaitAssertion(() => silence(speaker, body));
                // Longer than the pause after which the server checks again whether a player can speak.
                await Task.Delay(600);
                await RunTicksSync(5);
                Assert.That(await Speak(speaker), Is.Empty, $"Heard while {what} ({mode}).");

                await Move(body, 100f);
            }
        }
    }

    [Test]
    public async Task VoiceOfGodIgnoresTheMode()
    {
        await EmbodyClient(40f);
        var (god, _) = await AddPlayer(0f);
        await SetMode(god, VoiceTalkMode.Whisper);
        Assert.That(await Speak(god), Is.Empty);

        await Server.WaitPost(() => _admins.PromoteHost(god));
        await RunTicksSync(10);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_admins.HasAdminFlag(god, AdminFlags.Admin), Is.True);
            Voice.StartGodVoice(god, Voice.GodTargetPlayer(ServerSession!));
        });

        var frames = await Speak(god);
        await Server.WaitPost(() => Voice.StopGodVoice(god));

        Assert.That(frames, Is.Not.Empty);
        Assert.That(frames, Has.All.Matches<MsgVoiceFrame>(frame => frame.FallbackPosition == null));
        Assert.That(frames[0].Route, Is.EqualTo(VoiceRoute.God));
    }

    [Test]
    public async Task ChannelMembersHearEveryModeOnce()
    {
        await StartVoiceRadio();

        var (speaker, speakerBody) = await AddPlayer(0f);
        var (member, memberBody) = await AddPlayer(2f);
        var (stranger, strangerBody) = await AddPlayer(14f, 2f);
        await WearHeadsets(speakerBody, memberBody);
        await Tune(speakerBody);

        foreach (var mode in Enum.GetValues<VoiceTalkMode>())
        {
            await SetMode(speaker, mode);
            var near = mode == VoiceTalkMode.Whisper ? 3f : 10f;

            foreach (var distance in new[] { 2f, 6f, 14f, 40f })
            {
                await Move(memberBody, distance);
                var entries = await Audience(speaker, member);
                Assert.That(entries, Has.Count.EqualTo(1), $"{mode} at {distance}: a member gets one copy.");
                Assert.That(entries[0].Route,
                    Is.EqualTo(distance <= near ? VoiceRoute.Direct : VoiceRoute.Radio),
                    $"{mode} at {distance}.");
            }
        }

        // Someone who is not on the channel still gets the far part of a shout.
        await SetMode(speaker, VoiceTalkMode.Shout);
        var heard = await Audience(speaker, stranger);
        Assert.That(heard, Has.Count.EqualTo(1));
        Assert.That(heard[0].Route, Is.EqualTo(VoiceRoute.Direct));
        await SetMode(speaker, VoiceTalkMode.Talk);
        Assert.That(await Audience(speaker, stranger), Is.Empty);
        await Move(strangerBody, 2f, 2f);
        Assert.That((await Audience(speaker, stranger))[0].Route, Is.EqualTo(VoiceRoute.Direct));
    }

    [Test]
    public async Task AWhisperReachesAFurtherMemberByRadioAlone()
    {
        await StartVoiceRadio();

        var member = await EmbodyClient(6f);
        var (speaker, speakerBody) = await AddPlayer(0f);
        await WearHeadsets(speakerBody, member);
        await Tune(speakerBody);
        await SetMode(speaker, VoiceTalkMode.Whisper);

        await ForgetFrames();
        // The radio mixer waits for a second frame and a short real delay before it sends.
        await Server.WaitPost(() =>
        {
            for (var i = 0; i < 4; i++)
                HandleFrame(speaker);
        });

        var frames = new List<MsgVoiceFrame>();
        for (var i = 0; i < 100 && frames.Count == 0; i++)
        {
            await Task.Delay(20);
            await RunTicksSync(2);
            frames = await Frames();
        }

        Assert.That(frames, Is.Not.Empty, "Nothing came over the radio.");
        Assert.That(frames, Has.All.Matches<MsgVoiceFrame>(frame => frame.Route == VoiceRoute.Radio));
    }

    private async Task StartVoiceRadio()
    {
        // Any free port: other test servers may be running beside this one.
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatWebSocketBind, "127.0.0.1:0");
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatEnabled, true);
    }

    private async Task WearHeadsets(EntityUid speaker, EntityUid listener)
    {
        await Server.WaitAssertion(() =>
        {
            foreach (var body in new[] { speaker, listener })
            {
                var headset = SpawnBody(Headset, 0f);
                // The map has no telecommunications server.
                SEntMan.EnsureComponent<TelecomExemptComponent>(headset);
                Assert.That(_inventory.TryEquip(body, headset, "ears", silent: true, force: true), Is.True);
            }
        });
    }

    /// <summary>
    /// Selects the headset channel once the server has noticed the headset, which it does once a second.
    /// </summary>
    private async Task Tune(EntityUid speaker)
    {
        await RunTicksSync(90);
        await Server.WaitAssertion(() =>
        {
            var radio = SEntMan.GetComponent<VoiceRadioComponent>(speaker);
            Assert.That(radio.Channels, Does.Contain((ProtoId<RadioChannelPrototype>) Channel));
            radio.Active = Channel;
        });
        await RunTicksSync(5);
    }
}
