// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration.Managers;
using Content.Server.Power.EntitySystems;
using Content.Server.Telephone;
using Content.Shared.Telephone;
using Robust.Shared.GameObjects;
using ServerVoiceSystem = Content.Goobstation.Server.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// What listeners receive from someone who is disguised: the shown name and the changed voice, and nothing that links them
/// to the person.
/// </summary>
[TestOf(typeof(ServerVoiceSystem))]
public sealed class VoiceDisguiseVoiceTest : VoiceDisguiseGameTest
{
    [SidedDependency(Side.Server)] private IAdminManager _admins = default!;
    [SidedDependency(Side.Server)] private PowerReceiverSystem _power = default!;
    [SidedDependency(Side.Server)] private TelephoneSystem _telephones = default!;

    private readonly List<MsgVoiceSpeakerReal> _real = new();

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await Client.WaitPost(() => ClientVoice.SpeakerRealReceived += OnReal);
    }

    [TearDown]
    public async Task ForgetSpeakers()
    {
        await Client.WaitPost(() =>
        {
            ClientVoice.SpeakerRealReceived -= OnReal;
            ClientVoice.SetMutedSpeakers([]);
        });
        await RunTicksSync(5);
    }

    private void OnReal(MsgVoiceSpeakerReal message)
    {
        _real.Add(message);
    }

    [Test]
    public async Task TheShownPersonHasAnIdOfTheirOwn()
    {
        await EmbodyClient(2f);
        var (session, _) = await AddDisguiser(0f);

        var (before, name) = await SpeakOnce(session);
        Assert.That(name, Is.EqualTo(RealName));

        await SwitchOn(session);
        var (shown, shownName) = await SpeakOnce(session);
        Assert.That(shownName, Is.EqualTo(FakeName));
        Assert.That(shown.Speaker, Is.Not.EqualTo(before.Speaker));

        // Listeners know the real person again, and later the shown one.
        await SwitchOff(session);
        Assert.That((await SpeakOnce(session)).Frame.Speaker, Is.EqualTo(before.Speaker));
        await Change(() => Disguise.TrySwitch(session, true));
        Assert.That((await SpeakOnce(session)).Frame.Speaker, Is.EqualTo(shown.Speaker));

        // Another name is another person.
        await Change(() => Disguise.TrySetName(session, "Third Person"));
        var (third, thirdName) = await SpeakOnce(session);
        Assert.That(thirdName, Is.EqualTo("Third Person"));
        Assert.That(third.Speaker, Is.Not.EqualTo(before.Speaker).And.Not.EqualTo(shown.Speaker));
    }

    [Test]
    public async Task AMaskInBetweenDoesNotChangeTheShownPerson()
    {
        await EmbodyClient(2f);
        var (session, body) = await AddDisguiser(0f);
        await Server.WaitAssertion(() =>
        {
            var mask = SEntMan.SpawnAtPosition(Mask, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(Inventory.TryEquip(body, mask, "mask", silent: true, force: true), Is.True);
        });

        await SwitchOn(session);
        var (shown, name) = await SpeakOnce(session);
        Assert.That(name, Is.EqualTo(FakeName));

        await SwitchOff(session);
        var (masked, maskName) = await SpeakOnce(session);
        Assert.That(maskName, Is.Not.EqualTo(FakeName).And.Not.EqualTo(RealName));
        Assert.That(masked.Speaker, Is.Not.EqualTo(shown.Speaker));

        await Change(() => Disguise.TrySwitch(session, true));
        Assert.That((await SpeakOnce(session)).Frame.Speaker, Is.EqualTo(shown.Speaker));
    }

    /// <summary>
    /// A name that changes for the same id tells that both names are one player.
    /// </summary>
    [Test]
    public async Task AnotherBodyHasAnotherId()
    {
        await EmbodyClient(2f);
        var (session, body) = await AddDisguiser(0f);
        var (first, _) = await SpeakOnce(session);

        var second = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            second = SpawnBody(Human, 1f);
            Metadata.SetEntityName(second, "Second Person");
        });
        await Enter(second);
        var (other, name) = await SpeakOnce(session);
        Assert.That(name, Is.EqualTo("Second Person"));
        Assert.That(other.Speaker, Is.Not.EqualTo(first.Speaker));

        // Whoever muted the first person still has.
        await Enter(body);
        Assert.That((await SpeakOnce(session)).Frame.Speaker, Is.EqualTo(first.Speaker));
        await Client.WaitAssertion(() =>
            Assert.That(Infos.Where(info => info.Speaker == first.Speaker).Select(info => info.Name).Distinct(), Is.EqualTo(new[] { RealName })));

        async Task Enter(EntityUid uid)
        {
            await Server.WaitAssertion(() => Assert.That(Players.SetAttachedEntity(session, uid, true), Is.True));
            // Routes are worked out again a few times a second.
            await RunTicksSync(60);
        }
    }

    [Test]
    public async Task TheLobbyDoesNotGiveTheCharacterAway()
    {
        var session = await Server.AddDummySession();
        await Server.WaitAssertion(() =>
        {
            Players.JoinGame(session);
            Players.SetAttachedEntity(ServerSession!, null, true);
        });
        await RunTicksSync(5);
        var (lobby, account) = await SpeakOnce(session);
        Assert.That(lobby.Route, Is.EqualTo(VoiceRoute.Lobby));
        Assert.That(account, Is.EqualTo(session.Name));

        await EmbodyClient(2f);
        await Server.WaitPost(() =>
        {
            var body = SpawnBody(Human, 0f);
            Metadata.SetEntityName(body, RealName);
            Players.SetAttachedEntity(session, body, true);
        });
        await RunTicksSync(60);
        var (frame, name) = await SpeakOnce(session);
        Assert.That(name, Is.EqualTo(RealName));
        Assert.That(frame.Speaker, Is.Not.EqualTo(lobby.Speaker));
    }

    [Test]
    public async Task ASwitchLooksLikeANewTransmission()
    {
        await EmbodyClient(2f);
        var (session, _) = await AddDisguiser(0f);

        var real = await SpeakOn(session);
        Assert.That(real.Flags, Is.EqualTo(VoiceCodec.FlagTransmissionStart), "The first frame of all.");
        var next = await SpeakOn(session);
        Assert.That(next.Flags, Is.Zero);
        Assert.That(next.Sequence, Is.EqualTo(unchecked((ushort) (real.Sequence + 1))));

        await SwitchOn(session);
        var shown = await SpeakOn(session);
        Assert.That(shown.Flags, Is.EqualTo(VoiceCodec.FlagTransmissionStart));
        Assert.That((await SpeakOn(session)).Flags, Is.Zero);

        await SwitchOff(session);
        var again = await SpeakOn(session);
        Assert.That(again.Flags, Is.EqualTo(VoiceCodec.FlagTransmissionStart));
        Assert.That(again.Sequence, Is.EqualTo(unchecked((ushort) (real.Sequence + 4))), "The real person's own numbers go on.");

        async Task<MsgVoiceFrame> SpeakOn(Robust.Shared.Player.ICommonSession speaker)
        {
            var frames = await Speak(speaker, flags: 0);
            Assert.That(frames, Has.Count.EqualTo(1));
            return frames[0];
        }
    }

    [Test]
    public async Task AVoiceFromBeforeTheSwitchIsNotSent()
    {
        await EmbodyClient(2f);
        var (session, _) = await AddDisguiser(0f);
        var plain = default(VoiceEffectSettings);
        var deep = new VoiceEffectSettings(VoiceEffect.Deep, VoiceMuffle.None);
        Assert.That(await Speak(session, plain), Has.Count.EqualTo(1));

        await SwitchOn(session);
        Assert.That(await Speak(session, plain), Is.Empty, "The real voice went out under the shown name.");
        Assert.That(await Speak(session, new VoiceEffectSettings(VoiceEffect.Robot, VoiceMuffle.None)), Is.Empty);
        Assert.That(await Speak(session, deep, payload: new byte[3]), Is.Empty, "A broken frame went out.");
        Assert.That(await Speak(session, deep), Has.Count.EqualTo(1));

        await SwitchOff(session);
        Assert.That(await Speak(session, deep), Is.Empty, "The changed voice went out under the real name.");
        Assert.That(await Speak(session, plain), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task AMuteGoesWithThePersonOneKnows()
    {
        await EmbodyClient(2f);
        var (session, _) = await AddDisguiser(0f);
        var real = (await SpeakOnce(session)).Frame.Speaker;

        await SetMuted(real);
        Assert.That(await Speak(session), Is.Empty);
        await SwitchOn(session);
        var shown = (await SpeakOnce(session)).Frame.Speaker;

        await SetMuted(shown);
        Assert.That(await Speak(session), Is.Empty);
        await SwitchOff(session);
        Assert.That((await SpeakOnce(session)).Frame.Speaker, Is.EqualTo(real));

        async Task SetMuted(ushort speaker)
        {
            await Client.WaitPost(() => ClientVoice.SetMutedSpeakers([speaker]));
            await RunTicksSync(10);
        }
    }

    [Test]
    public async Task RadioListenersAreToldTheShownName()
    {
        var body = await EmbodyClient(Far);
        await Wear(body, Syndicate);
        var (session, _) = await AddDisguiser(0f);
        await AlwaysOn(session, "Syndicate");
        await SwitchOn(session);

        Assert.That(await Routes(session, ServerSession!), Is.EqualTo(new[] { VoiceRoute.Radio }));
        await Speak(session);
        await Client.WaitAssertion(() => Assert.That(Infos.Select(info => info.Name).ToList(), Does.Contain(FakeName).And.Not.Contain(RealName)));
    }

    [Test]
    public async Task AHolopadPassesOnTheShownPerson()
    {
        await EmbodyClient(Far);
        var (session, body) = await AddDisguiser(0f);
        var near = EntityUid.Invalid;
        var far = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            near = SpawnPad(1f);
            far = SpawnPad(Far + 1f);
        });
        await RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            _telephones.CallTelephone(
                (near, SEntMan.GetComponent<TelephoneComponent>(near)),
                (far, SEntMan.GetComponent<TelephoneComponent>(far)),
                body,
                new TelephoneCallOptions { IgnoreRange = true, ForceConnect = true });
            Assert.That(SEntMan.GetComponent<TelephoneComponent>(far).CurrentState, Is.EqualTo(TelephoneState.InCall));
        });
        await RunTicksSync(10);
        await SwitchOn(session);

        var (frame, name) = await SpeakOnce(session);
        Assert.That(frame.Route, Is.EqualTo(VoiceRoute.Holopad));
        Assert.That(name, Is.EqualTo(FakeName));

        EntityUid SpawnPad(float x)
        {
            var pad = SEntMan.Spawn("Holopad", new Robust.Shared.Map.MapCoordinates(x, 0f, Map));
            _power.SetNeedsPower(pad, false);
            return pad;
        }
    }

    [Test]
    public async Task OnlyThePlayerHearsTheirTest()
    {
        var body = await EmbodyClient(0f);
        await Wear(body, Syndicate);
        var (other, _) = await AddDisguiser(2f);

        // Someone else's test is silent for everybody around them.
        Assert.That(await Speak(other), Has.Count.EqualTo(1));
        await Change(() => Disguise.TryTest(other, true));
        Assert.That(await Speak(other), Is.Empty);
        await Change(() => Disguise.TryTest(other, false));
        Assert.That(await Speak(other), Has.Count.EqualTo(1));

        // One's own comes back, with the voice of the disguise though it is switched off.
        Assert.That(await Speak(ServerSession!), Is.Empty);
        await Change(() => Disguise.TryTest(ServerSession!, true));
        await Server.WaitAssertion(() => Assert.That(Voice.GetEffect(ServerSession!.UserId).Effect, Is.EqualTo(VoiceEffect.Deep)));
        var frames = await Speak(ServerSession!);
        Assert.That(frames, Has.Count.EqualTo(1));
        Assert.That(frames[0].Global, Is.True);

        await TakeOff(body);
        await Server.WaitAssertion(() => Assert.That(Disguise.IsTesting(body), Is.False, "The test went on without a disguiser."));
        Assert.That(await Speak(ServerSession!), Is.Empty);

        await Wear(body, Syndicate);
        await Change(() => Disguise.TryTest(ServerSession!, true));
        await RunSeconds(28);
        await Server.WaitAssertion(() => Assert.That(Disguise.IsTesting(body), Is.True));
        await RunSeconds(3);
        await Server.WaitAssertion(() => Assert.That(Disguise.IsTesting(body), Is.False, "The test did not end by itself."));
    }

    [Test]
    public async Task OnlyActiveAdminsAreToldTheRealName()
    {
        await EmbodyClient(2f);
        var (session, _) = await AddDisguiser(0f);
        await SwitchOn(session);

        // The test client plays on the same machine as the server, which makes it a host.
        await Server.WaitAssertion(() => Assert.That(_admins.IsAdmin(ServerSession!), Is.True));
        try
        {
            var shown = (await SpeakOnce(session)).Frame.Speaker;
            Assert.That(await TakeReal(), Is.EqualTo(new[] { (shown, RealName) }));

            await Server.WaitPost(() => _admins.DeAdmin(ServerSession!));
            await RunTicksSync(5);
            Assert.That(await TakeReal(), Is.EqualTo(new[] { (MsgVoiceSpeakerReal.Everyone, string.Empty) }));

            // A new name has to be introduced, and a player is told only that name.
            await Change(() => Disguise.TrySetName(session, "Third Person"));
            var (third, name) = await SpeakOnce(session);
            Assert.That(name, Is.EqualTo("Third Person"));
            Assert.That(await TakeReal(), Is.Empty);

            await Server.WaitPost(() => _admins.ReAdmin(ServerSession!));
            await RunTicksSync(5);
            // The server also remembers disguised people from earlier tests, whom this client has heard.
            var told = await TakeReal();
            Assert.That(told, Does.Contain((third.Speaker, RealName)));
            Assert.That(told.Select(message => message.Item1), Does.Not.Contain(shown), "That name is no longer in use.");
        }
        finally
        {
            // Other tests use the same client.
            await Server.WaitPost(() =>
            {
                if (!_admins.IsAdmin(ServerSession!))
                    _admins.ReAdmin(ServerSession!);
            });
        }

        async Task<List<(ushort, string)>> TakeReal()
        {
            var messages = new List<(ushort, string)>();
            await Client.WaitPost(() =>
            {
                messages = _real.Select(message => (message.Speaker, message.Name)).ToList();
                _real.Clear();
            });
            return messages;
        }
    }
}
