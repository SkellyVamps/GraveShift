// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Prototypes;

namespace Content.Goobstation.Common._GraveShift.StatusEffects;

/// <summary>
/// The timed effects that code applies, removes or checks by name.
/// </summary>
public static class TimedStatusEffects
{
    public static readonly EntProtoId Jitter = "GraveShiftStatusEffectJitter";
    public static readonly EntProtoId Stasis = "GraveShiftStatusEffectStasis";
    public static readonly EntProtoId BlurryVision = "GraveShiftStatusEffectBlurryVision";
    public static readonly EntProtoId MansusGraspAffected = "GraveShiftStatusEffectMansusGraspAffected";
    public static readonly EntProtoId Realignment = "GraveShiftStatusEffectRealignment";
    public static readonly EntProtoId BlockProtectiveBladeShoot = "GraveShiftStatusEffectBlockProtectiveBladeShoot";
    public static readonly EntProtoId DragonPower = "GraveShiftStatusEffectDragonPower";
    public static readonly EntProtoId LossOfSurprise = "GraveShiftStatusEffectLossOfSurprise";
    public static readonly EntProtoId PressureImmunity = "GraveShiftStatusEffectPressureImmunity";
    public static readonly EntProtoId EntropicDegen = "GraveShiftStatusEffectEntropicDegen";
    public static readonly EntProtoId EntropicDegenNonCultist = "GraveShiftStatusEffectEntropicDegenNonCultist";
    public static readonly EntProtoId Electrocution = "GraveShiftStatusEffectElectrocution";
    public static readonly EntProtoId Corporeal = "GraveShiftStatusEffectCorporeal";
    public static readonly EntProtoId Pacified = "GraveShiftStatusEffectPacified";

    // No entity can get these two, see inert_effects.yml.
    public static readonly EntProtoId Stun = "GraveShiftStatusEffectStun";
    public static readonly EntProtoId KnockedDown = "GraveShiftStatusEffectKnockedDown";
}
