// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using Content.Goobstation.Common.Construction; // Goobstation
using Content.Server._GraveShift.Construction; // GraveShift
using Content.Server.Construction.Components;
using Content.Shared._GraveShift.Construction; // GraveShift
using Content.Shared.ActionBlocker;
using Content.Shared.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Construction.Steps;
using Content.Shared.Coordinates;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind.Components; // Goobstation
using Content.Shared.Storage;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server.Construction
{
    public sealed partial class ConstructionSystem
    {
        [Dependency] private InventorySystem _inventorySystem = default!;
        [Dependency] private SharedInteractionSystem _interactionSystem = default!;
        [Dependency] private ActionBlockerSystem _actionBlocker = default!;
        [Dependency] private SharedHandsSystem _handsSystem = default!;
        [Dependency] private EntityLookupSystem _lookupSystem = default!;
        [Dependency] private EntityWhitelistSystem _whitelistSystem = default!;

        // --- WARNING! LEGACY CODE AHEAD! ---
        // This entire file contains the legacy code for initial construction.
        // This is bound to be replaced by a better alternative (probably using dummy entities)
        // but for now I've isolated them in their own little file. This code is largely unchanged.
        // --- YOU HAVE BEEN WARNED! AAAH! ---

        private readonly Dictionary<ICommonSession, HashSet<int>> _beingBuilt = new();

        private int _nextInitialBuild; // GraveShift

        private void InitializeInitial()
        {
            // <GraveShift> - the wait of a build is an ordinary do-after instead of an awaited one
            SubscribeLocalEvent<InitialConstructionComponent, InitialConstructionDoAfterEvent>(OnInitialConstructionDoAfter);
            SubscribeLocalEvent<InitialConstructionComponent, ComponentShutdown>(OnInitialConstructionShutdown);
            // </GraveShift>
            SubscribeNetworkEvent<TryStartStructureConstructionMessage>(HandleStartStructureConstruction);
            SubscribeNetworkEvent<TryStartItemConstructionMessage>(HandleStartItemConstruction);
        }

        // Goobstation - conflict landmine; should ideally not be in the system or be a cvar but whatever
        // replaces wizcode magic constants
        public const float ConstructGrabRange = 2f;

        // LEGACY CODE. See warning at the top of the file!
        private IEnumerable<EntityUid> EnumerateNearby(EntityUid user)
        {
            foreach (var item in _handsSystem.EnumerateHeld(user))
            {
                if (TryComp(item, out StorageComponent? storage))
                {
                    foreach (var storedEntity in storage.Container.ContainedEntities!)
                    {
                        yield return storedEntity;
                    }
                }

                yield return item;
            }
            // <Goobstation> - lets slimepeople and constructors use their storage
            if (TryComp<StorageComponent>(user, out var userStorage))
                foreach (var userItem in userStorage.Container.ContainedEntities!)
                    yield return userItem;
            // </Goobstation>

            if (_inventorySystem.TryGetContainerSlotEnumerator(user, out var containerSlotEnumerator))
            {
                while (containerSlotEnumerator.MoveNext(out var containerSlot))
                {
                    if(!containerSlot.ContainedEntity.HasValue)
                        continue;

                    if (TryComp(containerSlot.ContainedEntity.Value, out StorageComponent? storage))
                    {
                        foreach (var storedEntity in storage.Container.ContainedEntities)
                        {
                            yield return storedEntity;
                        }
                    }

                    yield return containerSlot.ContainedEntity.Value;
                }
            }

            var pos = TransformSystem.GetMapCoordinates(user);

            // Goobstation - conflict landmine: replace magic constant with ConstructGrabRange
            foreach (var near in _lookupSystem.GetEntitiesInRange(pos, ConstructGrabRange, LookupFlags.Contained | LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate))
            {
                if (near == user)
                    continue;
                if (_interactionSystem.InRangeUnobstructed(pos, near, ConstructGrabRange) && _container.IsInSameOrParentContainer(user, near))
                    yield return near;
            }
        }

        // LEGACY CODE. See warning at the top of the file!
        // GraveShift - takes the materials and starts the do-after. OnInitialConstructionDoAfter does the rest.
        // Returns false if it could not be started, then everything has been put back.
        private bool TryStartInitialConstruction(
            EntityUid user,
            string materialContainer,
            ConstructionGraphPrototype graph,
            ConstructionGraphEdge edge,
            ConstructionGraphNode targetNode,
            EntityCoordinates coords,
            Angle angle = default,
            StructureRequest? structure = null) // GraveShift
        {
            // We need a place to hold our construction items!
            var container = _container.EnsureContainer<Container>(user, materialContainer, out var existed);

            if (existed)
            {
                _popup.PopupEntity(Loc.GetString("construction-system-construct-cannot-start-another-construction"), user, user);
                return false;
            }

            // <GraveShift>
            var build = new InitialConstruction
            {
                Materials = container,
                Graph = graph,
                Edge = edge,
                TargetNode = targetNode,
                Coordinates = coords,
                Angle = angle,
                Structure = structure,
            };
            var containers = build.Stored;
            // </GraveShift>

            var doAfterTime = 0f;

            // HOLY SHIT THIS IS SOME HACKY CODE.
            // But I'd rather do this shit than risk having collisions with other containers.
            Container GetContainer(string name)
            {
                if (containers.TryGetValue(name, out var container1))
                    return container1;

                while (true)
                {
                    var random = _robustRandom.Next();
                    var c = _container.EnsureContainer<Container>(user, random.ToString(), out var exists);

                    if (exists)
                        continue;

                    containers[name] = c;
                    return c;
                }
            }

            var failed = false;

            var used = new HashSet<EntityUid>();

            foreach (var step in edge.Steps)
            {
                doAfterTime += step.DoAfter;

                var handled = false;

                switch (step)
                {
                    case MaterialConstructionGraphStep materialStep:
                        foreach (var entity in EnumerateNearby(user))
                        {
                            if (!materialStep.EntityValid(entity, out var stack))
                                continue;

                            if (used.Contains(entity))
                                continue;

                            // TODO allow taking from several stacks.
                            // Also update crafting steps to check if it works.
                            var splitStack = _stackSystem.Split((entity, stack), materialStep.Amount, user.ToCoordinates(0, 0));

                            if (splitStack == null)
                                continue;

                            if (string.IsNullOrEmpty(materialStep.Store))
                            {
                                if (!_container.Insert(splitStack.Value, container))
                                    continue;
                            }
                            else if (!_container.Insert(splitStack.Value, GetContainer(materialStep.Store)))
                                continue;

                            handled = true;
                            break;
                        }

                        break;

                    case ArbitraryInsertConstructionGraphStep arbitraryStep:
                        var toFind = arbitraryStep.Amount;
                        foreach (var entity in new HashSet<EntityUid>(EnumerateNearby(user)))
                        {
                            if (!arbitraryStep.EntityValid(entity, EntityManager, Factory))
                                continue;

                            if (used.Contains(entity))
                                continue;

                            // Dump out any stored entities in used entity
                            if (TryComp<StorageComponent>(entity, out var storage))
                            {
                                _container.EmptyContainer(storage.Container);
                            }

                            if (string.IsNullOrEmpty(arbitraryStep.Store))
                            {
                                if (!_container.Insert(entity, container))
                                    continue;
                            }
                            else if (!_container.Insert(entity, GetContainer(arbitraryStep.Store)))
                                continue;

                            used.Add(entity);
                            toFind--;
                            if (toFind > 0)
                                continue;

                            handled = true;
                            break;
                        }

                        break;
                }

                if (handled == false)
                {
                    failed = true;
                    break;
                }

                build.Steps.Add(step); // GraveShift
            }

            if (failed)
            {
                _popup.PopupEntity(Loc.GetString("construction-system-construct-no-materials"), user, user);
                ReturnMaterials(build); // GraveShift
                return false;
            }

            // <GraveShift>
            var id = _nextInitialBuild++;
            var builds = EnsureComp<InitialConstructionComponent>(user).Builds;
            builds.Add(id, build);
            // </GraveShift>

            var doAfterArgs = new DoAfterArgs(EntityManager, user, doAfterTime, new InitialConstructionDoAfterEvent(id), user) // GraveShift
            {
                BreakOnDamage = true,
                BreakOnMove = true,
                NeedHand = false,
                // allow simultaneously starting several construction jobs using the same stack of materials.
                CancelDuplicate = false,
                BlockDuplicate = false,
            };

            // <GraveShift> - one without any length is already finished when this returns
            if (_doAfterSystem.TryStartDoAfter(doAfterArgs))
                return true;

            builds.Remove(id);
            ReturnMaterials(build);
            return false;
            // </GraveShift>
        }

        // <GraveShift>
        private void OnInitialConstructionDoAfter(Entity<InitialConstructionComponent> ent, ref InitialConstructionDoAfterEvent args)
        {
            if (!ent.Comp.Builds.Remove(args.Build, out var build))
                return;

            EntityUid? built = null;
            if (args.Cancelled)
                ReturnMaterials(build);
            else
                built = FinishInitialConstruction(ent, build);

            if (built is { } entity)
                OnInitialConstructionFinished(ent, entity, build);

            if (build.Structure is { } structure)
                ReleaseAck(structure);

            var ended = new InitialConstructionEndedEvent(built);
            RaiseLocalEvent(ent, ref ended);
        }

        private void OnInitialConstructionShutdown(Entity<InitialConstructionComponent> ent, ref ComponentShutdown args)
        {
            foreach (var build in ent.Comp.Builds.Values)
            {
                if (build.Structure is { } structure)
                    ReleaseAck(structure);
            }
        }

        /// <summary>
        /// Lets a player build from the same construction ghost again.
        /// </summary>
        private void ReleaseAck(StructureRequest request)
        {
            // Goobstation - not added for constructor
            if (request.Session is { } session && _beingBuilt.TryGetValue(session, out var acks))
                acks.Remove(request.Ack);
        }

        private void ReturnMaterials(InitialConstruction build)
        {
            foreach (var entity in build.Materials.ContainedEntities.ToArray())
            {
                _container.Remove(entity, build.Materials);
            }

            foreach (var cont in build.Stored.Values)
            {
                foreach (var entity in cont.ContainedEntities.ToArray())
                {
                    _container.Remove(entity, cont);
                }
            }

            // If we don't do this, items are invisible for some fucking reason. Nice.
            Timer.Spawn(1, () => ShutdownContainers(build));
        }

        private void ShutdownContainers(InitialConstruction build)
        {
            _container.ShutdownContainer(build.Materials);
            foreach (var c in build.Stored.Values.ToArray())
            {
                _container.ShutdownContainer(c);
            }
        }

        private EntityUid? FinishInitialConstruction(EntityUid user, InitialConstruction build)
        {
            var graph = build.Graph;
            var edge = build.Edge;
            // </GraveShift>

            var newEntityProto = graph.Nodes[edge.Target].Entity.GetId(null, user, new(EntityManager));
            var newEntity = SpawnAttachedTo(newEntityProto, build.Coordinates, rotation: build.Angle); // GraveShift

            if (!TryComp(newEntity, out ConstructionComponent? construction))
            {
                Log.Error($"Initial construction does not have a valid target entity! It is missing a ConstructionComponent.\nGraph: {graph.ID}, Initial Target: {edge.Target}, Ent. Prototype: {newEntityProto}\nCreated Entity {ToPrettyString(newEntity)} will be deleted.");
                Del(newEntity); // Screw you, make proper construction graphs.
                return null;
            }

            // We attempt to set the pathfinding target.
            SetPathfindingTarget(newEntity, build.TargetNode.Name, construction); // GraveShift

            // We preserve the containers...
            foreach (var (name, cont) in build.Stored) // GraveShift
            {
                var newCont = _container.EnsureContainer<Container>(newEntity, name);

                foreach (var entity in cont.ContainedEntities.ToArray())
                {
                    _container.Remove(entity, cont, reparent: false, force: true);
                    _container.Insert(entity, newCont);
                }
            }

            // We now get rid of all them.
            ShutdownContainers(build); // GraveShift

            // We have step completed steps!
            foreach (var step in build.Steps) // GraveShift
            {
                foreach (var completed in step.Completed)
                {
                    completed.PerformAction(newEntity, user, EntityManager);
                }
            }

            // And we also have edge completed effects!
            foreach (var completed in edge.Completed)
            {
                completed.PerformAction(newEntity, user, EntityManager);
            }

            return newEntity;
        }

        // <GraveShift> - what the two callers did after the wait
        private void OnInitialConstructionFinished(EntityUid user, EntityUid built, InitialConstruction build)
        {
            // <Goobstation>
            var constructedEv = new ConstructedEvent(built);
            RaiseLocalEvent(user, ref constructedEv);
            // </Goobstation>

            if (build.Structure is not { } structure)
            {
                // Just in case this is a stack, attempt to merge it. If it isn't a stack, this will just normally pick up
                // or drop the item as normal.
                _stackSystem.TryMergeToHands(built, user);
                return;
            }

            RaiseNetworkEvent(new AckStructureConstructionMessage(structure.Ack, GetNetEntity(built)), user);
            _adminLogger.Add(LogType.Construction, LogImpact.Low, $"{ToPrettyString(user):player} has turned a {structure.Prototype} construction ghost into {ToPrettyString(built)} at {Transform(built).Coordinates}");
        }
        // </GraveShift>

        private void HandleStartItemConstruction(TryStartItemConstructionMessage ev, EntitySessionEventArgs args)
        {
            if (args.SenderSession.AttachedEntity is {Valid: true} user)
                TryStartItemConstruction(ev.PrototypeName, user);
        }

        // LEGACY CODE. See warning at the top of the file!
        /// <summary>
        /// GraveShift: returns whether the crafting was started. An <see cref="InitialConstructionEndedEvent"/> follows on
        /// the user when it is done or interrupted. That can be before this returns, if it takes no time.
        /// </summary>
        public bool TryStartItemConstruction(string prototype, EntityUid user)
        {
            if (!ProtoMan.TryIndex(prototype, out ConstructionPrototype? constructionPrototype))
            {
                Log.Error($"Tried to start construction of invalid recipe '{prototype}'!");
                return false;
            }

            if (!ProtoMan.TryIndex(constructionPrototype.Graph,
                    out ConstructionGraphPrototype? constructionGraph))
            {
                Log.Error(
                    $"Invalid construction graph '{constructionPrototype.Graph}' in recipe '{prototype}'!");
                return false;
            }

            if (_whitelistSystem.IsWhitelistFail(constructionPrototype.EntityWhitelist, user))
            {
                _popup.PopupEntity(Loc.GetString("construction-system-cannot-start"), user, user);
                return false;
            }

            var startNode = constructionGraph.Nodes[constructionPrototype.StartNode];
            var targetNode = constructionGraph.Nodes[constructionPrototype.TargetNode];
            var pathFind = constructionGraph.Path(startNode.Name, targetNode.Name);

            if (!_actionBlocker.CanInteract(user, null))
                return false;

            if (HasComp<MindContainerComponent>(user)
                && !HasComp<HandsComponent>(user)) // goobstation - don't require hands for constructor
                return false;

            foreach (var condition in constructionPrototype.Conditions)
            {
                if (!condition.Condition(user, user.ToCoordinates(0, 0), Direction.South))
                    return false;
            }

            if (pathFind == null)
            {
                throw new InvalidDataException(
                    $"Can't find path from starting node to target node in construction! Recipe: {prototype}");
            }

            var edge = startNode.GetEdge(pathFind[0].Name);

            if (edge == null)
            {
                throw new InvalidDataException(
                    $"Can't find edge from starting node to the next node in pathfinding! Recipe: {prototype}");
            }

            // No support for conditions here!

            foreach (var step in edge.Steps)
            {
                switch (step)
                {
                    case ToolConstructionGraphStep _:
                        throw new InvalidDataException("Invalid first step for construction recipe!");
                }
            }

            // GraveShift - OnInitialConstructionFinished does the rest
            return TryStartInitialConstruction(
                user,
                "item_construction",
                constructionGraph,
                edge,
                targetNode,
                Transform(user).Coordinates);
        }

        // LEGACY CODE. See warning at the top of the file!
        private void HandleStartStructureConstruction(TryStartStructureConstructionMessage ev, EntitySessionEventArgs args)
        {
            // <Goobstation> - use public API
            if (args.SenderSession.AttachedEntity is {} user)
                TryStartStructureConstruction(user,
                    ev.PrototypeName,
                    GetCoordinates(ev.Location),
                    ev.Angle,
                    ev.Ack,
                    args.SenderSession,
                    ev.With);
        }

        /// <summary>
        /// Goobstation - Taken out of HandleStartStructureConstruction
        /// Changed to return false and only send the ack event to the user.
        /// GraveShift: returns whether the building was started. An <see cref="InitialConstructionEndedEvent"/> follows on
        /// the user when it is done or interrupted. That can be before this returns, if it takes no time.
        /// </summary>
        public bool TryStartStructureConstruction(EntityUid user,
            string prototypeName,
            EntityCoordinates location,
            Angle angle,
            int ack = 0,
            ICommonSession? senderSession = null,
            NetEntity? with = null)
        {
            // </Goobstation>
            if (!ProtoMan.TryIndex(prototypeName, out ConstructionPrototype? constructionPrototype))
            {
                Log.Error($"Tried to start construction of invalid recipe '{prototypeName}'!");
                RaiseNetworkEvent(new AckStructureConstructionMessage(ack), user);
                return false;
            }

            if (!PrototypeManager.TryIndex(constructionPrototype.Graph, out ConstructionGraphPrototype? constructionGraph))
            {
                Log.Error($"Invalid construction graph '{constructionPrototype.Graph}' in recipe '{prototypeName}'!");
                RaiseNetworkEvent(new AckStructureConstructionMessage(ack), user);
                return false;
            }

            if (_whitelistSystem.IsWhitelistFail(constructionPrototype.EntityWhitelist, user))
            {
                _popup.PopupEntity(Loc.GetString("construction-system-cannot-start"), user, user);
                return false;
            }

            if (_container.IsEntityInContainer(user))
            {
                _popup.PopupEntity(Loc.GetString("construction-system-inside-container"), user, user);
                return false;
            }

            var startNode = constructionGraph.Nodes[constructionPrototype.StartNode];
            var targetNode = constructionGraph.Nodes[constructionPrototype.TargetNode];
            var pathFind = constructionGraph.Path(startNode.Name, targetNode.Name);

            if (senderSession is {} session) // Goobstation - ignore check for constructor
            {
                if (_beingBuilt.TryGetValue(session, out var set))
                {
                    if (!set.Add(ack))
                    {
                        _popup.PopupEntity(Loc.GetString("construction-system-already-building"), user, user);
                        return false;
                    }
                }
                else
                {
                    var newSet = new HashSet<int> {ack};
                    _beingBuilt[session] = newSet;
                }
            }

            // Goobstation - can only realistically happen for sus clients, but ignore this for constructor
            HandsComponent? hands = null;
            if (senderSession != null && !TryComp(user, out hands))
                return false;

            if (!location.IsValid(EntityManager) || !double.IsFinite(angle.Theta))
            {
                Cleanup();
                return false;
            }

            foreach (var condition in constructionPrototype.Conditions)
            {
                if (!condition.Condition(user, location, angle.GetCardinalDir()))
                {
                    Cleanup();
                    return false;
                }
            }

            void Cleanup()
            {
                if (senderSession is {} session) // Goobstation - not added for constructor
                    _beingBuilt[session].Remove(ack);
            }

            // Goobstation
            EntityUid? entWith = with == null ? null : GetEntity(with);
            if (with != null && entWith != null)
            {
                // sus client can't use steel half the station away to build
                var userPos = TransformSystem.GetMapCoordinates(user);
                var withPos = TransformSystem.GetMapCoordinates(entWith.Value);
                if (!_container.IsInSameOrParentContainer(user, entWith.Value)
                    || !_interactionSystem.InRangeUnobstructed(userPos, withPos, ConstructGrabRange))
                {
                    Cleanup();
                    return false;
                }
            }
            else if (hands != null)
            {
                entWith = _handsSystem.GetActiveItem((user, hands));
            }

            if (!_actionBlocker.CanInteract(user, null))
            {
                Cleanup();
                return false;
            }

            var mapPos = TransformSystem.ToMapCoordinates(location);
            var predicate = GetPredicate(constructionPrototype.CanBuildInImpassable, mapPos);

            if (!_interactionSystem.InRangeUnobstructed(user, mapPos, predicate: predicate))
            {
                Cleanup();
                return false;
            }

            if (pathFind == null)
                throw new InvalidDataException($"Can't find path from starting node to target node in construction! Recipe: {prototypeName}");

            var edge = startNode.GetEdge(pathFind[0].Name);

            if(edge == null)
                throw new InvalidDataException($"Can't find edge from starting node to the next node in pathfinding! Recipe: {prototypeName}");

            if (senderSession != null) // Goobstation - don't check this for constructor machine
            {
                var valid = false;

                if (entWith is not {Valid: true} holding) // Goobstation - don't check for constructor machine
                {
                    Cleanup();
                    return false;
                }

                // No support for conditions here!

                foreach (var step in edge.Steps)
                {
                    switch (step)
                    {
                        case EntityInsertConstructionGraphStep entityInsert:
                            if (entityInsert.EntityValid(holding, EntityManager, Factory))
                                valid = true;
                            break;
                        case ToolConstructionGraphStep _:
                            throw new InvalidDataException("Invalid first step for item recipe!");
                    }

                    if (valid)
                        break;
                }

                if (!valid)
                {
                    Cleanup();
                    return false;
                }
            }

            // <GraveShift> - OnInitialConstructionFinished does the rest
            if (!TryStartInitialConstruction(user,
                    (ack + constructionPrototype.GetHashCode()).ToString(),
                    constructionGraph,
                    edge,
                    targetNode,
                    location,
                    constructionPrototype.CanRotate ? angle : Angle.Zero,
                    new StructureRequest(prototypeName, ack, senderSession)))
            {
                Cleanup();
                return false;
            }

            return true;
            // </GraveShift>
        }
    }
}
