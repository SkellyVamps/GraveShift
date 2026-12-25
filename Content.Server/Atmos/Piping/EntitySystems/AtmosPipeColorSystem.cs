using Content.Server.Atmos.Piping.Components;
using Content.Shared.Atmos.Piping;
using Robust.Server.GameObjects;

namespace Content.Server.Atmos.Piping.EntitySystems
{
    public sealed partial class AtmosPipeColorSystem : EntitySystem
    {
        [Dependency] private SharedAppearanceSystem _appearance = default!;

        public override void Initialize()
        {
            base.Initialize();

            SubscribeLocalEvent<AtmosPipeColorComponent, ComponentStartup>(OnStartup);
            SubscribeLocalEvent<AtmosPipeColorComponent, ComponentShutdown>(OnShutdown);
        }

        private void OnStartup(EntityUid uid, AtmosPipeColorComponent component, ComponentStartup args)
        {
            if (!TryComp(uid, out AppearanceComponent? appearance))
                return;

            _appearance.SetData(uid, PipeColorVisuals.Color, component.Color, appearance);
        }

        private void OnShutdown(EntityUid uid, AtmosPipeColorComponent component, ref ComponentShutdown args)
        {
            if (!TryComp(uid, out AppearanceComponent? appearance))
                return;

            _appearance.SetData(uid, PipeColorVisuals.Color, Color.White, appearance);
        }

        public void SetColor(EntityUid uid, AtmosPipeColorComponent component, Color color)
        {
            component.Color = color;

            if (!TryComp(uid, out AppearanceComponent? appearance))
                return;

            _appearance.SetData(uid, PipeColorVisuals.Color, color, appearance);

            var ev = new AtmosPipeColorChangedEvent(color);
            RaiseLocalEvent(uid, ref ev);
        }

        // GraveShift - the view variables window only knows the component, so look up which entity has it.
        internal void SetColorFromViewVariables(AtmosPipeColorComponent component, Color color)
        {
            var query = AllEntityQuery<AtmosPipeColorComponent>();
            while (query.MoveNext(out var uid, out var other))
            {
                if (!ReferenceEquals(component, other))
                    continue;

                SetColor(uid, component, color);
                return;
            }
        }
    }
}
