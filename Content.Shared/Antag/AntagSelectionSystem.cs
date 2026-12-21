// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Antag.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Shared.Antag;

/// <summary>
/// Shared part of the antag selection system.
/// Goobstation keeps its own selection logic (playtime-weighted pools, fallback roles, late-join odds,
/// Thunderdome exclusion, DB-backed last-rolled time), which needs server-only services and therefore lives in
/// Content.Server/Antag/ServerAntagSelectionSystem*.cs. This class only holds the side-agnostic API, the events
/// and the hooks that shared game rule systems need.
/// </summary>
public abstract partial class AntagSelectionSystem : GameRuleSystem<AntagSelectionComponent>
{
    [Dependency] protected ISharedPlayerManager PlayerManager = default!;
    [Dependency] protected SharedMindSystem Mind = default!;

    // arbitrary random number to give late joining some mild interest.
    public const float LateJoinRandomChance = 0.5f;

    /// <summary>
    /// Attempt to make this player be a late-join antag.
    /// </summary>
    /// <param name="session">The session to attempt to make antag.</param>
    public abstract void TryMakeLateJoinAntag(ICommonSession session);

    /// <summary>
    /// This technically is a gamerule-ent-less way to make an entity an antag.
    /// You should almost never be using this.
    /// </summary>
    public abstract void ForceMakeAntag<T>(ICommonSession? player, string defaultRule) where T : Component;
}

/// <summary>
/// Event raised on a game rule entity in order to determine what the antagonist entity will be.
/// Only raised if the selected player's current entity is invalid.
/// </summary>
[ByRefEvent]
public record struct AntagSelectEntityEvent(ICommonSession? Session, Entity<AntagSelectionComponent> GameRule, List<ProtoId<AntagPrototype>> AntagRoles)
{
    public readonly ICommonSession? Session = Session;

    /// list of antag role prototypes associated with a entity. used by the AntagMultipleRoleSpawnerComponent
    public readonly List<ProtoId<AntagPrototype>> AntagRoles = AntagRoles;

    public bool Handled => Entity != null;

    public EntityUid? Entity;
}

/// <summary>
/// Event raised on a game rule entity to determine the location for the antagonist.
/// </summary>
[ByRefEvent]
public record struct AntagSelectLocationEvent(ICommonSession? Session, Entity<AntagSelectionComponent> GameRule, EntityUid Entity)
{
    public readonly ICommonSession? Session = Session;

    public bool Handled => Coordinates.Any();

    // the entity of the antagonist
    public EntityUid Entity = Entity;

    public List<MapCoordinates> Coordinates = new();
}

/// <summary>
/// Event raised on a game rule entity after the setup logic for an antag is complete.
/// Used for applying additional more complex setup logic.
/// </summary>
[ByRefEvent]
public readonly record struct AfterAntagEntitySelectedEvent(ICommonSession? Session, EntityUid EntityUid, Entity<AntagSelectionComponent> GameRule, AntagSelectionDefinition Def);
