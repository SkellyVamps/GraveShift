using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared.Antag.Components;
using Content.Shared.Antag.Selectors;
using Content.Shared.Database;
using Content.Shared.Ghost.Components;
using Content.Shared.Humanoid;
using Content.Shared.Players;
using JetBrains.Annotations;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Shared.Antag;

public abstract partial class AntagSelectionSystem
{
    /// <inhereitdoc cref="CanBeAntag(ICommonSession,Entity{AntagSelectionComponent},AntagSpecifierPrototype,bool)"/>
    [PublicAPI]
    public bool CanBeAntag(ICommonSession player, AntagRule antagRule, bool checkPref = true)
    {
        return CanBeAntag(player, antagRule.GameRule, antagRule.Definition, checkPref);
    }

    /// <inhereitdoc cref="CanBeAntag(ICommonSession,Entity{AntagSelectionComponent},AntagSpecifierPrototype,bool)"/>
    [PublicAPI]
    public bool CanBeAntag(ICommonSession player,
        Entity<AntagSelectionComponent> gameRule,
        ProtoId<AntagSpecifierPrototype> proto,
        bool checkPref = true)
    {
        // Can't be this antag if it doesn't exist :)
        if (!ProtoMan.Resolve(proto, out var antag))
            return false;

        return CanBeAntag(player, gameRule, antag, checkPref);
    }

    /// <summary>
    /// Verifies that a player is able to be an antag performing a wide variety of checks.
    /// </summary>
    /// <param name="player">Player we're checking</param>
    /// <param name="gameRule">Game rule which we want to be an antag for, needed to ensure we haven't already been selected.</param>
    /// <param name="def">Antag definition we want to become</param>
    /// <param name="checkPref">Whether we want to check our antag preferences or not.</param>
    /// <returns>True if this player can be an antagonist.</returns>
    [PublicAPI]
    public bool CanBeAntag(ICommonSession player,
        Entity<AntagSelectionComponent> gameRule,
        AntagSpecifierPrototype def,
        bool checkPref = true)
    {
        if (!IsSessionValid(player, gameRule, def))
            return false;

        // GraveShift: official only looks at this antag, which lets one player take two slots of the same rule
        if (gameRule.Comp.PreSelectedSessions.Values.Any(sessions => sessions.Contains(player)))
            return false;

        // Add player to the appropriate antag pool
        if (checkPref && !TryGetValidAntagPreferences(player, def.PrefRoles))
            return false;

        return true;
    }

    /// <inhereitdoc cref="IsSessionValid(ICommonSession,Entity{AntagSelectionComponent},ProtoId{AntagSpecifierPrototype})"/>
    public bool IsSessionValid(ICommonSession player,
        Entity<AntagSelectionComponent> gameRule,
        ProtoId<AntagSpecifierPrototype> def)
    {
        if (!ProtoMan.Resolve(def, out var antag))
            return false;

        return IsSessionValid(player, gameRule, antag);
    }

    /// <summary>
    /// Checks if our session can play a given antagonist, checking if the session is role banned from the antag,
    /// </summary>
    /// <param name="player">Player which we are checking antag viability for</param>
    /// <param name="gameRule">Game that's trying to make this player an antag.</param>
    /// <param name="def">Antag definition we're checking against.</param>
    /// <returns>True if there is nothing stopping this session from becoming this antagonist.</returns>
    [PublicAPI]
    public bool IsSessionValid(ICommonSession player,
        Entity<AntagSelectionComponent> gameRule,
        AntagSpecifierPrototype def)
    {
        // Cannot be antag if you're not in the game.
        if (IsDisconnected(player))
            return false;

        if (IsAntagBanned(player, def))
            return false;

        // If our antag is mutually exclusive with other antags, yell about it!
        switch (def.MultiAntagSetting)
        {
            case AntagAcceptability.None:
            {
                if (IsAssignedAntag(player, gameRule))
                    return false;
                break;
            }
            case AntagAcceptability.NotExclusive:
            {
                if (IsAssignedExclusiveAntag(player, gameRule))
                    return false;
                break;
            }
        }

        return player.AttachedEntity == null || HasComp<GhostComponent>(player.AttachedEntity) || IsEntityValid(player, def);
    }

