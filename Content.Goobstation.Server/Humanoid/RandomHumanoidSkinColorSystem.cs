using Content.Shared.Body; // GraveShift
using Content.Shared.Decals;
using Content.Shared.Humanoid;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Goobstation.Server.Humanoid;

public sealed partial class RandomHumanoidSkinColorSystem : EntitySystem
{
    [Dependency] private SharedHumanoidAppearanceSystem _appearance = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RandomHumanoidSkinColorComponent, MapInitEvent>(OnMapInit, after: [typeof(SharedVisualBodySystem)]); // GraveShift - after the first looks
    }

    private void OnMapInit(Entity<RandomHumanoidSkinColorComponent> ent, ref MapInitEvent args)
    {
        _appearance.SetSkinColor(ent, _random.Pick(_prototype.Index<ColorPalettePrototype>(ent.Comp.Palette).Colors.Values));
    }
}
