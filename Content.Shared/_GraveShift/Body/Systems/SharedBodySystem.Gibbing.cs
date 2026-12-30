// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body.Components;
using Content.Shared.Destructible;
using OfficialGibbingSystem = Content.Shared.Gibbing.GibbingSystem;

namespace Content.Shared.Body.Systems;

public abstract partial class SharedBodySystem
{
    [Dependency] private OfficialGibbingSystem _officialGibbing = default!;
    [Dependency] private SharedDestructibleSystem _destructible = default!;

    /// <summary>
    /// Gibs anything. A body leaves its organs, which official's gibbing knows nothing about, while its limbs are
    /// destroyed, as in Goob. Everything else goes through official's gibbing.
    /// </summary>
    /// <remarks>
    /// Like official's gibbing it only works on the server, asks whether the target can be destroyed and tells the
    /// target of its destruction.
    /// </remarks>
    /// <param name="target">What to gib.</param>
    /// <param name="gibOrgans">Goob's setting of the same name. The organs come out of the limbs either way.</param>
    /// <param name="splatModifier">How far the pieces of a body fly.</param>
    /// <param name="user">Who did it, if anyone.</param>
    /// <returns>The pieces. Empty if nothing was gibbed.</returns>
    public HashSet<EntityUid> GibAny(EntityUid target, bool gibOrgans = false, float splatModifier = 1f, EntityUid? user = null)
    {
        if (!_net.IsServer || TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target))
            return [];

        if (!HasComp<BodyComponent>(target))
            return _officialGibbing.Gib(target, user: user);

        if (!_destructible.CanDestroy(target))
            return [];

        // May turn a polymorphed target back, which then is not there to be gibbed any more.
        RaiseLocalEvent(target, new DestructionEventArgs());
        return GibBody(target, gibOrgans, splatModifier: splatModifier);
    }
}