    /// <inhereitdoc cref="IsMindValid(EntityUid?,AntagSpecifierPrototype)"/>
    public bool IsMindValid(ICommonSession session, AntagSpecifierPrototype def)
    {
        return IsMindValid(session.GetMind(), def);
    }

    /// <summary>
    /// Checks if the given mind entity is valid for the specified antag.
    /// </summary>
    /// <param name="mind">Mind we are checking</param>
    /// <param name="def">Antag definition we want to give this mind.</param>
    /// <returns>True if there is nothing stopping this mind entity from being this antag.</returns>
    private bool IsMindValid([NotNullWhen(true)] EntityUid? mind, AntagSpecifierPrototype def)
    {
        // The jobless can always be antag!
        if (!Jobs.MindTryGetJob(mind, out var job))
            return true;

        // "Sorry buddy, but you can't be a traitor and the head of security" - Urist 1984
        // This checks nullability for our mind for free as well!
        if (def.JobBlacklist?.Contains(job) ?? false)
            return false;

        if (!def.JobWhitelist?.Contains(job) ?? false)
            return false;

        return true;
    }

    /// <summary>
    /// Checks both the mind and attached entity of the given session to see if anything is blocking it from being converted to an antag.
    /// </summary>
    /// <param name="session">Entity whose validity we're checking.</param>
    /// <param name="def">Antag definition we want to give them.</param>
    /// <returns>True if there is nothing stopping this entity from being this antag. Or if there is no entity.</returns>
    public bool IsEntityValid(ICommonSession session, AntagSpecifierPrototype def)
    {
        return IsMindValid(session, def) && IsEntityValid(session.AttachedEntity, def);
    }

    /// <inhereitdoc cref="IsEntityValid(EntityUid?,AntagSpecifierPrototype)"/>
    public bool IsEntityValid(EntityUid? uid, ProtoId<AntagSpecifierPrototype> def)
    {
        if (!ProtoMan.Resolve(def, out var antag))
            return false;

        return IsEntityValid(uid, antag);
    }

    /// <summary>
    /// Checks if the given entity is able to become the given antagonist.
    /// Note that this does not check if the entity had a mind or if that mind can become an antag.
    /// </summary>
    /// <param name="uid">Entity whose validity we're checking.</param>
    /// <param name="def">Antag definition we want to give them.</param>
    /// <returns>True if there is nothing stopping this entity from being this antag. Or if there is no entity.</returns>
    public bool IsEntityValid(EntityUid? uid, AntagSpecifierPrototype def)
    {
        // If the player has not spawned in as any entity (e.g., in the lobby), they can be given an antag role/entity.
        // GraveShift: official's whitelist check below refuses them
        if (uid == null)
            return true;

        if (!Whitelist.CheckBoth(uid, def.Blacklist, def.Whitelist))
            return false;

        if (_arrivals.IsOnArrivals((uid.Value, null)))
            return false;

        if (IsBodyExcluded(uid.Value)) // GraveShift
            return false;

        // No ghosts!!!
        if (HasComp<GhostComponent>(uid))
            return false;

        if (!def.AllowNonHumans && !HasComp<HumanoidAppearanceComponent>(uid))
            return false;

        return true;
    }

    /// <summary>
    /// GraveShift: whether something other than the antag's own rules keeps this body from being picked.
    /// </summary>
    protected virtual bool IsBodyExcluded(EntityUid uid)
    {
        return false;
    }

    /// <summary>
    /// Checks if our session is banned from playing this antag. If so returns true.
    /// This is separate so that methods which normally force antag can return early.
    /// </summary>
    /// <param name="session">Player who may or may not be banned from an antagonist</param>
    /// <param name="definition">The definition which a player may or may not be banned from</param>
    /// <returns>True if any of the preferred roles within the definition hit a ban.</returns>
    [PublicAPI]
    public abstract bool IsAntagBanned(ICommonSession session, AntagSpecifierPrototype definition);

