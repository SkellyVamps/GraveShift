// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared.Administration.Logs;
using Content.Shared.Antag.Components;
using Content.Shared.Clothing;
using Content.Shared.Database;
using Content.Shared.Follower;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.Ghost.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Random.Helpers;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;
using static Content.Shared.Antag.Components.AntagSelectionTime;

namespace Content.Shared.Antag;

/// <summary>
/// Turns players into antags.
/// When the round starts, all active game rules select players for antagonist.
/// When a game rule is started, all selected players are given their antagonist status (including entities and components)
/// If selection was not done before the game rule has been started, it will happen during that step.
/// Antag entities spawned by this system are always prioritized over the player's current entity.
/// </summary>
/// <remarks>
/// I leave this remark here as a reminder of two things:
/// Never initialize entities while they're still in nullspace, I had to refactor this system to fix that.
/// Do not touch the spawning logic unless you understand how spawning works in engine to ensure the above.
/// Never do a patchwork refactor for a bad system, I had to refactor this system twice because of that mistake.
/// I hope this system is now readable and significantly less buggy thanks to my efforts.
/// I could do more, but I've been soaped enough. Now it's your turn to fix it.
/// </remarks>
public abstract partial class AntagSelectionSystem : GameRuleSystem<AntagSelectionComponent>
{
    [Dependency] protected ISharedPlayerManager PlayerManager = default!;
    [Dependency] protected ISharedAdminLogManager AdminLogger = default!;
    [Dependency] private ArrivalsSystem _arrivals = default!;
    [Dependency] protected EntityWhitelistSystem Whitelist = default!;
    [Dependency] private InventorySystem _inventory = default!; // GraveShift
    [Dependency] protected FollowerSystem Follower = default!;
    [Dependency] protected LoadoutSystem Loadout = default!;
    [Dependency] protected SharedAudioSystem Audio = default!;
    [Dependency] protected SharedJobSystem Jobs = default!;
    [Dependency] protected SharedMindSystem Mind = default!;
    [Dependency] protected SharedRoleSystem Role = default!;
    [Dependency] protected SharedTransformSystem XForm = default!;

    // arbitrary random number to give late joining some mild interest.
    public const float LateJoinRandomChance = 0.5f;

    /// <summary>
    /// List of game rules and antags that are assigned during <see cref="RulePlayerSpawningEvent"/>
    /// Should only ever include game rules with <see cref="AntagSelectionComponent.SelectionTime"/> of <see cref="AntagSelectionTime.PrePlayerSpawn"/>
    /// </summary>
    private List<AntagRule>? _preSpawnRules;

    /// <summary>
    /// List of game rules and antags that are assigned during <see cref="RulePlayerJobsAssignedEvent"/>
    /// Includes both game rules with <see cref="AntagSelectionComponent.SelectionTime"/> of <see cref="AntagSelectionTime.JobsAssigned"/>
    /// and active game rules with <see cref="AntagSelectionComponent.SelectionTime"/> of <see cref="AntagSelectionTime.RuleStarted"/>
    /// </summary>
    private List<AntagRule>? _postSpawnRules;

    /// <summary>
    /// A list of players which were selected by a game rule for a specific antag during <see cref="RulePlayerSpawningEvent"/>
    /// but were not spawned during that step, and now must be spawned during <see cref="RulePlayerJobsAssignedEvent"/>.
    /// This is also used to check for errors during <see cref="GameRuleStartedEvent"/> to see if any players were assigned
    /// </summary>
    private List<(Entity<AntagSelectionComponent> gameRule, AntagSpecifierPrototype antag, ICommonSession player)> _delayedAntags = [];

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        Log.Level = LogLevel.Debug;

