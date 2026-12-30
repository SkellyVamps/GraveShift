
// TRAVELERS BEWARE:
// They are lying.
// They are lying.
// They are lying.
// They are lying.
// They are lying.
// They are lying.
// They are lying.
// They are lying.
// too much of this is goob. who knows how much???

using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

// Shitmed Change
using Content.Goobstation.Common.Body;
using Content.Shared.Inventory;

namespace Content.Shared.Body.Systems;

public abstract partial class SharedBodySystem : EntitySystem
{
    /*
     * See the body partial for how this works.
     */

    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] protected readonly IPrototypeManager Prototypes = default!;
    [Dependency] protected readonly DamageableSystem Damageable = default!;
    [Dependency] protected readonly MovementSpeedModifierSystem Movement = default!;
    [Dependency] protected readonly SharedContainerSystem Containers = default!;
    [Dependency] protected readonly SharedTransformSystem SharedTransform = default!;
    [Dependency] protected readonly StandingStateSystem Standing = default!;
    // <Shitmed>
    [Dependency] private readonly CommonInsideBodyPartSystem _insideBodyPart = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    // </Shitmed>

    public override void Initialize()
    {
        base.Initialize();

        InitializeStorage(); // GraveShift
        InitializeBody();
        InitializeParts();
        InitializeOrgans();
        // Shitmed Change Start
        InitializePartAppearances();
        InitializeRelay();
        // Shitmed Change End
    }
}
