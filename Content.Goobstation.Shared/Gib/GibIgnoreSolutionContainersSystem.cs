using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Gibbing.Events;

namespace Content.Goobstation.Shared.Gib;

public sealed partial class GibIgnoreSolutionContainersSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SolutionManagerComponent, AttemptEntityContentsGibEvent>(OnAttempt);
    }

    // GraveShift - solutions now live in a single SolutionManager container (official solutions refactor)
    private void OnAttempt(Entity<SolutionManagerComponent> ent, ref AttemptEntityContentsGibEvent args)
    {
        args.ExcludedContainers ??= new();
        args.ExcludedContainers.Add(ent.Comp.Container);
    }
}
