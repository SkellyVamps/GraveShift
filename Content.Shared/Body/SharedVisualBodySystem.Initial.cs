using Content.Shared.Body.Systems; // GraveShift
using Content.Shared.Humanoid;

namespace Content.Shared.Body;

public abstract partial class SharedVisualBodySystem
{
    private void InitializeInitial()
    {
        SubscribeLocalEvent<VisualBodyComponent, MapInitEvent>(OnVisualMapInit, after: [typeof(InitialBodySystem), typeof(SharedBodySystem)]); // GraveShift - SharedBodySystem
        SubscribeLocalEvent<VisualBodyComponent, OrganInsertedIntoEvent>(OnNewOrgan); // GraveShift
    }

    private void OnVisualMapInit(Entity<VisualBodyComponent> ent, ref MapInitEvent args)
    {
        // GraveShift - not always the default looks: some start with a profile, or already have theirs.
        if (HasComp<HumanoidAppearanceComponent>(ent))
            _humanoid.LoadInitialLooks(ent);
    }
}
