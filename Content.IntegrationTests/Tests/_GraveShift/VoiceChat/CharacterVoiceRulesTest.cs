// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Administration;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.Console;
using Robust.Shared.GameObjects;
using ServerVoiceSystem = Content.Goobstation.Server.VoiceChat.VoiceChatSystem;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Which voice counts when a character has one of their own, and what else follows from it.
/// </summary>
[TestOf(typeof(CharacterVoiceSystem))]
public sealed class CharacterVoiceRulesTest : CharacterVoiceGameTest
{
    [SidedDependency(Side.Server)] private SharedEntityStorageSystem _storage = default!;
    [SidedDependency(Side.Server)] private IServerConsoleHost _console = default!;

    [Test]
    public async Task TheVoiceAndTheSpeciesGoTogether()
    {
        var (session, body) = await AddPlayer(0f, prototype: Lizard);
        Assert.That(await Now(session), Is.EqualTo(default(VoiceEffectSettings)));

        await Give(body, default, true);
        Assert.That(await Now(session), Is.EqualTo(Changed(default, VoiceSpeciesColour.Hiss)));
        await Give(body, Low, true);
        Assert.That(await Now(session), Is.EqualTo(Changed(Low, VoiceSpeciesColour.Hiss)));
        await Give(body, Low);
        Assert.That(await Now(session), Is.EqualTo(Changed(Low)));

        // Humans have nothing of their own to add.
        var (other, human) = await AddPlayer(1f);
        await Give(human, default, true);
        Assert.That(await Now(other), Is.EqualTo(default(VoiceEffectSettings)));
    }

    [Test]
    public async Task AMaskCountsBeforeAHelmet()
    {
        var (session, body) = await AddPlayer(0f);
        await Give(body, Low);

        await PutOn(body, "ClothingHeadHelmetEVA", "head");
        Assert.That(await Now(session), Is.EqualTo(Changed(Low, covering: VoiceCovering.Helmet)));
        await PutOn(body, "ClothingMaskGas", "mask");
        Assert.That(await Now(session), Is.EqualTo(Changed(Low, covering: VoiceCovering.GasMask)));
        await Drop(body, "mask");
        await PutOn(body, "ClothingMaskPlague", "mask");
        Assert.That(await Now(session), Is.EqualTo(Changed(Low, covering: VoiceCovering.PlagueMask)));
        await Drop(body, "mask");
        await Drop(body, "head");
        await PutOn(body, "ClothingMaskSterile", "mask");
        Assert.That(await Now(session), Is.EqualTo(Changed(Low, covering: VoiceCovering.Cloth)));

        // Also without a voice of one's own.
        await Give(body, default);
        Assert.That(await Now(session), Is.EqualTo(Changed(default, covering: VoiceCovering.Cloth)));
    }

