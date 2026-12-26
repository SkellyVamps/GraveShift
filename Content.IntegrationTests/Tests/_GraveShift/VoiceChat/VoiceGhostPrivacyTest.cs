// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Mind;
using Robust.Server.Console;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// What clients are told about ghosts on channels: who may know of the channel of the dead, how many listen, and which
/// name an admin ghost has.
/// </summary>
[TestOf(typeof(VoiceGhostSystem))]
public sealed class VoiceGhostPrivacyTest : VoiceGhostGameTest
{
    [SidedDependency(Side.Server)] private IServerConsoleHost _console = default!;
    [SidedDependency(Side.Server)] private SharedMindSystem _minds = default!;

    private readonly List<VoiceChannelCountsEvent> _counts = new();
    private readonly List<MsgVoiceSpeakerReal> _real = new();

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await Client.WaitPost(() =>
        {
            CEntMan.EntityNetManager.ReceivedSystemMessage += OnMessage;
            ClientVoice.SpeakerRealReceived += OnReal;
        });
    }

    [TearDown]
    public async Task StopReading()
    {
        await Client.WaitPost(() =>
        {
            CEntMan.EntityNetManager.ReceivedSystemMessage -= OnMessage;
            ClientVoice.SpeakerRealReceived -= OnReal;
        });
    }

    private void OnMessage(object? sender, object message)
    {
        if (message is VoiceChannelCountsEvent counts)
            _counts.Add(counts);
    }

    private void OnReal(MsgVoiceSpeakerReal message)
    {
        _real.Add(message);
    }

    [Test]
    public async Task OnlyGhostsKnowOfTheChannelOfTheDead()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        var (speaker, _) = await AddPlayer(1f, prototype: Ghost);
        await AlwaysOn(speaker, VoiceChannels.Dead);
        // An admin ghost on the client's own channel is not one of its listeners.
        var (admin, _) = await AddPlayer(2f, prototype: AdminGhost);
        await ChangeAdmin(admin, true);
        await Pick(admin, VoiceRadioSlot.Primary, Channel);

        var answer = await Ask();
        Assert.That(answer.Counts.Keys.Concat(answer.Unreachable), Does.Not.Contain(VoiceChannels.Dead));
        Assert.That(answer.Counts.GetValueOrDefault(Channel), Is.EqualTo(1));
        await Client.WaitAssertion(() =>
        {
            Infos.Clear();
            var tuning = CEntMan.GetComponent<VoiceTuningComponent>(Client.AttachedEntity!.Value);
            Assert.That(tuning.Channels.Concat(tuning.Listen).Append(tuning.Default), Does.Not.Contain(VoiceChannels.Dead));
        });

        // The radio mixer waits a moment before it sends anything.
        await Speak(speaker);
        await Task.Delay(150);
        await RunTicksSync(5);
        Assert.That(await Frames(), Is.Empty);
        await Client.WaitAssertion(() => Assert.That(Infos, Is.Empty));

        await Haunt(ServerSession!, Ghost);
        answer = await Ask();
        Assert.That(answer.Counts.GetValueOrDefault(VoiceChannels.Dead), Is.EqualTo(3), "All three ghosts.");
        Assert.That(answer.Counts.GetValueOrDefault(Channel), Is.Zero, "No one living is left on it.");
        Assert.That(answer.Unreachable, Is.Empty);
    }

    [Test]
    public async Task OnlyAdminsAreToldTheRealName()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        var client = ServerSession!;
        var (admin, ghost) = await AddPlayer(1f, prototype: AdminGhost);
        await Server.WaitPost(() => Metadata.SetEntityName(ghost, RealName));
        await ChangeAdmin(admin, true);
        await AlwaysOn(admin, Channel);
        await SetName(admin, VoiceGhostName.CentralCommand);

        await ChangeAdmin(client, false);
        await Hear();
        Assert.That(_real, Is.Empty);
        await ChangeAdmin(client, true);
        await Hear();
        Assert.That(_real.Select(message => message.Name).Distinct(), Is.EqualTo(new[] { RealName }));

        async Task Hear()
        {
            // Let the last transmission end, so that the speaker is named again.
            await Task.Delay(600);
            await Client.WaitPost(() =>
            {
                Infos.Clear();
                _real.Clear();
            });
            await Speak(admin);
            // The stream of a mixed channel has no name.
            await Client.WaitAssertion(() =>
                Assert.That(Infos.Select(info => info.Name).Where(name => name.Length > 0).Distinct(), Is.EqualTo(new[] { CentralCommand })));
        }
    }

    /// <summary>
    /// The client asks for a name as the panel does.
    /// </summary>
    [Test]
    public async Task TheNameIsForAdminGhostsOnly()
    {
        var client = ServerSession!;
        await EmbodyClient(0f);
        await Send();
        Assert.That(await Shown(), Is.Null, "In a body.");
        await Haunt(client, Ghost);
        await Send();
        Assert.That(await Shown(), Is.Null, "In an ordinary ghost.");
        await Haunt(client, AdminGhost);
        Assert.That(await Shown(), Is.Null, "What was refused before does not count later.");
        await ChangeAdmin(client, false);
        await Send();
        await ChangeAdmin(client, true);
        Assert.That(await Shown(), Is.Null, "Without rights.");

        await Send();
        Assert.That(await Shown(), Is.EqualTo(CentralCommand));
        await ChangeAdmin(client, false);
        Assert.That(await Shown(), Is.Null, "After losing the rights.");

        async Task Send()
        {
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(new VoiceGhostNameEvent(VoiceGhostName.CentralCommand)));
            await RunTicksSync(10);
        }

        async Task<string?> Shown()
        {
            string? name = null;
            await Server.WaitPost(() => name = Ghosts.GetShownName(client));
            return name;
        }
    }

    [Test]
    public async Task TheNameIsForgottenOnDisconnecting()
    {
        var (admin, _) = await AddPlayer(0f, prototype: AdminGhost);
        await ChangeAdmin(admin, true);
        await SetName(admin, VoiceGhostName.CentralCommand);

        var name = admin.Name;
        await Server.RemoveDummySession(admin);
        await RunTicksSync(5);
        admin = await Server.AddDummySession(name);
        await RunTicksSync(5);
        await Server.WaitPost(() => Players.JoinGame(admin));
        await Haunt(admin, AdminGhost);
        await ChangeAdmin(admin, true);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Ghosts.IsAdminGhost(admin), Is.True);
            Assert.That(Ghosts.GetShownName(admin), Is.Null);
        });
    }

    /// <summary>
    /// The command that admins really use, out of the body and back into it.
    /// </summary>
    [Test]
    public async Task LeavingAnAdminGhostLeavesNothingBehind()
    {
        var admin = ServerSession!;
        var body = await EmbodyClient(0f);
        await Wear(body, Headset);
        var (listener, _) = await AddWearer(Far);
        var (guard, _) = await AddWearer(Far + 1f, Security);
        await Server.WaitPost(() =>
        {
            Metadata.SetEntityName(body, RealName);
            var mind = _minds.CreateMind(admin.UserId, RealName);
            _minds.TransferTo(mind, body);
        });
        await RunTicksSync(5);

        var ghost = await RunCommand();
        Assert.That(ghost, Is.Not.EqualTo(body));
        await AssertTuning(ghost, VoiceChannels.Dead, false, null, "in the admin ghost");
        await SetName(admin, VoiceGhostName.CentralCommand);
        await AlwaysOn(admin, SecurityChannel);
        Assert.That(await Routes(admin, guard), Is.EqualTo(ByRadio));
        await Server.WaitAssertion(() => Assert.That(SEntMan.GetComponent<MetaDataComponent>(ghost).EntityName, Is.EqualTo(RealName)));

        // Back in the body.
        Assert.That(await RunCommand(), Is.EqualTo(body));
        await AssertLiving(body);
        await AssertTuning(body, Channel, false, null, "back in the body");
        Assert.That(await Routes(admin, guard), Is.Empty);
        Assert.That(await Routes(admin, listener), Is.Empty, "No key is held.");
        await HoldKey(false, true);
        Assert.That(await Routes(admin, listener), Is.EqualTo(ByRadio));
        await HoldKey(false, false);
        await Server.WaitAssertion(() => Assert.That(Ghosts.GetShownName(admin), Is.Null));

        // The next admin ghost has the name again, but starts with fresh channels.
        ghost = await RunCommand();
        await AssertTuning(ghost, VoiceChannels.Dead, false, null, "in the next admin ghost");
        await Server.WaitAssertion(() => Assert.That(Ghosts.GetShownName(admin), Is.EqualTo(CentralCommand)));
        await AlwaysOn(admin, SecurityChannel);

        // And a body that was never theirs, as for a ghost role or a respawn.
        var other = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            other = SpawnBody(Human, 0f, 1f);
            Assert.That(_minds.TryGetMind(admin, out var mind, out var comp), Is.True);
            _minds.TransferTo(mind, other, ghostCheckOverride: true, mind: comp);
            Assert.That(admin.AttachedEntity, Is.EqualTo(other));
        });
        await RunTicksSync(5);
        await AssertLiving(other);
        Assert.That(await Routes(admin, guard), Is.Empty);

        async Task<EntityUid> RunCommand()
        {
            var attached = EntityUid.Invalid;
            await Server.WaitPost(() => _console.ExecuteCommand(admin, "aghost"));
            await RunTicksSync(5);
            await Server.WaitPost(() => attached = admin.AttachedEntity!.Value);
            return attached;
        }

        async Task AssertLiving(EntityUid uid)
        {
            await Server.WaitAssertion(() =>
            {
                if (!SEntMan.TryGetComponent(uid, out VoiceTuningComponent? tuning))
                    return;

                Assert.Multiple(() =>
                {
                    Assert.That(tuning.Channels.Concat(tuning.Listen), Does.Not.Contain(VoiceChannels.Dead).And.Not.Contain(SecurityChannel));
                    Assert.That(tuning.Default, Is.Not.EqualTo(VoiceChannels.Dead));
                    Assert.That(tuning.AdminGhost, Is.False);
                });
            });
        }
    }

    private async Task<VoiceChannelCountsEvent> Ask()
    {
        // A client is answered once a second, and counts are kept as long.
        await Task.Delay(1200);
        await Client.WaitPost(() =>
        {
            _counts.Clear();
            CEntMan.EntityNetManager.SendSystemNetworkMessage(new VoiceChannelCountsRequestEvent());
        });
        await RunTicksSync(10);
        VoiceChannelCountsEvent? answer = null;
        await Client.WaitPost(() => answer = _counts.SingleOrDefault());
        Assert.That(answer, Is.Not.Null, "The server did not answer.");
        return answer!;
    }
}