    /// <inheritdoc cref="TryMakeAntag(Entity{AntagSelectionComponent},AntagSpecifierPrototype,ICommonSession,bool)"/>
    [PublicAPI]
    public bool TryMakeAntag(Entity<AntagSelectionComponent> gameRule,
        ProtoId<AntagSpecifierPrototype> proto,
        ICommonSession session,
        bool checkPref = true)
    {
        if (!ProtoMan.Resolve(proto, out var def))
            return false;

        return TryMakeAntag(gameRule, def, session, checkPref);
    }

    /// <summary>
    /// Tries to make a given player into the specified antagonist for the given game rule.
    /// </summary>
    [PublicAPI]
    public bool TryMakeAntag(Entity<AntagSelectionComponent> gameRule,
        AntagSpecifierPrototype prototype,
        ICommonSession session,
        bool checkPref = true)
    {
        AdminLogger.Add(LogType.AntagSelection,
            $"Start trying to make {session} become the antagonist: {ToPrettyString(gameRule)}, {prototype.ID}");

        if (!CanBeAntag(session, gameRule, prototype, checkPref))
            return false;

        PreSelectSession(gameRule, prototype, session);
        return TryInitializeAntag(gameRule, prototype, session);
    }

    /// <summary>
    /// GraveShift: finds the first antag of a rule that has open slots.
    /// Replaces official's TryAssignNextAvailableAntag, the late join chance depends on which antag it is.
    /// </summary>
    /// <param name="gameRule">GameRule we are checking for antags.</param>
    /// <param name="players">Current number of players in the round. Used to determine antag count.</param>
    /// <param name="next">The antag with an open slot.</param>
    private bool TryGetNextAvailableAntag(Entity<AntagSelectionComponent> gameRule,
        int players,
        [NotNullWhen(true)] out AntagCountSelector? next)
    {
        // Because this value can theoretically fluctuate as players leave and join, we don't want to cache it.
        var counts = GetAntagCounts(gameRule.Comp, players);
        for (var i = 0; i < counts.Length; i++)
        {
            next = gameRule.Comp.Antags[i];
            if (GetAssignedAntagCount(gameRule, next) < counts[i])
                return true;
        }

        next = null;
        return false;
    }

