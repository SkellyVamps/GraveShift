// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT License,
// Copyright (c) 2017-2026 Space Wizards Federation, text in LICENSES/MIT.txt. Changed for GraveShift (16 kHz).

using System;
using System.Collections.Generic;
using Content.Goobstation.Common._GraveShift.VoiceChat;

namespace Content.Goobstation.Server._GraveShift.VoiceChat.Dsp;

/// <summary>
/// The effects behind each voice setting, species and covering. Pitch and voice size are not among them, because
/// <see cref="SpectralShifter"/> handles those.
/// </summary>
public static class VoiceColouring
{
    public static IVoiceProcessor[] ForVoice(VoiceProfile voice, int rate, int seed)
    {
        var steps = new List<IVoiceProcessor>();

        if (voice.Tremble > 0f)
        {
            // A wavering pitch, up to about half a semitone either way, and a little wavering loudness.
            steps.Add(new ModulatedDelayProcessor(rate, 1f, voice.Tremble * 2f, 5.5f, 1f));
            steps.Add(new TremoloProcessor(rate, 5.5f, voice.Tremble * 0.4f, 0.3f, seed));
        }

        if (voice.Roughness > 0f)
        {
            steps.Add(new TremoloProcessor(rate, 45f, voice.Roughness * 0.9f, 0.6f, seed + 1));
            steps.Add(new DistortionProcessor(1f + voice.Roughness * 5f, voice.Roughness * 0.6f));
        }

        if (voice.Breathiness > 0f)
            steps.Add(new BreathProcessor(rate, voice.Breathiness * 0.5f, 1800f, 6500f, seed + 2));

        if (voice.Nasality > 0f)
        {
            // The nose rings at about 1 kHz and takes away chest.
            steps.Add(new Biquad(BiquadType.Peaking, rate, 1100f, 1.4f, voice.Nasality * 9f));
            steps.Add(new Biquad(BiquadType.Peaking, rate, 550f, 1.4f, voice.Nasality * -5f));
            steps.Add(new Biquad(BiquadType.LowShelf, rate, 250f, 0.7f, voice.Nasality * -5f));
        }

        if (voice.Brightness != 0f)
        {
            steps.Add(new Biquad(BiquadType.HighShelf, rate, 2500f, 0.7f, voice.Brightness * 6f));
            steps.Add(new Biquad(BiquadType.LowShelf, rate, 300f, 0.7f, voice.Brightness * -3f));
        }

        return steps.ToArray();
    }

