// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._Goobstation.HeightAdjust;
using Content.Server.Humanoid;
using Content.Shared._EinsteinEngines.Flight;
using Content.Shared._EinsteinEngines.HeightAdjust;
using Content.Shared.CCVar;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;

namespace Content.Server._GraveShift.HeightAdjust;

/// <summary>
/// Gives a new body everything that depends on the size of the old one. <see cref="HeightAdjustSystem"/> can't do that: it multiplies
/// what is there, and the two bodies weren't multiplied equally often: once for the species, and once more for a character profile.
/// </summary>
public sealed class BodySizeSystem : EntitySystem
{
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly SharedContentEyeSystem _eye = default!;
    [Dependency] private readonly HumanoidAppearanceSystem _humanoids = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;

    /// <summary>
    /// Copies how the size changed the hitbox and flight and, if it depends on the size, the view distance. For two bodies of the same prototype.
    /// </summary>
    /// <remarks>
    /// Height and width themselves belong to the looks. Running speed and blood aren't copied, because no creature has the
    /// components that make them depend on the size.
    /// </remarks>
    public void CopySize(EntityUid person, EntityUid body)
    {
        if (TryComp<FixturesComponent>(body, out var fixtures))
        {
            // Not the radius itself: a hulk or somebody an admin made bigger has another one for a while.
            foreach (var (id, fixture) in fixtures.Fixtures)
            {
                var factor = _humanoids.GetHitboxFactor(person, id);
                var radius = fixture.Shape.Radius / _humanoids.GetHitboxFactor(body, id) * factor;
                _physics.SetRadius(body, id, fixture, fixture.Shape, radius, fixtures);
                _humanoids.SetHitboxFactor(body, id, factor);
            }
        }

        if (_config.GetCVar(CCVars.HeightAdjustModifiesZoom)
            && TryComp<ContentEyeComponent>(person, out var ownEye)
            && TryComp<ContentEyeComponent>(body, out var eye))
        {
            _eye.SetMaxZoom(body, ownEye.MaxZoom, eye);
        }

        if (HasComp<FlightAffectedByScaleComponent>(body)
            && TryComp<FlightComponent>(person, out var ownFlight)
            && TryComp<FlightComponent>(body, out var flight))
        {
            flight.SpeedModifier = ownFlight.SpeedModifier;
            flight.StaminaDrainMultiplier = ownFlight.StaminaDrainMultiplier;
            Dirty(body, flight);
        }
    }
}