        // In order of how these occur.
        SubscribeLocalEvent<RulePlayerSpawningEvent>(OnPlayerSpawning);
        SubscribeLocalEvent<RulePlayerJobsAssignedEvent>(OnJobsAssigned);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnSpawnComplete);
    }

    protected override void Started(Entity<AntagSelectionComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)
    {
        base.Started(rule, ref args);

        // If we're not in round, don't spawn or assign antags. Those will be handled by RulePlayerSpawning, and RulePlayerJobs
        if (GameTicker.RunLevel != GameRunLevel.InRound)
            return;

        if (rule.Comp1.AssignmentHandled)
            return;

        // GraveShift: another system can end the rule while it starts
        if (rule.Comp2.Deleted)
            return;

        // Antags haven't been selected so we need to select them! Only if we select when the game rule starts though!
        if (rule.Comp1.PreSelectionsComplete)
        {
            AssignPreSelectedSessions(rule);
            // GraveShift: slots that nobody was chosen for when the round started are offered to the crew now
            if (rule.Comp1.PickCrewMidround)
                AssignAntags(rule);
            return;
        }

        // If pre-selections haven't completed, then we need to select and assign antags.
        // GraveShift: PickCrewMidround
        if (rule.Comp1.SelectionTime == RuleStarted || rule.Comp1.PickCrewMidround) // Only pre-select antags if we pre-select on rule start
            AssignAntags(rule);
        else // Otherwise, we only spawn the ghost roles!
            SpawnGhostRoles(rule, GetInRoundPlayerCount());
    }

    private void OnSpawnComplete(PlayerSpawnCompleteEvent args)
    {
        if (!args.LateJoin)
            return;

        TryMakeLateJoinAntag(args.Player);
    }

    // This is called when the round starts, before jobs are selected
    private void OnPlayerSpawning(RulePlayerSpawningEvent args)
    {
        var pool = args.PlayerPool;

        // Get all GameRules and store all antags from them in two lists, one we query now and another we query later!
        _preSpawnRules = [];
        _postSpawnRules = [];
        _delayedAntags.Clear(); // GraveShift
        var rulesQuery = QueryAllRules();
        while (rulesQuery.MoveNext(out var uid, out var antag, out var rule))
        {
            // GraveShift: a forced rule hands out its antags itself
            if (antag.AssignmentHandled)
                continue;

            // Add it to the list of pre selections, which also marks it as complete.
            // This is the best query to do it in, and we're not returning early so might as well do it here.
            AddGameRuleDefinitions((uid, antag), pool.Count, ref _preSpawnRules, ref _postSpawnRules, GameTicker.IsGameRuleActive((uid, rule)));
        }

        // Pick a random player session and then try to assign the currently available antags from it!
        // This means each player has the same chance at rolling antag, with minimal alterations to the odds by number of antags selected.
        // GraveShift: the draw itself is in DrawPlayers
        var joined = new List<ICommonSession>();
        var preSpawnRules = _preSpawnRules;
        DrawPlayers(pool, preSpawnRules, (session, fallback) =>
        {
            if (!PreAssignAntag(session, preSpawnRules, fallback, out var spawned))
                return false;

            if (spawned)
                joined.Add(session);
            return true;
        });

        // Antag distributed so we remove the session.
        foreach (var session in joined)
        {
            args.PlayerPool.Remove(session);
            GameTicker.PlayerJoinGame(session);
        }

        // GraveShift: slots for ordinary crew that are still open are drawn again once everyone has a job, or when a
        // delayed rule starts.
        for (var i = _preSpawnRules.Count - 1; i >= 0; i--)
        {
            var open = _preSpawnRules[i];
            if (!open.GameRule.Comp.PickCrewMidround || !open.Definition.PickPlayer)
                continue;

            _preSpawnRules.RemoveAt(i);
            if (open.Active)
                _postSpawnRules.Insert(0, open);
        }

        // Make ghost role spawners for any remaining rules!
        SpawnGhostRoles(_preSpawnRules);
        _preSpawnRules = null; // Clear the list, we don't want it anymore
    }

    private void OnJobsAssigned(RulePlayerJobsAssignedEvent args)
    {
        if (_postSpawnRules == null)
        {
            Log.Error($"Error! _postSpawnRules was null when {nameof(RulePlayerJobsAssignedEvent)} was run, this should have been initialized and populated before jobs were assigned.");
            return;
        }

        // Pick a random player session and then try to assign the currently available antags from it!
        // This means each player has the same chance at rolling antag, with minimal alterations to the odds by number of antags selected.
        // GraveShift: the draw itself is in DrawPlayers
        var postSpawnRules = _postSpawnRules;
        DrawPlayers(args.Players, postSpawnRules, (session, fallback) => AssignAntag(session, postSpawnRules, fallback));

        // Make ghost role spawners for any remaining rules!
        SpawnGhostRoles(_postSpawnRules);
        _postSpawnRules = null; // Clear the list since it's been used up!

        foreach (var antag in _delayedAntags)
        {
            if (TryInitializeAntag(antag.gameRule, antag.antag, antag.player))
                continue;

            // GraveShift: not an error, the player can have got no job or one that rules this antag out. The slot becomes a ghost role.
            Log.Info($"Gamerule {ToPrettyString(antag.gameRule)} failed to spawn {antag.player.Name} as antag {antag.antag.ID} after spawning.");
            SpawnGhostRole(antag.gameRule, antag.antag);
        }

        _delayedAntags.Clear();
    }

    private void AddGameRuleDefinitions(Entity<AntagSelectionComponent> gameRule,
        int playerCount,
        ref List<AntagRule> preSpawnRoles,
        ref List<AntagRule> postSpawnRoles,
        bool active)
    {
        // GraveShift: PreSelectionsComplete is only set where slots are really handed out below. A rule that has not started
        // yet and selects when it starts would otherwise start later and give its antags to nobody.
        switch (gameRule.Comp.SelectionTime)
        {
            case PrePlayerSpawn:
                AddGameRuleDefinitions(gameRule, playerCount, ref preSpawnRoles, active);
                break;
            case JobsAssigned:
                AddGameRuleDefinitions(gameRule, playerCount, ref postSpawnRoles, active);
                break;
            case RuleStarted:
                if (active) // Only if the game rule is active to we preselect, since the event for activation already ran and was skipped.
                    AddGameRuleDefinitions(gameRule, playerCount, ref postSpawnRoles, active);
                break;
            case Never:
                if (active) // GraveShift: a rule that has not started yet makes its ghost roles when it starts
                    SpawnGhostRoles(gameRule, playerCount, true);
                break;
        }
    }

    private void AddGameRuleDefinitions(Entity<AntagSelectionComponent> gameRule,
        int playerCount,
        ref List<AntagRule> roles,
        bool active)
    {
        // GraveShift: uses GetAntags, which leaves out empty slots
        foreach (var antag in GetAntags(gameRule, playerCount))
        {
            roles.Add((gameRule, antag.Definition, active, antag.Count));
        }

        gameRule.Comp.PreSelectionsComplete = true;
    }

    private List<AntagCount> GetAntags(Entity<AntagSelectionComponent> gameRule,
        int playerCount)
    {
        var runningCount = 0;
        var antags = new List<AntagCount>(gameRule.Comp.Antags.Length);

        // We assume that antag definitions are prioritized by order, and take up slots that other roles may take.
        // I.E for Nukies, it selects 1 commander which takes up 10 players, then one corpsman which takes up another 10, then we select X nukies based on the remaining player count.
        // This is how the system worked when I got here, and I decided not to change it to avoid fucking with team antag balance
        foreach (var antag in gameRule.Comp.Antags)
        {
            if (!ProtoMan.Resolve(antag.Proto, out var definition))
                continue;

            // We do it this way in case our resolve fails.
            var count = GetTargetAntagCount(antag, playerCount, ref runningCount);
            if (count > 0) // GraveShift
                antags.Add((definition, count));
        }

        return antags;
    }

    private Dictionary<ICommonSession, float> GetWeightedPlayerPool(IEnumerable<ICommonSession> players)
    {
        var dict = new Dictionary<ICommonSession, float>();
        foreach (var player in players)
        {
            dict.Add(player, GetWeight(player));
        }

        return dict;
    }

    /// <summary>
    /// GraveShift: how likely a player is to be drawn compared to the others.
    /// </summary>
    protected virtual float GetWeight(ICommonSession player)
    {
        return 1f;
    }

    /// <summary>
    /// GraveShift: called when a player who was drawn, or who joined late, becomes an antag.
    /// Not called for ghost roles and forced antags.
    /// </summary>
    protected virtual void OnPlayerChosen(ICommonSession player)
    {
    }

    /// <summary>
    /// GraveShift: draws players one after another by weight and offers each of them the open slots.
    /// Everyone is first offered the antags they prefer. Those who got none are then offered the antags
    /// their preferences are a fallback for.
    /// </summary>
    /// <param name="players">The players to draw from.</param>
    /// <param name="antags">The open slots. Only players who want one of them are drawn, since looking up a weight is slow.</param>
    /// <param name="assign">Gives the player a slot, by fallback roles if the second argument is true. Returns whether they got one.</param>
    private void DrawPlayers(IEnumerable<ICommonSession> players, List<AntagRule> antags, Func<ICommonSession, bool, bool> assign)
    {
        var roles = antags.SelectMany(antag => antag.Definition.PrefRoles.Concat(antag.Definition.FallbackRoles)).ToList();
        if (roles.Count == 0)
            return;

        var left = GetWeightedPlayerPool(players.Where(player => TryGetValidAntagPreferences(player, roles)));
        foreach (var fallback in new[] { false, true })
        {
            var pool = new Dictionary<ICommonSession, float>(left);
            while (RobustRandom.TryPickAndTake(pool, out var session))
            {
                if (assign(session, fallback))
                    left.Remove(session);
            }
        }
    }

    /// <summary>
    /// GraveShift: offers all slots of a started game rule which nobody has been chosen for to the crew,
    /// and makes ghost roles for the ones nobody takes.
    /// </summary>
    private void AssignAntags(Entity<AntagSelectionComponent> gameRule)
    {
        var antags = new List<AntagRule>();
        foreach (var antag in GetAntags(gameRule, GetInRoundPlayerCount()))
        {
            var chosen = gameRule.Comp.PreSelectedSessions.TryGetValue(antag.Definition, out var set) ? set.Count : 0;
            if (antag.Count > chosen)
                antags.Add((gameRule, antag.Definition, true, antag.Count - chosen));
        }

        DrawPlayers(GetActivePlayers(), antags, (session, fallback) => AssignAntag(session, antags, fallback));

        // We didn't assign all antags, so we try and make ghost roles for the remaining antags!
        SpawnGhostRoles(antags);
        gameRule.Comp.PreSelectionsComplete = true;
        gameRule.Comp.AssignmentHandled = true;
    }

    /// <summary>
    /// GraveShift: finds the first open slot a player can take, in the order the antags are listed.
    /// Official has this loop three times and walks through the list backwards.
    /// </summary>
    /// <param name="fallback">Look at <see cref="AntagSpecifierPrototype.FallbackRoles"/> rather than the preferred roles.</param>
    private bool TryFindSlot(ICommonSession player, List<AntagRule> antags, bool fallback, out int slot)
    {
        slot = 0;

        // If this session cannot be an antag, then get the next session!
        if (!TryGetValidAntagPreferences(player, out var prefs))
            return false;

        for (; slot < antags.Count; slot++)
        {
            var antag = antags[slot];

            // Skip definitions that don't want a player assigned to them.
            if (!antag.Definition.PickPlayer)
            {
                DebugTools.Assert(antag.Definition.SpawnerPrototype != null,
                    $"Antag prototype {antag.Definition.ID} was set to not pre-select, but it also had no ghost spawner to spawn.");
                continue;
            }

            if (!PrefsContain(prefs, fallback ? antag.Definition.FallbackRoles : antag.Definition.PrefRoles))
                continue;

            // We break it up like this to not log the server trying to make sessions without valid antag prefs into antags.
            if (CanBeAntag(player, antag, false))
                return true;
        }

        return false;
    }

    /// <summary>
    /// GraveShift: reduces the open places of a slot by one, and removes the slot when it is full.
    /// </summary>
    private static void TakeSlot(List<AntagRule> antags, int slot)
    {
        var antag = antags[slot];
        antag.Count--;
        if (antag.Count == 0)
            antags.RemoveAt(slot);
        else
            antags[slot] = antag;
    }

    /// <summary>
    /// Selects and assigns antags from a list, this is called before the game has started.
    /// Is private because it has it should only ever be run in very specific scenarios.
    /// </summary>
    /// <param name="spawned">Whether the player is already in the round as their antag and must not get a job.</param>
    /// <returns>True if the player was chosen for an antag.</returns>
    private bool PreAssignAntag(ICommonSession player, List<AntagRule> antags, bool fallback, out bool spawned)
    {
        spawned = false;
        if (!TryFindSlot(player, antags, fallback, out var slot))
            return false;

        var antag = antags[slot];

        // Try to assign them an entity if the game rule allows it. Otherwise it initializes them once it starts.
        EntityUid? antagEnt = null;
        if (antag.Active
            && !TryGetAntagEntity(antag.GameRule, antag.Definition, player, out antagEnt)
            && !antag.GameRule.Comp.PickCrewMidround)
        {
            // GraveShift: these antags are not crew, so the player must not become one in their crew body later.
            // The rule has no place for anybody, so it gets no ghost roles either.
            Log.Error($"Game rule {ToPrettyString(antag.GameRule)} has no place for antag {antag.Definition.ID}, nobody can be made into one.");
            antags.RemoveAt(slot);
            return false;
        }

        // Pre-select the session then deprecate the selection count.
        PreSelectSession(antag.GameRule, antag.Definition, player);
        TakeSlot(antags, slot);

        if (!antag.Active)
            return true;

        if (antagEnt != null)
        {
            InitializeAntag(antag.GameRule, antag.Definition, antagEnt.Value, player);
            OnPlayerChosen(player);
            spawned = true;
            return true;
        }

        // If we didn't assign an antag, try again after the player has spawned.
        _delayedAntags.Add((antag.GameRule, antag.Definition, player));
        return true;
    }

    /// <summary>
    /// Selects and assigns antags from a list, for players who are in the round.
    /// Is private because it has it should only ever be run in very specific scenarios.
    /// </summary>
    /// <returns>True if the player was chosen for an antag.</returns>
    private bool AssignAntag(ICommonSession player, List<AntagRule> antags, bool fallback)
    {
        if (!TryFindSlot(player, antags, fallback, out var slot))
            return false;

        var antag = antags[slot];

        // The game rule initializes them once it starts.
        if (!antag.Active)
        {
            PreSelectSession(antag.GameRule, antag.Definition, player);
            TakeSlot(antags, slot);
            return true;
        }

        // Try to get a valid antag entity.
        if (!TryGetAntagEntity(antag.GameRule, antag.Definition, player, out var antagEnt))
            return false; // Something has gone horribly wrong if this happens, check your error log!

        // Pre-select the session, then initialize the antag!
        PreSelectSession(antag.GameRule, antag.Definition, player);
        InitializeAntag(antag.GameRule, antag.Definition, antagEnt.Value, player);
        OnPlayerChosen(player);
        TakeSlot(antags, slot);
        return true;
    }

    /// <summary>
    /// Checks all preferences from a session to see if they match any of the valid roles from a list of roles available.
    /// </summary>
    /// <param name="prefs">Antag preferences, this list *should* be prefiltered for bans hence private method</param>
    /// <param name="roles">List of roles we are searching for.</param>
    /// <returns>True if any preferences match roles available.</returns>
    private bool PrefsContain(List<ProtoId<AntagPrototype>> prefs, List<ProtoId<AntagPrototype>> roles)
    {
        foreach (var role in roles)
        {
            if (prefs.Contains(role))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Marks a player as being chosen by a game rule for antag.
    /// This happens before the antag initializes.
    /// A player will only be removed from pre-selection if they fail to initialize as antag later. Which will be logged.
    /// </summary>
    /// <param name="gameRule">Game rule which has chosen this player for antag.</param>
    /// <param name="protoId">Antag prototype this player will become.</param>
    /// <param name="player">Player.</param>
    protected void PreSelectSession(Entity<AntagSelectionComponent> gameRule, ProtoId<AntagSpecifierPrototype> protoId, ICommonSession player)
    {
        if (!gameRule.Comp.PreSelectedSessions.TryGetValue(protoId, out var set))
            gameRule.Comp.PreSelectedSessions.Add(protoId, set = new HashSet<ICommonSession>());

        // Element already exists, don't need to log it twice, this typically happens when a pre-selected antag is initialized!
        if (!set.Add(player))
            return;

        Log.Debug($"Pre-selected {player.Name} as antagonist: {ToPrettyString(gameRule)}, {protoId}");
        AdminLogger.Add(LogType.AntagSelection, $"Pre-selected {player.Name} as antagonist: {ToPrettyString(gameRule)}, {protoId}");
    }

    /// <summary>
    /// Removes a player from pre-selection, this can occur naturally due to a player disconnecting or dying, or due to errors.
    /// This should only be called if a player cannot become antag, don't call this if a player becomes antag, we want that cached still.
    /// </summary>
    /// <param name="gameRule">Game rule which had chosen this player for antag, but failed to make them an antag.</param>
    /// <param name="protoId">Antag prototype this player didn't become.</param>
    /// <param name="player">Player.</param>
    private void DeSelectSession(Entity<AntagSelectionComponent> gameRule,
        ProtoId<AntagSpecifierPrototype> protoId,
        ICommonSession player)
    {
        if (!gameRule.Comp.PreSelectedSessions.TryGetValue(protoId, out var set))
        {
            Log.Error($"Attempted to remove {player.Name} from antag pre-selection, but the rule {protoId} hasn't been pre-selected!");
            return;
        }

        DeSelectSession(gameRule, protoId, player, set);
    }

    private void DeSelectSession(Entity<AntagSelectionComponent> gameRule,
        ProtoId<AntagSpecifierPrototype> protoId,
        ICommonSession player,
        HashSet<ICommonSession> set)
    {
        if (!set.Remove(player))
        {
            Log.Error($"Attempted to remove {player.Name} from antag pre-selection, but they weren't pre-selected in the first place!");
            return;
        }

        // Not an error because player could've disconnected or died or something.
        Log.Debug($"De-selected {player.Name} as antagonist: {ToPrettyString(gameRule)}, {protoId}");
        AdminLogger.Add(LogType.AntagSelection, $"De-selected {player.Name} as antagonist: {ToPrettyString(gameRule)}, {protoId}");
    }

    /// <summary>
    /// Attempts to initialize a valid antag entity for a player.
    /// Will de-select the player if they fail to initialize.
    /// </summary>
    /// <param name="gameRule">Game rule which is trying to create an antag right now!</param>
    /// <param name="prototype">Antag prototype the player is becoming.</param>
    /// <param name="player">Player.</param>
    /// <param name="force">GraveShift: make them the antag whatever they are now, and do not count it as being drawn.</param>
    /// <returns>True if the player initialized as the selected antag.</returns>
    private bool TryInitializeAntag(Entity<AntagSelectionComponent> gameRule,
        AntagSpecifierPrototype prototype,
        ICommonSession player,
        bool force = false)
    {
        // Re-check entity validity now that the player has spawned.
        // Pre-selection bypasses the blacklist (AttachedEntity was null at that time),
        // so we must verify here before applying antag components.
        // GraveShift: checked before the body is stripped and moved, and only for a body the player keeps.
        var invalid = !force && TryGetLivingBody(player, out _) && !IsEntityValid(player, prototype);

        // Get a valid entity to initialize
        if (invalid || !TryGetAntagEntity(gameRule, prototype, player, out var antagEnt))
        {
            DeSelectSession(gameRule, prototype, player);
            return false;
        }

        InitializeAntag(gameRule, prototype, antagEnt.Value, player);
        if (!force)
            OnPlayerChosen(player);
        return true;
    }

    /// <summary>
    /// GraveShift: gets the body of a player who is in the round and not a ghost.
    /// </summary>
    private bool TryGetLivingBody(ICommonSession player, [NotNullWhen(true)] out EntityUid? body)
    {
        body = player.AttachedEntity;
        return body != null && !HasComp<GhostComponent>(body);
    }

    private bool TryGetAntagEntity(Entity<AntagSelectionComponent> gameRule,
        AntagSpecifierPrototype prototype,
        ICommonSession player,
        [NotNullWhen(true)]out EntityUid? antagEnt)
    {
        antagEnt = GetAntagEntity(gameRule, prototype, player);
        return antagEnt != null;
    }

    /// <summary>
    /// Attempts to get an entity to assign antag to for a session.
    /// GraveShift: a player who is in the round keeps their body, which is moved to the game rule's place if it has one.
    /// Anyone else gets the entity that the associated <see cref="gameRule"/> wants to spawn, if it has a place and an entity.
    /// Private because it can create an entity, and it needs to be called with <see cref="InitializeAntag"/>
    /// </summary>
    /// <param name="gameRule">Associated game rule entity for our antag</param>
    /// <param name="prototype">Antag prototype we are trying to create</param>
    /// <param name="player">Player session we are making into an antag</param>
    /// <returns>Entity of the antagonist, or null if the player has to spawn first</returns>
    private EntityUid? GetAntagEntity(Entity<AntagSelectionComponent> gameRule,
        AntagSpecifierPrototype prototype,
        ICommonSession player)
    {
        var hasPosition = TryGetValidSpawnPosition(gameRule, prototype, out var coordinates, player);

        if (TryGetLivingBody(player, out var body))
        {
            // Goobstation: their old gear stays where they were
            if (prototype.UnequipOldGear && _inventory.TryGetSlots(body.Value, out var slots))
            {
                foreach (var slot in slots)
                {
                    _inventory.TryUnequip(body.Value, slot.Name, true, true);
                }
            }

            if (hasPosition)
                XForm.SetMapCoordinates((body.Value, Transform(body.Value)), coordinates!.Value);
            return body;
        }

        // We need a position to spawn a new entity so we can't spawn a new entity without a proper position.
        // Doesn't throw an error since for some antags this is intended behavior.
        if (hasPosition && TrySpawnAntagonist(gameRule, prototype, player, coordinates!.Value, out var entity))
            return entity;

        return null;
    }

    /// <summary>
    /// Attempts to create a new antagonist entity at the specified coordinates and attach a player session to it.
    /// If it cannot spawn an antagonist entity, it does nothing.
    /// </summary>
    protected bool TrySpawnAntagonist(Entity<AntagSelectionComponent> gameRule,
        AntagSpecifierPrototype prototype,
        ICommonSession player,
        MapCoordinates coordinates,
        [NotNullWhen(true)]out EntityUid? uid)
    {
        var ev = new AntagSelectEntityEvent(gameRule, prototype, coordinates, player);
        RaiseLocalEvent(gameRule, ref ev, true);

        uid = ev.Entity;
        return ev.Handled;
    }

    /// <summary>
    /// Assigns antag roles to sessions selected for it.
    /// </summary>
    private void AssignPreSelectedSessions(Entity<AntagSelectionComponent> gameRule)
    {
        foreach (var (proto, set) in gameRule.Comp.PreSelectedSessions.ToArray()) // GraveShift: copied, the loop changes it
        {
            // How did we even get here?
            if (!ProtoMan.Resolve(proto, out var def))
                continue;

            foreach (var session in set.ToArray())
            {
                // GraveShift: an admin made them the antag before the rule started. They keep their slot.
                if (IsInitializedAntag(gameRule, proto, session))
                    continue;

                AdminLogger.Add(LogType.AntagSelection, $"Start trying to make {session} become the antagonist: {ToPrettyString(gameRule)}, {proto}");

                if (!IsSessionValid(session, gameRule, def))
                {
                    DeSelectSession(gameRule, proto, session, set);
                }
                else if (TryInitializeAntag(gameRule, def, session))
                {
                    continue;
                }

                // GraveShift: also when they could not be initialized. The crew is asked first if the rule picks crew.
                if (!gameRule.Comp.PickCrewMidround)
                    SpawnGhostRole(gameRule, def);
            }
        }

        gameRule.Comp.AssignmentHandled = true;
    }

    /// <summary>
    /// GraveShift: whether the player has already been made into this antag by this rule, also if they have another mind now.
    /// </summary>
    private bool IsInitializedAntag(Entity<AntagSelectionComponent> gameRule, ProtoId<AntagSpecifierPrototype> proto, ICommonSession player)
    {
        return gameRule.Comp.AssignedMinds.TryGetValue(proto, out var minds)
            && minds.Any(mind => TryComp<MindComponent>(mind.uid, out var comp) && comp.OriginalOwnerUserId == player.UserId);
    }

    /// <summary>
    /// Raises an event to the gamerule to check all valid possible spawning points for this rule.
    /// Returns a random spawnpoint from a list of valid spawnpoints, or null if there weren't any.
    /// </summary>
    private bool TryGetValidSpawnPosition(Entity<AntagSelectionComponent> ent, AntagSpecifierPrototype antag, [NotNullWhen(true)] out MapCoordinates? coordinates, ICommonSession? session = null)
    {
        coordinates = GetValidSpawnPosition(ent, antag, session);
        return coordinates != null;
    }

    /// <summary>
    /// Raises an event to the gamerule to check all valid possible spawning points for this rule.
    /// Returns a random spawnpoint from a list of valid spawnpoints, or null if there weren't any.
    /// </summary>
    private MapCoordinates? GetValidSpawnPosition(Entity<AntagSelectionComponent> ent, AntagSpecifierPrototype antag, ICommonSession? session = null)
    {
        var getPosEv = new AntagSelectLocationEvent(ent, antag, session);
        RaiseLocalEvent(ent, ref getPosEv, true);

        if (!getPosEv.Handled)
            return null;

        return RobustRandom.Pick(getPosEv.Coordinates);
    }

    /// <summary>
    /// Initializes the antagonist status on the specified entity.
    /// Adds the needed components, loadouts, items, attaches the player and fires off an event.
    /// </summary>
    protected void InitializeAntag(Entity<AntagSelectionComponent> gameRule, AntagSpecifierPrototype prototype, EntityUid antag, ICommonSession player)
    {
        // Make sure player was properly pre-selected.
        DebugTools.Assert(gameRule.Comp.PreSelectedSessions.TryGetValue(prototype.ID, out var value) && value.Contains(player),
            $"Game rule {ToPrettyString(gameRule)}, failed to pre-assign {player.Name} to antag {prototype.ID}");

        // The following is where we apply components, equipment, and other changes to our antagonist entity.
        AssignAntagComponents(antag, prototype);

        // Equip the entity's RoleLoadout and LoadoutGroup
        List<ProtoId<StartingGearPrototype>> gear = new();
        if (prototype.StartingGear is not null)
            gear.Add(prototype.StartingGear.Value);

        Loadout.Equip(antag, gear, prototype.RoleLoadout);

        // Ensure that we have the right mind for our entity.
        if (!Mind.TryGetMind(player, out var mind, out var mindComp) || mindComp.OwnedEntity != antag)
            mind = Mind.CreateMind(player.UserId, Name(antag));

        Mind.TransferTo(mind, antag, ghostCheckOverride: true);
        Role.MindAddRoles(mind, prototype.MindRoles, silent: true);
        AssignMind(gameRule, prototype, mind, antag);

        Log.Debug($"Assigned {ToPrettyString(antag):target}, mind {ToPrettyString(mind):target} as antagonist: {ToPrettyString(gameRule):user}");
        AdminLogger.Add(LogType.AntagSelection, $"Assigned {ToPrettyString(antag):target}, mind {ToPrettyString(mind):target} as antagonist: {ToPrettyString(gameRule):user}");

        SendBriefing(player, prototype.Briefing);

        var afterEv = new AfterAntagEntitySelectedEvent(player, antag, gameRule, prototype);
        RaiseLocalEvent(gameRule, ref afterEv, true);
    }

    protected void AssignMind(Entity<AntagSelectionComponent> gameRule, ProtoId<AntagSpecifierPrototype> proto, EntityUid mind, EntityUid antag)
    {
        if (gameRule.Comp.AssignedMinds.TryGetValue(proto, out var minds))
        {
            minds.Add((mind, Name(antag)));
        }
        else
        {
            var hashset = new HashSet<(EntityUid, string)>();
            hashset.Add((mind, Name(antag)));
            gameRule.Comp.AssignedMinds.Add(proto, hashset);
        }
    }
}

/// <summary>
/// Event raised on a game rule entity in order to determine what the antagonist entity will be.
/// Only raised if the selected player's current entity is invalid.
/// </summary>
[ByRefEvent]
public record struct AntagSelectEntityEvent(Entity<AntagSelectionComponent> GameRule, AntagSpecifierPrototype Antag, MapCoordinates Coords, ICommonSession? Session)
{
    public readonly ICommonSession? Session = Session;

    /// list of antag role prototypes associated with a entity. used by the <see cref="AntagMultipleRoleSpawnerComponent"/>
    public readonly AntagSpecifierPrototype Antag = Antag;

    public readonly MapCoordinates Coords = Coords;

    public bool Handled => Entity != null;

    public EntityUid? Entity;
}

/// <summary>
/// Event raised on a game rule entity to determine the location for the antagonist.
/// Methods responding to this event should not be making any changed as future methods can fail causing an antag to not spawn.
/// </summary>
[ByRefEvent]
public record struct AntagSelectLocationEvent(Entity<AntagSelectionComponent> GameRule, AntagSpecifierPrototype Antag, ICommonSession? Session = null)
{
    public readonly ICommonSession? Session = Session;

    public bool Handled => Coordinates.Any();

    // the entity of the antagonist
    public AntagSpecifierPrototype Antag = Antag;

    public List<MapCoordinates> Coordinates = new();
}

/// <summary>
/// Event raised on a game ruleR entity after the setup logic for an antag is complete.
/// Used for applying additional more complex setup logic.
/// </summary>
[ByRefEvent]
public readonly record struct AfterAntagEntitySelectedEvent(ICommonSession? Session, EntityUid EntityUid, Entity<AntagSelectionComponent> GameRule, AntagSpecifierPrototype Def);

/// <summary>
/// A given antag definition provided by a game rule.
/// This struct is created to store data for ticketing multiple antags out at once, typically for multiple gamerules, and then is destroyed when <see cref="Count"/> reaches 0.
/// </summary>
/// <param name="GameRule">The game rule which has the specified antag.</param>
/// <param name="Definition">The specified antag.</param>
/// <param name="Active">Whether or not this game rule is currently active, cached to avoid needless HasComps.</param>
/// <param name="Count">The number of specified antags left to ticket. This value does change as antags are assigned.</param>
public record struct AntagRule(Entity<AntagSelectionComponent> GameRule, AntagSpecifierPrototype Definition, bool Active, int Count)
{
    public static implicit operator AntagRule((Entity<AntagSelectionComponent> GameRule, AntagSpecifierPrototype Defintion, bool active) quad)
    {
        return new AntagRule(quad.GameRule, quad.Defintion, quad.active, 1);
    }

    public static implicit operator AntagRule((Entity<AntagSelectionComponent> GameRule, AntagSpecifierPrototype Defintion, bool active, int Count) quad)
    {
        return new AntagRule(quad.GameRule, quad.Defintion, quad.active, quad.Count);
    }
}

/// <summary>
/// A simple struct that stores an antag definition and the number of remaining slots available.
/// Typically, is paired with a <see cref="Entity{AntagSelectionComponent}"/> or else it's worthless.
/// </summary>
/// <param name="Definition">The antag definition we have a count of</param>
/// <param name="Count">The number of slots remaining for this antag</param>
public record struct AntagCount(AntagSpecifierPrototype Definition, int Count)
{
    /// <summary>
    /// Remaining number of slots for this antag.
    /// </summary>
    public int Count = Count;

    public static implicit operator AntagCount(AntagSpecifierPrototype definition)
    {
        return new AntagCount(definition, 1);
    }

    public static implicit operator AntagCount((AntagSpecifierPrototype Defintion, int Count) tuple)
    {
        return new AntagCount(tuple.Defintion, tuple.Count);
    }
}