    /// <summary>
    /// Kept light on purpose, and without moving the pitch: that would cost far more and is up to the player.
    /// </summary>
    public static IVoiceProcessor[] ForSpecies(VoiceSpeciesColour species, int rate, int seed)
    {
        switch (species)
        {
            case VoiceSpeciesColour.Hiss:
                return
                [
                    new BreathProcessor(rate, 0.15f, 4200f, 7500f, seed),
                    new Biquad(BiquadType.HighShelf, rate, 4000f, 0.7f, 4f),
                ];
            case VoiceSpeciesColour.Flutter:
                return
                [
                    new TremoloProcessor(rate, 20f, 0.35f, 0.3f, seed),
                    new BreathProcessor(rate, 0.08f, 2500f, 7000f, seed + 1),
                ];
            case VoiceSpeciesColour.Woody:
                return
                [
                    new CombProcessor(rate, 4.5f, 0.4f, 0.6f),
                    new Biquad(BiquadType.LowShelf, rate, 300f, 0.7f, 3f),
                ];
            case VoiceSpeciesColour.Chitter:
                return
                [
                    new ChitterProcessor(rate, 14f, 3f, seed),
                    new Biquad(BiquadType.Peaking, rate, 3000f, 1.5f, 4f),
                ];
            case VoiceSpeciesColour.Buzz:
                return
                [
                    new TremoloProcessor(rate, 75f, 0.45f, 0.1f, seed),
                    new Biquad(BiquadType.Peaking, rate, 2200f, 1.2f, 3f),
                ];
            case VoiceSpeciesColour.Wobble:
                return [new ModulatedDelayProcessor(rate, 1f, 3f, 3f, 0.7f)];
            case VoiceSpeciesColour.Rasp:
                return
                [
                    new Biquad(BiquadType.LowShelf, rate, 350f, 0.7f, -5f),
                    new Biquad(BiquadType.Peaking, rate, 2400f, 1.5f, 5f),
                    new TremoloProcessor(rate, 55f, 0.25f, 0.5f, seed),
                    new DistortionProcessor(4f, 0.35f),
                ];
            case VoiceSpeciesColour.Chirp:
                return
                [
                    new Biquad(BiquadType.LowShelf, rate, 400f, 0.7f, -4f),
                    new Biquad(BiquadType.Peaking, rate, 3400f, 1.5f, 6f),
                    new ModulatedDelayProcessor(rate, 1f, 0.12f, 14f, 1f),
                ];
            case VoiceSpeciesColour.Airy:
                return
                [
                    new BreathProcessor(rate, 0.1f, 3000f, 7000f, seed),
                    new Biquad(BiquadType.HighShelf, rate, 2800f, 0.7f, 3f),
                    new ModulatedDelayProcessor(rate, 1f, 0.5f, 6f, 1f),
                ];
            case VoiceSpeciesColour.Purr:
                return
                [
                    new TremoloProcessor(rate, 26f, 0.4f, 0.15f, seed),
                    new Biquad(BiquadType.LowShelf, rate, 300f, 0.7f, 2f),
                ];
            case VoiceSpeciesColour.Growl:
                return
                [
                    new TremoloProcessor(rate, 38f, 0.3f, 0.5f, seed),
                    new DistortionProcessor(3f, 0.3f),
                    new Biquad(BiquadType.Peaking, rate, 500f, 1f, 3f),
                ];
            case VoiceSpeciesColour.Thin:
                return
                [
                    new Biquad(BiquadType.LowShelf, rate, 500f, 0.7f, -6f),
                    new Biquad(BiquadType.HighShelf, rate, 2500f, 0.7f, 3f),
                ];
            case VoiceSpeciesColour.Chest:
                return
                [
                    new Biquad(BiquadType.LowShelf, rate, 300f, 0.7f, 5f),
                    new DistortionProcessor(3f, 0.4f),
                ];
            case VoiceSpeciesColour.Shaggy:
                return
                [
                    new Biquad(BiquadType.LowShelf, rate, 350f, 0.7f, 4f),
                    new Biquad(BiquadType.HighShelf, rate, 3000f, 0.7f, -4f),
                    new TremoloProcessor(rate, 32f, 0.2f, 0.5f, seed),
                ];
            case VoiceSpeciesColour.Stout:
                return
                [
                    new Biquad(BiquadType.Peaking, rate, 280f, 0.9f, 4f),
                    new Biquad(BiquadType.HighShelf, rate, 3500f, 0.7f, -2f),
                ];
            case VoiceSpeciesColour.Wet:
                return
                [
                    new ModulatedDelayProcessor(rate, 1.5f, 1f, 1.3f, 0.4f),
                    new Biquad(BiquadType.LowShelf, rate, 350f, 0.7f, 2f),
                ];
            case VoiceSpeciesColour.Hollow:
                return
                [
                    new CombProcessor(rate, 2.2f, 0.45f, 0.6f),
                    new Biquad(BiquadType.LowShelf, rate, 250f, 0.7f, -4f),
                ];
            case VoiceSpeciesColour.Twilight:
                return
                [
                    new ModulatedDelayProcessor(rate, 14f, 3f, 0.5f, 0.25f),
                    new BreathProcessor(rate, 0.08f, 2500f, 7000f, seed),
                ];
            case VoiceSpeciesColour.Synthetic:
                return
                [
                    new RingModulatorProcessor(rate, 55f, 0.25f),
                    new CombProcessor(rate, 1.1f, 0.35f, 0.5f),
                ];
            case VoiceSpeciesColour.Trill:
                return
                [
                    new TremoloProcessor(rate, 30f, 0.25f, 0f, seed),
                    new CombProcessor(rate, 0.6f, 0.35f, 0.5f),
                    new Biquad(BiquadType.HighShelf, rate, 3500f, 0.7f, 3f),
                ];
            default:
                return [];
        }
    }

    /// <summary>
    /// The sounds between about 1 and 3 kHz that carry the words are kept or lifted in every one.
    /// </summary>
    public static IVoiceProcessor[] ForCovering(VoiceCovering covering, int rate, int seed)
    {
        switch (covering)
        {
            case VoiceCovering.Cloth:
                return
                [
                    new Biquad(BiquadType.HighShelf, rate, 2600f, 0.7f, -7f),
                    new Biquad(BiquadType.LowPass, rate, 5500f),
                ];
            case VoiceCovering.GasMask:
                return
                [
                    new Biquad(BiquadType.HighPass, rate, 220f),
                    new Biquad(BiquadType.Peaking, rate, 900f, 1.5f, 5f),
                    new Biquad(BiquadType.Peaking, rate, 2300f, 1.5f, 3f),
                    new CombProcessor(rate, 1.1f, 0.35f, 0.4f),
                    new BreathProcessor(rate, 0.08f, 1200f, 4000f, seed),
                    new Biquad(BiquadType.LowPass, rate, 3400f),
                ];
            case VoiceCovering.PlagueMask:
                return
                [
                    new Biquad(BiquadType.Peaking, rate, 650f, 2.5f, 7f),
                    new Biquad(BiquadType.Peaking, rate, 1900f, 2.5f, 5f),
                    new CombProcessor(rate, 1.75f, 0.4f, 0.5f),
                    new Biquad(BiquadType.LowPass, rate, 4200f),
                ];
            case VoiceCovering.Helmet:
                return
                [
                    new CombProcessor(rate, 3f, 0.45f, 0.5f),
                    new CombProcessor(rate, 11f, 0.25f, 0.6f),
                    new Biquad(BiquadType.LowShelf, rate, 300f, 0.7f, -3f),
                    new Biquad(BiquadType.HighShelf, rate, 3000f, 0.7f, -6f),
                ];
            default:
                return [];
        }
    }
}
