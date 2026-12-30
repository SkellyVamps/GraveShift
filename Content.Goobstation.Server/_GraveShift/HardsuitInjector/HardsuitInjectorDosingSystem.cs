// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.HardsuitInjector;
using Content.Shared._DV.Chemistry.Components;
using Content.Shared.Administration.Logs;
using Content.Shared.Chemistry;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.EntitySystems.Hypospray;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.HardsuitInjector;

/// <summary>
/// Outcome of one attempt to fire a hardsuit injector.
/// </summary>
public enum HardsuitInjectResult : byte
{
    /// <summary>The cartridge was injected into the wearer and used up.</summary>
    Injected,

    /// <summary>No usable cartridge is loaded.</summary>
    NoCartridge,

    /// <summary>The injector has not finished recycling.</summary>
    Recycling,

    /// <summary>The wearer cannot be injected. The cartridge is kept.</summary>
    Blocked,
}

/// <summary>
/// Server half of the hardsuit injector: the manual injection, the automatic injection for critical wearers and
/// the shortened recycle time when a rescuer loads a fresh cartridge.
/// </summary>
public sealed partial class HardsuitInjectorDosingSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private HardsuitInjectorSystem _injector = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private ReactiveSystem _reactive = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;

    /// <summary>
    /// How often worn suits are checked for a critical wearer.
    /// </summary>
    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(0.5);

    private TimeSpan _nextScan = TimeSpan.Zero;

    [SubscribeLocalEvent]
    private void OnInjectAction(Entity<HardsuitInjectorComponent> ent, ref HardsuitInjectorInjectActionEvent args)
    {
        if (args.Handled)
            return;

        if (!_injector.TryGetWearer(ent, out var wearer) || wearer != args.Performer)
            return;

        switch (TryInject(ent, wearer, automatic: false))
        {
            case HardsuitInjectResult.Injected:
                // Only a real injection may restart the action's cooldown.
                args.Handled = true;
                break;
            case HardsuitInjectResult.NoCartridge:
                _audio.PlayPvs(ent.Comp.EmptySound, wearer);
                _popup.PopupEntity(Loc.GetString("hardsuit-injector-popup-no-cartridge"), wearer, wearer);
                break;
            case HardsuitInjectResult.Recycling:
                _popup.PopupEntity(Loc.GetString("hardsuit-injector-popup-recycling",
                        ("seconds", CeilSeconds(_injector.GetRemainingCooldown(ent)))),
                    wearer,
                    wearer);
                break;
            case HardsuitInjectResult.Blocked:
                _popup.PopupEntity(Loc.GetString("hardsuit-injector-popup-cannot-inject"), wearer, wearer);
                break;
        }
    }

    [SubscribeLocalEvent]
    private void OnCartridgeInserted(Entity<HardsuitInjectorComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != HardsuitInjectorComponent.CartridgeSlotId)
            return;

        if (!ent.Comp.AutoInject || !_injector.TryGetWearer(ent, out var wearer) || !IsCritical(wearer))
            return;

        // The injection itself is left to the scan, so that nothing is deleted inside a container event.
        var wait = _injector.ShortenCooldownForRescue(ent);
        if (wait <= TimeSpan.Zero)
            return;

        _popup.PopupEntity(Loc.GetString("hardsuit-injector-popup-will-fire", ("seconds", CeilSeconds(wait))), wearer);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;

        // The second check only matters if the clock was ever turned back.
        if (now < _nextScan && _nextScan - now <= ScanInterval)
            return;

        _nextScan = now + ScanInterval;

        var query = EntityQueryEnumerator<HardsuitInjectorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!comp.AutoInject || !IsCritical(xform.ParentUid))
                continue;

            TryAutoInject((uid, comp));
        }
    }

    /// <summary>
    /// Fires the suit's injector if the suit is worn by somebody in critical condition, a cartridge is loaded and the
    /// injector is ready. This is what the periodic scan runs for every suit.
    /// </summary>
    /// <returns>True if a cartridge was injected.</returns>
    public bool TryAutoInject(Entity<HardsuitInjectorComponent?> suit)
    {
        if (!Resolve(suit, ref suit.Comp, false))
            return false;

        var ent = new Entity<HardsuitInjectorComponent>(suit.Owner, suit.Comp);

        if (!ent.Comp.AutoInject)
            return false;

        if (!_injector.TryGetWearer(ent, out var wearer) || !IsCritical(wearer))
            return false;

        return TryInject(ent, wearer, automatic: true) == HardsuitInjectResult.Injected;
    }

    /// <summary>
    /// Injects the whole loaded cartridge into the wearer and uses the cartridge up.
    /// </summary>
    /// <param name="automatic">True if the suit fired by itself, false if the wearer pressed the button.</param>
    public HardsuitInjectResult TryInject(Entity<HardsuitInjectorComponent> suit, EntityUid wearer, bool automatic)
    {
        if (!_injector.IsReady(suit))
            return HardsuitInjectResult.Recycling;

        if (!_injector.TryGetCartridge(suit, out var cartridge)
            || EntityManager.IsQueuedForDeletion(cartridge)
            || !TryComp<SolutionCartridgeComponent>(cartridge, out var cart)
            || cart.Solution.Volume <= FixedPoint2.Zero)
            return HardsuitInjectResult.NoCartridge;

        if (HasComp<BlockInjectionComponent>(wearer))
            return HardsuitInjectResult.Blocked;

        if (!_solutions.TryGetInjectableSolution(wearer, out var soln, out var target)
            || target.AvailableVolume <= FixedPoint2.Zero)
            return HardsuitInjectResult.Blocked;

        // The cartridge's own data is never changed: a cartridge is either full or gone.
        var dose = cart.Solution.Clone();
        if (dose.Volume > target.AvailableVolume)
            dose = dose.SplitSolution(target.AvailableVolume);

        var cartridgeName = Name(cartridge);

        _reactive.DoEntityReaction(wearer, dose, ReactionMethod.Injection);
        _solutions.Inject(wearer, soln.Value, dose);

        QueueDel(cartridge);
        _injector.StartCooldown(suit);

        _audio.PlayPvs(suit.Comp.InjectSound, wearer);

        var selfMessage = automatic
            ? Loc.GetString("hardsuit-injector-popup-fired-auto")
            : Loc.GetString("hardsuit-injector-popup-fired-self", ("cartridge", cartridgeName));
        var othersMessage = Loc.GetString("hardsuit-injector-popup-fired-others",
            ("wearer", Identity.Entity(wearer, EntityManager)));
        _popup.PopupEntity(selfMessage, othersMessage, wearer, wearer, PopupType.Medium);

        _adminLogger.Add(automatic ? LogType.ForceFeed : LogType.Ingestion,
            LogImpact.Medium,
            $"{ToPrettyString(suit.Owner):using} worn by {ToPrettyString(wearer):target} {(automatic ? "auto-injected" : "injected on the wearer's command")} a solution {SharedSolutionContainerSystem.ToPrettyString(dose):solution} from {ToPrettyString(cartridge):cartridge}");

        return HardsuitInjectResult.Injected;
    }

    private bool IsCritical(EntityUid uid)
    {
        return _mobStateQuery.TryComp(uid, out var mobState) && mobState.CurrentState == MobState.Critical;
    }

    private static int CeilSeconds(TimeSpan time)
    {
        return (int) Math.Ceiling(time.TotalSeconds);
    }
}
