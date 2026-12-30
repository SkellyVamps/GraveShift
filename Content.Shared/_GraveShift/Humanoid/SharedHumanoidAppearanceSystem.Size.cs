// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.Humanoid;

// How much height and width changed the hitbox, so that a new body of the same person can get the same one.
public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>
    ///     How much a part of the hitbox was multiplied for height and width so far. 1 if it never was. Only the server knows it.
    /// </summary>
    public float GetHitboxFactor(EntityUid uid, string fixture)
    {
        return TryComp<HumanoidAppearanceComponent>(uid, out var humanoid) ? humanoid.HitboxFactors.GetValueOrDefault(fixture, 1f) : 1f;
    }

    /// <summary>
    ///     Remembers the factor for <see cref="GetHitboxFactor"/>. Doesn't change the hitbox. Does nothing if this isn't a humanoid.
    /// </summary>
    public void SetHitboxFactor(EntityUid uid, string fixture, float factor)
    {
        if (TryComp<HumanoidAppearanceComponent>(uid, out var humanoid))
            humanoid.HitboxFactors[fixture] = factor;
    }
}