    [Test]
    public async Task ALockerMufflesTheCharactersVoice()
    {
        var (session, body) = await AddPlayer(0f);
        await Give(body, Low);
        await Server.WaitAssertion(() =>
        {
            var locker = SEntMan.SpawnAtPosition("LockerFreezer", SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(_storage.Insert(body, locker), Is.True);
        });
        Assert.That(await Now(session), Is.EqualTo(Changed(Low) with { Muffle = VoiceMuffle.Heavy }));
    }

    [Test]
    public async Task ADisguiseReplacesTheCharactersVoice()
    {
        var (session, body) = await AddDisguiser(0f);
        await Give(body, Low, true);
        await SwitchOn(session);
        Assert.That(await Now(session), Is.EqualTo(new VoiceEffectSettings(VoiceEffect.Deep, VoiceMuffle.None)));

        // What is worn still muffles it.
        await PutOn(body, "ClothingMaskGas", "mask");
        Assert.That(await Now(session), Is.EqualTo(Changed(default, covering: VoiceCovering.GasMask) with { Effect = VoiceEffect.Deep }));

        await SwitchOff(session);
        Assert.That(await Now(session), Is.EqualTo(Changed(Low, covering: VoiceCovering.GasMask)));
    }

    [Test]
    public async Task AnOldMaskKeepsItsVoices()
    {
        var (session, body) = await AddPlayer(0f);
        await Give(body, Low);
        await PutOn(body, Mask, "mask");
        await RunVoiceRefresh();

        // A mask without a voice hides the name alone. This one leaves the mouth free.
        Assert.That(await Now(session), Is.EqualTo(Changed(Low)));

        await Change(() => Disguise.TrySetVoice(session, VoiceEffect.Robot));
        Assert.That(await Now(session), Is.EqualTo(new VoiceEffectSettings(VoiceEffect.Robot, VoiceMuffle.None)));

        // These two are laid over whatever voice there is.
        await Change(() => Disguise.TrySetVoice(session, VoiceEffect.Radio));
        Assert.That(await Now(session), Is.EqualTo(Changed(Low) with { Effect = VoiceEffect.Radio }));
        await Change(() => Disguise.TrySetVoice(session, VoiceEffect.Muffled));
        Assert.That(await Now(session), Is.EqualTo(Changed(Low) with { Effect = VoiceEffect.Muffled }));
    }

    [Test]
    public async Task AnOldMaskOverTheMouthMufflesOnlyWithoutAVoice()
    {
        var (session, body) = await AddPlayer(0f);
        await Give(body, Low);
        await PutOn(body, "ClothingMaskGasOblivionEnforcer", "mask");
        Assert.That(await Now(session), Is.EqualTo(Changed(Low, covering: VoiceCovering.GasMask)));
        await Change(() => Disguise.TrySetVoice(session, VoiceEffect.Robot));
        Assert.That(await Now(session), Is.EqualTo(new VoiceEffectSettings(VoiceEffect.Robot, VoiceMuffle.None)));
    }

    [Test]
    public async Task ABuiltInVoiceWins()
    {
        var (session, body) = await AddPlayer(0f, prototype: "MobIPC");
        var builtIn = await Now(session);
        Assert.That(builtIn.Effect, Is.Not.EqualTo(VoiceEffect.None));

        await Give(body, Low, true);
        Assert.That(await Now(session), Is.EqualTo(builtIn));
    }

    [Test]
    public async Task GhostsHaveTheirRealVoice()
    {
        var (session, body) = await AddPlayer(0f, prototype: Ghost);
        await Give(body, Low, true);
        Assert.That(await Now(session), Is.EqualTo(default(VoiceEffectSettings)));
    }

    [Test]
    public async Task TheServerHasTheLastWord()
    {
        var (session, body) = await AddPlayer(0f, prototype: Lizard);
        await Give(body, new VoiceProfile(4f, -3f), true);
        Assert.That(await Now(session), Is.EqualTo(Changed(new VoiceProfile(4f, -3f), VoiceSpeciesColour.Hiss)));

        await OverrideCVar(Side.Server, CharacterVoiceCVars.MaxPitch, 1f);
        await OverrideCVar(Side.Server, CharacterVoiceCVars.MaxFormant, 0f);
        Assert.That(await Now(session), Is.EqualTo(Changed(new VoiceProfile(1f, 0f), VoiceSpeciesColour.Hiss)));

        await OverrideCVar(Side.Server, CharacterVoiceCVars.Enabled, false);
        Assert.That(await Now(session), Is.EqualTo(default(VoiceEffectSettings)));
        await PutOn(body, "ClothingMaskGas", "mask");
        Assert.That(await Now(session), Is.EqualTo(Changed(default, covering: VoiceCovering.GasMask)));

        await OverrideCVar(Side.Server, CharacterVoiceCVars.Enabled, true);
        Assert.That(await Now(session), Is.EqualTo(Changed(new VoiceProfile(1f, 0f), VoiceSpeciesColour.Hiss, VoiceCovering.GasMask)));
    }

    [Test]
    public async Task AVoiceFromBeforeAChangeIsNotSent()
    {
        await EmbodyClient(2f);
        var (session, body) = await AddPlayer(0f, prototype: Lizard);
        var real = default(VoiceEffectSettings);
        Assert.That(await Speak(session, real), Has.Count.EqualTo(1));

        await Give(body, Low);
        Assert.That(await Speak(session, real), Is.Empty, "The real voice went out.");
        Assert.That(await Speak(session, Changed(High)), Is.Empty);
        Assert.That(await Speak(session, Changed(Low)), Has.Count.EqualTo(1));

        await Give(body, Low, true);
        Assert.That(await Speak(session, Changed(Low)), Is.Empty, "The species was missing.");
        Assert.That(await Speak(session, Changed(Low, VoiceSpeciesColour.Hiss)), Has.Count.EqualTo(1));

        // What is worn hides nobody, so nothing gets lost for it.
        await PutOn(body, "ClothingMaskGas", "mask");
        await RunVoiceRefresh();
        Assert.That(await Speak(session, Changed(Low, VoiceSpeciesColour.Hiss)), Has.Count.EqualTo(1));

        // Another body.
        await Server.WaitAssertion(() => Assert.That(Players.SetAttachedEntity(session, SpawnBody(Human, 1f), true), Is.True));
        await RunVoiceRefresh();
        Assert.That(await Speak(session, Changed(Low, VoiceSpeciesColour.Hiss)), Is.Empty, "The voice of the old body went out.");
        Assert.That(await Speak(session, real), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task TheLobbyHearsNoVoiceFromTheRound()
    {
        var (session, body) = await AddPlayer(0f);
        await Give(body, Low);
        await Server.WaitPost(() =>
        {
            Players.SetAttachedEntity(session, null, true);
            Players.SetAttachedEntity(ServerSession!, null, true);
        });
        await RunVoiceRefresh();

        Assert.That(await Speak(session, Changed(Low)), Is.Empty);
        Assert.That((await Speak(session, default(VoiceEffectSettings))).Select(frame => frame.Route), Is.EqualTo(new[] { VoiceRoute.Lobby }));
    }

    /// <summary>
    /// Listeners know a person by the id, so it must neither change with the voice nor tell anything about it.
    /// </summary>
    [Test]
    public async Task TheVoiceIsNoOtherPerson()
    {
        await EmbodyClient(2f);
        var (session, body) = await AddPlayer(0f);
        var (before, name) = await SpeakOnce(session);

        await Give(body, Low);
        var (after, sameName) = await SpeakOnce(session);
        Assert.That((after.Speaker, sameName), Is.EqualTo((before.Speaker, name)));

        await Client.WaitPost(() => ClientVoice.SetMutedSpeakers([before.Speaker]));
        await RunTicksSync(10);
        Assert.That(await Speak(session), Is.Empty);
        await Client.WaitPost(() => ClientVoice.SetMutedSpeakers([]));
        await RunTicksSync(10);
        Assert.That(await Speak(session), Has.Count.EqualTo(1));

        await Server.WaitPost(() => Voice.ToggleAdminMute(session.UserId));
        Assert.That(await Speak(session), Is.Empty);
        await Server.WaitPost(() => Voice.ToggleAdminMute(session.UserId));
        Assert.That(await Speak(session), Has.Count.EqualTo(1));
    }

    [Test]
    public async Task OtherProgramsNeverGetTheNumbers()
    {
        var body = await EmbodyClient(0f);
        await Give(body, Low, true);

        var state = false;
        await Server.WaitPost(() =>
            state = SEntMan.ComponentFactory.GetRegistration<VoiceCharacterComponent>().NetID != null);
        Assert.That(state, Is.False);
        await Client.WaitAssertion(() =>
        {
            var own = CEntMan.GetEntity(SEntMan.GetNetEntity(body));
            Assert.That(CEntMan.EntityExists(own), Is.True);
            Assert.That(CEntMan.HasComponent<VoiceCharacterComponent>(own), Is.False);
        });
    }

    [Test]
    public async Task AnAdminCanTakeTheVoiceAway()
    {
        var (session, body) = await AddPlayer(0f, prototype: Lizard);
        await Give(body, Low, true);

        await Run();
        Assert.That(await Now(session), Is.EqualTo(default(VoiceEffectSettings)));
        await Run();
        Assert.That(await Now(session), Is.EqualTo(Changed(Low, VoiceSpeciesColour.Hiss)));

        async Task Run()
        {
            await Server.WaitPost(() => _console.ExecuteCommand($"charactervoicereset \"{session.Name}\""));
        }
    }

    /// <summary>
    /// A changeling, or someone after a mind swap, talks with a voice that another player chose.
    /// </summary>
    [Test]
    public async Task AnAdminCanTakeACopiedVoiceAway()
    {
        var (owner, original) = await AddPlayer(0f);
        var (copier, copy) = await AddPlayer(1f);
        await Server.WaitPost(() =>
        {
            Bodies.Set(original, Low, false, owner.UserId);
            Bodies.Copy(original, copy);
        });
        Assert.That(await Now(copier), Is.EqualTo(Changed(Low)));

        // The one who talks, without a loss for the one who chose the voice.
        await Server.WaitPost(() => Characters.ToggleReset(copier.UserId));
        Assert.That(await Now(copier), Is.EqualTo(default(VoiceEffectSettings)));
        Assert.That(await Now(owner), Is.EqualTo(Changed(Low)));
        await Server.WaitPost(() => Characters.ToggleReset(copier.UserId));
        Assert.That(await Now(copier), Is.EqualTo(Changed(Low)));

        // The one who chose it, wherever it is.
        await Server.WaitPost(() => Characters.ToggleReset(owner.UserId));
        Assert.That(await Now(copier), Is.EqualTo(default(VoiceEffectSettings)));
        Assert.That(await Now(owner), Is.EqualTo(default(VoiceEffectSettings)));
        await Server.WaitPost(() => Characters.ToggleReset(owner.UserId));
        Assert.That(await Now(copier), Is.EqualTo(Changed(Low)));
    }
}
