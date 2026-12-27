using Content.Shared.Body.Components;

namespace Content.Shared.Body.Systems;

public abstract partial class SharedBodySystem
{
    public void RestoreMissingOrgans(Entity<BodyComponent?> entity)
    {
        // GraveShift
        if (_surgicalQuery.TryComp(entity, out var surgicalBody))
            Restore((entity, surgicalBody), false);
    }
}
