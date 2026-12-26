// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Mobs;
using Content.Shared.Radio;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The voice channels of ghosts: the channel of the dead, what an ordinary ghost hears of the living, and admin ghosts.
/// </summary>
[TestOf(typeof(VoiceGhostSystem))]
public sealed class VoiceGhostTest : VoiceGhostGameTest
{
    [SidedDependency(Side.Server)] private VoicePanelSystem _panel = default!;

    [Test]
    public async Task TheDeadTalkToEachOtherAcrossMaps()
    {
        var (speaker, body) = await AddPlayer(0f, prototype: Ghost);
        var (far, farBody) = await AddPlayer(Far, prototype: Ghost);
        var (living, livingBody) = await AddWearer(1f);
        await AssertTuning(body, VoiceChannels.Dead, false, null, "for a new ghost");

        Assert.That(await Routes(speaker, far), Is.Empty, "Without a key.");
        await AlwaysOn(speaker, VoiceChannels.Dead);
        Assert.That(await Routes(speaker, far), Is.EqualTo(ByRadio));
        Assert.That(await Routes(speaker, living), Is.Empty);
        await Server.WaitAssertion(() => Assert.That(Voice.GetLogChannel(speaker), Is.EqualTo(VoiceChannels.Dead)));

        var other = await Pair.CreateTestMap();
        await Move(farBody, 0f, map: other.MapId);
        Assert.That(await Routes(speaker, far), Is.EqualTo(ByRadio), "On another map.");

        await Server.WaitAssertion(() =>
        {
            Assert.That(Radio.TryTune(living, VoiceRadioSlot.Primary, VoiceChannels.Dead), Is.False);
            Assert.That(Radio.TryTune(living, VoiceRadioSlot.Secondary, VoiceChannels.Dead), Is.False);
            Assert.That(Radio.TrySelect(living, VoiceChannels.Dead), Is.False);
            var tuning = SEntMan.GetComponent<VoiceTuningComponent>(livingBody);
            Assert.That(tuning.Channels.Concat(tuning.Listen), Does.Not.Contain(VoiceChannels.Dead));
            Assert.That(SProtoMan.HasIndex<RadioChannelPrototype>(VoiceChannels.Dead), Is.False);

            var counts = new Dictionary<string, int>();
            _panel.CountListeners(counts);
            Assert.That(counts.Keys, Does.Not.Contain(VoiceChannels.Dead));
        });
    }

    [Test]
    public async Task ReturningToTheBodyEndsTheChannelOfTheDead()
    {
        var (speaker, _) = await AddPlayer(Far, prototype: Ghost);
        await AlwaysOn(speaker, VoiceChannels.Dead);
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        await Haunt(ServerSession!, Ghost);

        await Say();
        await Task.Delay(100);
        await RunTicksSync(5);
        Assert.That(await Frames(), Is.Not.Empty, "The ghost hears it.");

        // The mixer still has some of it to play.
        await Say();
        await Server.WaitAssertion(() => Assert.That(Players.SetAttachedEntity(ServerSession!, body, true), Is.True));
        await RunTicksSync(1);
        await ForgetFrames();
        await Client.WaitPost(() => Infos.Clear());
        await Say();
        await Task.Delay(100);
        await RunTicksSync(5);
        Assert.That(await Frames(), Is.Empty);
        await Client.WaitAssertion(() => Assert.That(Infos, Is.Empty));
        await Server.WaitAssertion(() =>
        {
            var tuning = SEntMan.GetComponent<VoiceTuningComponent>(body);
            Assert.That(tuning.Channels.Concat(tuning.Listen), Does.Not.Contain(VoiceChannels.Dead));
            Assert.That(tuning.Primary, Is.EqualTo(Channel));
        });

        async Task Say()
        {
            await Server.WaitPost(() =>
            {
                for (var i = 0; i < 6; i++)
                {
                    HandleFrame(speaker, flags: 0);
                }
            });
        }
    }

