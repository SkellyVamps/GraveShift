// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Server._GraveShift.VoiceChat;
using Content.Goobstation.Server.VoiceChat;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Clothing.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// People whose characters have a voice of their own.
/// </summary>
public abstract class CharacterVoiceGameTest : VoiceDisguiseGameTest
{
    protected const string Lizard = "MobReptilian";

    protected static readonly VoiceProfile Low = new(-3f, -2f);
    protected static readonly VoiceProfile High = new(2.5f, 1f, breathiness: 0.2f);

    [SidedDependency(Side.Server)] protected CharacterVoiceSystem Characters = default!;
    [SidedDependency(Side.Server)] protected VoiceCharacterBodySystem Bodies = default!;

    protected async Task Give(EntityUid body, VoiceProfile voice, bool speciesEffect = false)
    {
        await Server.WaitPost(() => Bodies.Set(body, voice, speciesEffect));
        await RunVoiceRefresh();
    }

    /// <summary>
    /// The server looks at everybody's voice twice in a second of real time.
    /// </summary>
    protected async Task RunVoiceRefresh()
    {
        await Task.Delay(600);
        await RunTicksSync(5);
    }

    /// <summary>
    /// What this player's voice is changed with, leaving out who they are.
    /// </summary>
    protected async Task<VoiceEffectSettings> Now(ICommonSession session)
    {
        await RunVoiceRefresh();
        var settings = default(VoiceEffectSettings);
        await Server.WaitPost(() => settings = Voice.GetEffect(session.UserId) with { Body = default });
        return settings;
    }

    protected async Task<EntityUid> PutOn(EntityUid body, string prototype, string slot)
    {
        var item = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            item = SEntMan.SpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(Inventory.TryEquip(body, item, slot, silent: true, force: true), Is.True, prototype);
        });
        return item;
    }

    protected async Task Drop(EntityUid body, string slot)
    {
        await Server.WaitAssertion(() => Assert.That(Inventory.TryUnequip(body, slot, silent: true, force: true), Is.True, slot));
    }

    protected static VoiceEffectSettings Changed(
        VoiceProfile voice,
        VoiceSpeciesColour species = VoiceSpeciesColour.None,
        VoiceCovering covering = VoiceCovering.None)
    {
        return new VoiceEffectSettings(default, VoiceMuffle.None, Character: new CharacterVoiceSettings(voice, species, covering));
    }
}