    /// <summary>
    /// Attempt to make this player be a late-join antag.
    /// </summary>
    /// <param name="session">The session to attempt to make antag.</param>
    [PublicAPI]
    public bool TryMakeLateJoinAntag(ICommonSession session)
    {
        // TODO: We may want to query all rules to add late joins to pre-selections?
        // This logic is effectively copy-pasted from the old system with some fixes.
        var query = QueryActiveRules();
        var rules = new List<(EntityUid, AntagSelectionComponent)>();
        while (query.MoveNext(out var uid, out var antag, out _, out _))
        {
            // This is intended to only be used for ghost roles so it shouldn't be assigned for late joins
            if (antag.SelectionTime == AntagSelectionTime.Never || !antag.LateJoinAdditional)
                continue;

            rules.Add((uid, antag));
        }

        RobustRandom.Shuffle(rules);

        var players = GetActivePlayerCount();

        foreach (var (uid, antag) in rules)
        {
            // Goobstation: every rule has its own chance, by how many players it wants per antag, instead of one roll of 50%.
            if (!TryGetNextAvailableAntag((uid, antag), players, out var selector)
                || !RobustRandom.Prob(selector.PlayerRatio == 0 ? LateJoinRandomChance : Math.Clamp(1f / selector.PlayerRatio, 0f, 1f)))
                continue;

            if (TryMakeAntag((uid, antag), selector.Proto, session))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Takes a list of AntagRules and tries to make ghost roles out of them.
    /// </summary>
    /// <param name="antagRules">list of antag rules we wish to turn into ghost roles.
    /// Note, a ghost role can only be created if the rule has the ghost role spawner protoId set to a valid prototype.</param>
    /// <param name="assert">Whether we should throw if the spawner prototype doesn't exist.</param>
    [PublicAPI]
    public void SpawnGhostRoles(List<AntagRule> antagRules, bool assert = false)
    {
        foreach (var rule in antagRules)
        {
            SpawnGhostRoles(rule.GameRule, rule.Definition, rule.Count, assert);
        }
    }

    /// <inheritdoc cref="SpawnGhostRoles(Entity{AntagSelectionComponent},List{AntagCount},bool)"/>
    [PublicAPI]
    public void SpawnGhostRoles(Entity<AntagSelectionComponent> gameRule, int playerCount, bool assert = false)
    {
        SpawnGhostRoles(gameRule, GetAntags(gameRule, playerCount), assert);
    }

    /// <summary>
    /// Takes a list of AntagCounts and tries to make ghost roles out of them
    /// </summary>
    /// <param name="gameRule">Game rule with the associated antags we're spawning</param>
    /// <param name="antagRules">Antags we want to make into ghost roles, with paired counts we need to spawn</param>
    /// <param name="assert">Whether we should throw if the spawner prototype doesn't exist.</param>
    [PublicAPI]
    public void SpawnGhostRoles(Entity<AntagSelectionComponent> gameRule, List<AntagCount> antagRules, bool assert = false)
    {
        foreach (var rule in antagRules)
        {
            SpawnGhostRoles(gameRule, rule.Definition, rule.Count, assert);
        }
    }

    /// <inheritdoc cref="SpawnGhostRoles(Entity{AntagSelectionComponent},AntagSpecifierPrototype,int,bool)"/>
    [PublicAPI]
    public void SpawnGhostRoles(Entity<AntagSelectionComponent> gameRule,
        ProtoId<AntagSpecifierPrototype> protoId,
        int count,
        bool assert = false)
    {
        if (!ProtoMan.Resolve(protoId, out var antag))
            return;

        SpawnGhostRoles(gameRule, antag, count, assert);
    }

    /// <summary>
    /// Creates ghost role spawners for a given antag definition equivalent to the count.
    /// </summary>
    /// <param name="gameRule">Game rule with the associated antags we're spawning</param>
    /// <param name="proto">Antag prototype we're spawning.</param>
    /// <param name="count">Amount of ghost roles we are spawning.</param>
    /// <param name="assert">Whether we should throw if the spawner prototype doesn't exist.</param>
    [PublicAPI]
    public void SpawnGhostRoles(Entity<AntagSelectionComponent> gameRule, AntagSpecifierPrototype proto, int count, bool assert = false)
    {
        for (var i = 0; i < count; i++)
        {
            SpawnGhostRole(gameRule, proto, assert);
        }
    }

    /// <summary>
    /// Creates a ghost role spawner of a given antag for a given game rule.
    /// </summary>
    /// <param name="gameRule">Game rule with the associated antags we're spawning</param>
    /// <param name="proto">Antag prototype we're spawning.</param>
    /// <param name="assert">Whether we should throw if the spawner prototype doesn't exist.</param>
    [PublicAPI]
    public void SpawnGhostRole(Entity<AntagSelectionComponent> gameRule, AntagSpecifierPrototype proto, bool assert = false)
    {
        if (proto.SpawnerPrototype is not { } spawnerPrototype)
        {
            DebugTools.Assert(!assert, $"Tried to spawn a ghost role for {proto.ID}, but it had no prototype!");
            return;
        }

        if (!TryGetValidSpawnPosition(gameRule, proto, out var coordinates))
        {
            Log.Error(
                $"Found no valid positions to place antag spawner for game rule: {ToPrettyString(gameRule)}, antag: {proto.ID}");
            return;
        }

        var spawner = Spawn(spawnerPrototype, coordinates.Value);
        if (!TryComp<GhostRoleAntagSpawnerComponent>(spawner, out var spawnerComp))
        {
            Log.Error($"Antag spawner {spawner} does not have a {nameof(GhostRoleAntagSpawnerComponent)}.");
            AdminLogger.Add(LogType.AntagSelection,
                $"Antag spawner {spawner} in game rule {ToPrettyString(gameRule)} failed due to not having {nameof(GhostRoleAntagSpawnerComponent)}.");
            Del(spawner);
            return;
        }

        spawnerComp.Rule = gameRule;
        spawnerComp.Definition = proto;
    }

    /// <summary>
    /// Attempts to find a valid existing game rule for our antag, creating a new one if none exist.
    /// Then makes our player into the rule's first antag with an open slot, or its last one if there are no open slots.
    /// Use the overload that names the antag unless the rule comes from data.
    /// </summary>
    /// <remarks>
    /// GraveShift: not obsolete as in official, since entities such as the traitor reinforcement only name a rule. Like the
    /// overload that names the antag it checks nothing.
    /// </remarks>
    public void ForceMakeAntag<T>(ICommonSession player, EntProtoId defaultRule) where T : Component
    {
        if (ForceGetGameRuleEnt<T>(defaultRule) is not { } rule)
            return;

        if (!TryGetNextAvailableAntag(rule, GetActivePlayerCount(), out var antag))
            antag = rule.Comp.Antags.LastOrDefault();

        if (antag != null && ProtoMan.Resolve(antag.Proto, out var proto))
            ForceMakeAntag(player, rule, proto);
    }

    /// <inhereitdoc cref="ForceMakeAntag{T}(ICommonSession,EntProtoId,AntagSpecifierPrototype)"/>
    public void ForceMakeAntag<T>(ICommonSession player, EntProtoId ruleProto, ProtoId<AntagSpecifierPrototype> antagProto) where T : Component
    {
        if (!ProtoMan.Resolve(antagProto, out var antag))
            return;

        ForceMakeAntag<T>(player, ruleProto, antag);
    }

    /// <summary>
    /// Attempts to create a specific antag from a specific game rule prototype. Checking if the game rule already exists first.
    /// </summary>
    /// <param name="player">Player we are making into an antag</param>
    /// <param name="ruleProto">Game rule prototype associated with the antag we are creating.</param>
    /// <param name="proto">Prototype for the antag we are creating.</param>
    /// <typeparam name="T">Component from the game rule we are creating, for faster querying.</typeparam>
    /// <remarks>
    /// Do not use this method for anything other than debugging purposes.
    /// This ignores antag bans and the like so genuinely *do not use this unless it's for debugging purposes*
    /// </remarks>
    public void ForceMakeAntag<T>(ICommonSession player, EntProtoId ruleProto, AntagSpecifierPrototype proto) where T : Component
    {
        if (ForceGetGameRuleEnt<T>(ruleProto) is not { } rule)
            return;

        // GraveShift: official logs this error too when the player could not be made into the antag
        if (rule.Comp.Antags.All(antag => antag.Proto != proto.ID))
        {
            Log.Error($"Antag Prototype {proto.ID} does not exist in {ToPrettyString(rule)}, {ruleProto}");
            return;
        }

        ForceMakeAntag(player, rule, proto);
    }

    private void ForceMakeAntag(ICommonSession player, Entity<AntagSelectionComponent> rule, AntagSpecifierPrototype proto)
    {
        PreSelectSession(rule, proto, player);
        if (!TryInitializeAntag(rule, proto, player, force: true))
            Log.Error($"Could not make {player.Name} into {proto.ID} for {ToPrettyString(rule)}, they have no body and the rule gives none.");
    }

    /// <summary>
    /// Tries to find a valid gamerule which matches a specific prototype and component.
    /// Note that this is private because you generally should not be forcing a gamerule and this code is evil.
    /// I'm not touching it any more than I have to.
    /// </summary>
    public abstract Entity<AntagSelectionComponent>? ForceGetGameRuleEnt<T>(string id) where T : Component;

    /// <summary>
    /// Assigns components to an entity based on a <see cref="AntagSpecifierPrototype"/>
    /// </summary>
    /// <param name="entity">The entity to give the components.</param>
    /// <param name="antag">The prototype to apply the components from.</param>
    [PublicAPI]
    public void AssignAntagComponents(EntityUid entity, ProtoId<AntagSpecifierPrototype> antag)
    {
        // The following is where we apply components, equipment, and other changes to our antagonist entity.
        if (!ProtoMan.Resolve(antag, out var antagPrototype))
            return;

        AssignAntagComponents(entity, antagPrototype);
    }

    /// <inheritdoc cref="AssignAntagComponents(EntityUid,ProtoId{AntagSpecifierPrototype})"/>
    [PublicAPI]
    public void AssignAntagComponents(EntityUid entity, AntagSpecifierPrototype antag)
    {
        EntityManager.AddComponents(entity, antag.Components);
    }
}