    [Test]
    public async Task TheSettingChoosesWhatGhostsHear()
    {
        var (engineer, _) = await AddWearer(0f);
        await AlwaysOn(engineer, Channel);
        var (guard, _) = await AddWearer(1f, Security);
        await AlwaysOn(guard, SecurityChannel);

        var (dead, corpse) = await AddWearer(Far);
        await Server.WaitPost(() => Mobs.ChangeMobState(corpse, MobState.Dead));
        // Whoever strips the corpse changes nothing.
        await TakeOff(corpse);
        var ghost = await Haunt(dead, Ghost);
        var (observer, _) = await AddPlayer(Far, 1f, Ghost);
        var (admin, _) = await AddPlayer(Far, 2f, AdminGhost);
        await Server.WaitPost(() => SetAdmin(admin, true));

        await Check("all", ByRadio, ByRadio, ByRadio);
        await Check("alive", ByRadio, Array.Empty<VoiceRoute>(), Array.Empty<VoiceRoute>());
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<VoiceTuningComponent>(ghost).Listen, Does.Contain(Channel).And.Not.Contain(SecurityChannel)));
        await Check("none", Array.Empty<VoiceRoute>(), Array.Empty<VoiceRoute>(), Array.Empty<VoiceRoute>());
        Assert.That(await Routes(engineer, guard), Is.EqualTo(InPerson));

        await AlwaysOn(dead, VoiceChannels.Dead);
        Assert.That(await Routes(dead, admin), Is.EqualTo(InPerson).Or.EqualTo(ByRadio));
        await Move(ghost, 1f);
        Assert.That(await Routes(engineer, dead), Is.EqualTo(InPerson), "Voices nearby are always heard.");
        Assert.That(await Routes(dead, observer), Is.EqualTo(ByRadio), "The channel of the dead always works.");

        async Task Check(string value, VoiceRoute[] own, VoiceRoute[] other, VoiceRoute[] watcher)
        {
            await OverrideCVar(Side.Server, GhostVoiceCVars.Channels, value);
            Assert.That(await Routes(engineer, dead), Is.EqualTo(own), value);
            Assert.That(await Routes(guard, dead), Is.EqualTo(other), value);
            Assert.That(await Routes(engineer, observer), Is.EqualTo(watcher), value);
            Assert.That(await Routes(guard, admin), Is.EqualTo(ByRadio), $"An admin ghost with {value}.");
        }
    }

    [Test]
    public async Task LeavingTheBodyAliveCountsToo()
    {
        await OverrideCVar(Side.Server, GhostVoiceCVars.Channels, "alive");
        var (engineer, _) = await AddWearer(0f);
        await AlwaysOn(engineer, Channel);
        var (player, body) = await AddPlayer(Far);
        await Wear(body, Headset);

        await Haunt(player, Ghost);
        await TakeOff(body);
        Assert.That(await Routes(engineer, player), Is.EqualTo(ByRadio));

        // Back in the body, there is no headset any more.
        await Attach(player, body);
        await RunRefresh();
        Assert.That(await Routes(engineer, player), Is.Empty);
        await Haunt(player, Ghost);
        Assert.That(await Routes(engineer, player), Is.Empty);
    }

    [Test]
    public async Task AnAdminGhostTalksToTheLivingOnlyOnAChannel()
    {
        var (near, nearBody) = await AddPlayer(1f);
        await Wear(nearBody, Headset, exempt: false);
        var (stranger, _) = await AddWearer(1f, Security);
        var client = ServerSession!;
        await EmbodyClient(0f);
        var body = await Haunt(client, AdminGhost);

        await Server.WaitAssertion(() =>
        {
            var tuning = SEntMan.GetComponent<VoiceTuningComponent>(body);
            Assert.That(tuning.AdminGhost, Is.True);
            Assert.That(tuning.Channels, Does.Contain(VoiceChannels.Dead).And.Contain(Channel).And.Contain(SubChannel).And.Contain("Syndicate"));
        });

        Assert.That(await Routes(client, near), Is.Empty);
        await HoldKey(false, true);
        Assert.That(await Routes(client, near), Is.Empty, "The channel of the dead.");
        await Pick(client, VoiceRadioSlot.Secondary, Channel);
        await HoldKey(true, true);
        Assert.That(await Routes(client, near), Is.EqualTo(ByRadio), "Without telecommunications.");
        Assert.That(await Routes(client, stranger), Is.Empty);
        await Server.WaitAssertion(() =>
            Assert.That(Voice.GetLogChannel(client), Is.EqualTo(VoiceChannels.Join(new[] { VoiceChannels.Dead, Channel }))));

        var other = await Pair.CreateTestMap();
        await Move(nearBody, 0f, map: other.MapId);
        Assert.That(await Routes(client, near), Is.EqualTo(ByRadio), "On another map.");

        // Without the rights nothing of it is left.
        await Server.WaitAssertion(() =>
        {
            SetAdmin(client, false);
            var tuning = SEntMan.GetComponent<VoiceTuningComponent>(body);
            Assert.Multiple(() =>
            {
                Assert.That(tuning.AdminGhost, Is.False);
                Assert.That(tuning.Channels, Is.EqualTo(new[] { VoiceChannels.Dead }));
                Assert.That(tuning.Secondary, Is.Null);
                Assert.That(Radio.TryTune(client, VoiceRadioSlot.Primary, Channel), Is.False);
                Assert.That(Voice.GetAudience(client).Select(entry => entry.Listener), Does.Not.Contain(near.UserId));
            });
        });
    }

    [Test]
    public async Task WithoutVoiceRadioThereAreNoChannels()
    {
        var (admin, body) = await AddPlayer(0f, prototype: AdminGhost);
        await ChangeAdmin(admin, true);
        await Pick(admin, VoiceRadioSlot.Secondary, Channel);

        await OverrideCVar(Side.Server, GoobCVars.VoiceChatRadioEnabled, false);
        await RunRefresh();
        await Server.WaitAssertion(() =>
        {
            var tuning = SEntMan.GetComponent<VoiceTuningComponent>(body);
            Assert.Multiple(() =>
            {
                Assert.That(tuning.Channels, Is.Empty);
                Assert.That(tuning.Listen, Is.Empty);
                Assert.That(tuning.AdminGhost, Is.False);
            });
        });

        // The choices come back with it, as for the living.
        await OverrideCVar(Side.Server, GoobCVars.VoiceChatRadioEnabled, true);
        await RunRefresh();
        await AssertTuning(body, VoiceChannels.Dead, false, Channel, "once it is on again");
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<VoiceTuningComponent>(body).AdminGhost, Is.True));
    }

    [Test]
    public async Task TheNameOfAnAdminGhost()
    {
        var listenerBody = await EmbodyClient(0f);
        await Wear(listenerBody, Headset);
        var (admin, body) = await AddPlayer(1f, prototype: AdminGhost);
        await Server.WaitAssertion(() =>
        {
            SetAdmin(admin, false);
            Assert.That(Ghosts.TrySetName(admin, VoiceGhostName.CentralCommand), Is.False, "Not an admin.");
            SetAdmin(admin, true);
            SEntMan.System<MetaDataSystem>().SetEntityName(body, "Secret Name");
            Assert.That(Ghosts.TrySetName(admin, (VoiceGhostName) 9), Is.False);
            // The client would be told the real name as an admin.
            SetAdmin(ServerSession!, false);
        });
        await AlwaysOn(admin, Channel);

        var own = await NameHeard();
        Assert.That(own.Name, Is.EqualTo("Secret Name"));
        await SetName(admin, VoiceGhostName.Account);
        var account = await NameHeard();
        Assert.That(account.Name, Is.EqualTo(admin.Name));
        await SetName(admin, VoiceGhostName.CentralCommand);
        var command = await NameHeard();
        Assert.That(command.Name, Is.EqualTo("Central Command"));
        Assert.That(new[] { own.Speaker, account.Speaker, command.Speaker }, Is.Unique);

        // It lasts over a new ghost.
        var next = await Haunt(admin, AdminGhost);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.GetComponent<VoiceTuningComponent>(next).GhostName, Is.EqualTo(VoiceGhostName.CentralCommand)));

        // A ghost beside it is told neither which ghost it is nor where.
        await Haunt(ServerSession!, Ghost);
        await AlwaysOn(admin, Channel);
        Assert.That((await NameHeard()).Name, Is.EqualTo("Central Command"));
        var frames = await Speak(admin);
        Assert.That(frames, Is.Not.Empty);
        Assert.Multiple(() =>
        {
            Assert.That(frames.Select(frame => frame.Source), Has.All.EqualTo(NetEntity.Invalid));
            Assert.That(frames.Select(frame => frame.FallbackPosition), Has.All.Null);
            Assert.That(frames.Select(frame => frame.Route), Has.All.EqualTo(VoiceRoute.Radio));
        });

        async Task<MsgVoiceSpeakerInfo> NameHeard()
        {
            // A new transmission names the speaker again.
            await Task.Delay(600);
            await Client.WaitPost(() => Infos.Clear());
            await Speak(admin);
            var infos = new List<MsgVoiceSpeakerInfo>();
            await Client.WaitPost(() => infos = Infos.Where(info => info.Name.Length > 0).ToList());
            Assert.That(infos, Has.Count.EqualTo(1));
            return infos[0];
        }
    }
}
