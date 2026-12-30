using Content.Shared.Clothing;
using Content.Shared.Humanoid;
using Content.Shared.Toggleable;

namespace Content.Goobstation.Shared.Light
{
    public sealed partial class WearerLightColorSystem : EntitySystem
    {
        [Dependency] private SharedAppearanceSystem _appearance = default!;
        [Dependency] private SharedPointLightSystem _lights = default!;
        [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!; // GraveShift

        public override void Initialize()
        {
            base.Initialize();

            SubscribeLocalEvent<WearerLightColorComponent, MapInitEvent>(OnMapInit);
            SubscribeLocalEvent<WearerLightColorComponent, ClothingGotEquippedEvent>(OnEquipped);
            SubscribeLocalEvent<WearerLightColorComponent, ClothingGotUnequippedEvent>(OnUnequipped);
            SubscribeLocalEvent<WearerLightColorComponent, AttemptPointLightToggleEvent>(OnLightAttempt);
        }

        private void OnMapInit(Entity<WearerLightColorComponent> ent, ref MapInitEvent args)
        {
            if (_lights.TryGetLight(ent, out var light))
                ent.Comp.DefaultColor = light.Color;
        }

        private void OnEquipped(Entity<WearerLightColorComponent> ent, ref ClothingGotEquippedEvent args)
        {
            Color color;
            bool suppressed;

            if (_humanoid.TryGetColors(args.Wearer, out var skin, out _) // GraveShift
                && _humanoid.TryGetSpecies(args.Wearer, out var species)
                && (ent.Comp.Species == null || species == ent.Comp.Species))
            {
                color = skin;
                suppressed = false;
            }
            else
            {
                color = ent.Comp.DefaultColor;
                suppressed = ent.Comp.Species != null;
            }

            SetSuppressed(ent, suppressed);
            _appearance.SetData(ent, ToggleableVisuals.Color, color);
            SyncLight(ent);
        }

        private void OnUnequipped(Entity<WearerLightColorComponent> ent, ref ClothingGotUnequippedEvent args)
        {
            SetSuppressed(ent, false);
            _appearance.SetData(ent, ToggleableVisuals.Color, ent.Comp.DefaultColor);
            SyncLight(ent);
        }

        private void OnLightAttempt(Entity<WearerLightColorComponent> ent, ref AttemptPointLightToggleEvent args)
        {
            if (args.Enabled && ent.Comp.LightSuppressed)
                args.Cancelled = true;
        }

        private void SetSuppressed(Entity<WearerLightColorComponent> ent, bool suppressed)
        {
            if (ent.Comp.LightSuppressed == suppressed)
                return;

            ent.Comp.LightSuppressed = suppressed;
            Dirty(ent);
        }

        private void SyncLight(Entity<WearerLightColorComponent> ent)
        {
            if (!_appearance.TryGetData<bool>(ent, ToggleableVisuals.Enabled, out var enabled) || !enabled)
                return;

            if (!_lights.TryGetLight(ent, out var light))
                return;

            _lights.SetEnabled(ent, !ent.Comp.LightSuppressed, light);
        }
    }
}
