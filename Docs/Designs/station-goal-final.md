# Station goals as a once-per-round random event - FINAL design

Feature folder name: `StationGoals`. Repository `/home/user/GraveShift`, branch `claude/practical-ritchie-wt9twk`,
engine RobustToolbox v299.2.1.

Clean-room statement: this design was produced only from the short behaviour description in the task and from
GraveShift's own code (official SS14 + Goob). Nothing from any other project was opened or looked up. All names,
numbers, wording and structure are ours. No new art and no new audio are needed.

Status: design only. Nothing in the repository was edited, nothing was compiled or run. Every path, class, method and
prototype id cited below was opened at HEAD by the reviewer; statements about runtime behaviour come from reading the
code. Items that could not be confirmed by reading are listed in section 7 as things to confirm in play.

This file is self-contained: an implementer needs nothing else. Section 9 lists what changed from the first draft.

---

## 0. Summary

At an unpredictable moment after the first quarter hour of a round, Central Command faxes the station a stamped,
locked "station goal directive" and announces it: one long-term project for this shift, drawn from eleven original
goals the current crew can actually do. The goal arrives through an ordinary station event (`StationGoalDirective`,
`maxOccurrences: 1`), so it can happen at most once per round under every scheduler the fork uses; an optional safety
net starts the same event if no scheduler has picked it inside a configurable window. The game measures the goal with
counters that already exist, shows live progress when the directive is examined, announces completion, pays a credit
reward and prints a verdict in the round-end summary. Admins can send, replace, re-fax or withdraw a goal with one
console command.

---

## 1. Player-facing behaviour

### 1.1 Normal flow

1. The round starts normally. Nothing about goals is shown at round start.
2. Once the round is at least 15 minutes old and at least 5 players are connected, the event schedulers may pick the
   "station goal" event like any other calm event. If none has by a randomly rolled minute between 25 and 45, the
   feature starts the event itself (safety net; can be switched off; only runs in rounds that have an event
   scheduler).
3. When the event runs:
   - One goal is chosen at random (weighted) from the goals possible right now: the job or department it needs has
     at least one living member and the machine or map feature it needs exists. Last round's goal is skipped if
     anything else is possible.
   - Targets are computed from the number of living crew (between a floor and a cap).
   - A paper named "station goal directive" prints at the Captain's fax machine (every fax that receives nuke codes;
     `FaxMachineCaptain` already has `receiveNukeCodes: true`) and at any fax a mapper marked for it. The paper
     carries the Central Command stamp, cannot be edited, and can be copied or re-faxed like any other paper (copies
     stay directives).
   - A Central Command announcement tells everyone in the round the goal's name, a one-sentence summary and which
     fax received the paper.
4. While the goal is open, examining a directive (any copy, at close range) shows a "status strip": one line per
   objective with current and required numbers.
5. When the objective is met, Central Command announces it and the reward is paid into the station's accounts (the
   responsible department's account for single-department goals). Later losses do not undo it.
6. The round-end summary gets a short block: goal name, "met" with the round time or "not met" with the percentage
   reached, and the final numbers.

### 1.2 The directive (paper)

Assembled from locale strings; shape:

```
CENTRAL COMMAND                                   (green letterhead)
Station goal directive 1482 - Test Station - issued 00:31 into the shift
----------------------------------------
Midnight Oil                                      (heading)
<two or three sentences of briefing>

Objectives
 * Unlock 9 further technologies at the research server.

On completion 15000 credits will be released to the Science account.
The strip below updates itself. Examine this directive to read it.
- Central Command, Night Operations Desk
[CentCom stamp]
```

### 1.3 Edge cases

| Situation | What happens |
|---|---|
| No goal is possible (bare test map) | The event still counts as this round's occurrence but stays silent: no paper, no announcement, one info log line. On real stations this cannot happen: "Rainy Day Fund" only needs a station bank account, which every real station has (`BaseStationCargo`). |
| No command fax on the station (the maps `lambda.yml` and `reach.yml` have no `FaxMachineCaptain` today) | Falls back to one random fax on the station; the announcement names it. |
| No fax at all | Announcement still names and summarises the goal and says no fax accepted the directive; the goal is tracked normally; an admin can re-fax later with `stationgoal resend`. |
| Fax unpowered | `FaxSystem.Update` only processes powered faxes; the printout waits in `PrintingQueue` and prints when power returns. |
| Directive lost or destroyed | The goal is unaffected. Copies can be made at any fax; `stationgoal resend` prints a fresh one. |
| Scheduler tries the event again | `EventManagerSystem.CanRun` refuses: the round history already holds one `StationGoalDirective`. |
| A second rule is started anyway (`addgamerule StationGoalDirective`, or any path that skips `CanRun`) | The extra rule finds that a rule already issued this round and stays inert (admin log entry, no second paper, no announcement). |
| Admin sends a goal while one exists | The goal is replaced: old goal entity deleted, new paper faxed, "replaced" announcement. |
| Admin withdraws the goal | Announcement, goal deleted, nothing in the round-end summary. The random event will not fire again this round. |
| Evacuation called and no longer recallable | The event cannot start (`occursDuringRoundEnd: false`). |
| Round ends with the goal open | Round-end block shows "not met" and the progress reached. No reward. |
| Several stations on one map | One goal per round, for one randomly chosen event-eligible station; the announcement goes to everyone in the round. |
| Lavaland absent | Goals that need it are not offered. |
| Old directive from a replaced goal | Its status strip names the goal it reports on (always the newest), so it is never misleading. |
| The goal becomes impossible after it arrives (the only Chef dies, the research server is destroyed) | It stays in force and ends "not met"; progress already counted is kept. Nothing is re-rolled; an admin can replace it. |
| `SecretPlusAdmeme` preset | That preset ignores earliest-start and player minimums (`ignoreTimings: true`), so the goal may arrive very early there; it is still limited to one. |
| Sandbox or any preset with no event scheduler | No goal unless an admin sends one (the safety net requires an active scheduler rule). |

---

## 2. Architecture

Server-only. Nothing is predicted and nothing new is networked: every input (round history, cargo sales, bank,
research, power, round end) lives on the server, and the only client-visible results are a paper, announcements,
examine text and round-end text, all of which replicate through existing systems. No new UI window, no client code,
nothing in `Content.Goobstation.Common` (no core C# calls into the feature). No actions, no DoAfters, no item slots.

Facts about the framework at HEAD that shape the design (verified):

- `GameRuleSystem<T>` and `StationEventSystem<T>` now live in **Content.Shared**
  (`Content.Shared/GameTicking/Rules/GameRuleSystem.cs`, `Content.Shared/StationEvents/Events/StationEventSystem.cs`).
  The base classes already give a subclass `Timing`, `RobustRandom`, `GameTicker` (the shared abstract ticker),
  `AdminLogManager`, `ChatSystem` (`SharedChatSystem`), `Audio`, `Station` and `Sawmill`. Goob server rules subclass
  them from `Content.Goobstation.Server` (example: `Content.Goobstation.Server/StationEvents/Events/JobDistributionErrorRule.cs`).
- Ending a rule means `GameTicker.EndGameRule` removes its `GameRuleComponent`; the entity itself stays. The round
  history (`GameTicker.AllRoundGameRules`, read by `ServerGameTicker.GetRoundGameRules` in
  `Content.Server/GameTicking/ServerGameTicker.RuleHistory.cs`) skips **deleted** entities, so **the rule entity must
  never be deleted mid-round** or the once-per-round count is lost.
- `GameRuleSystem<T>.OnRoundEndTextAppend` enumerates every entity with `T` (ended or not) and calls
  `AppendRoundEndText`; `ActiveTick` runs only for entities with `T` + `ActiveGameRuleComponent` + `GameRuleComponent`.
- `StationEventSystem<T>.Update` starts any added, not-yet-active station event that has no
  `DelayedStartRuleComponent` and ends events whose `StationEventComponent.EndTime` passed (`duration: null` = never).
- A rule must not end itself or log an error while being added or started: `EventSchedulerTest` calls
  `StartGameRule`, then `EnsureComponent<ActiveGameRuleComponent>` and writes `ActivatedAt` on the rule.

Shape:

- The event is a game-rule entity handled by a `StationEventSystem<StationGoalRuleComponent>` subclass. It stays
  active for the rest of the round (it is the thing that ticks the goal), exactly one per round.
- Goals are entity prototypes: a definition component plus condition components that answer by-ref events raised on
  the goal entity. This is the shape of antagonist objectives (`Content.Shared/Objectives/Components/ObjectiveComponent.cs`).
  It keeps per-goal runtime state on an entity admins can inspect, needs no new prototype kind (so no client
  `RegisterIgnore`), and a new goal that reuses an existing condition is YAML plus locale only.

### 2.1 New files

C# - `Content.Goobstation.Server/_GraveShift/StationGoals/`, namespace
`Content.Goobstation.Server._GraveShift.StationGoals` (conditions in `.Conditions`):

| File | Contents |
|---|---|
| `StationGoalRuleComponent.cs` | Game-rule component of the event |
| `StationGoalComponent.cs` | Goal definition + runtime state |
| `StationGoalFaxComponent.cs` | Marker: this fax also receives directives (mapper use) |
| `StationGoalPaperComponent.cs` | Marker: this paper shows the status strip |
| `StationGoalTarget.cs` | `[DataDefinition]` target that scales with crew |
| `StationGoalEvents.cs` | The three by-ref events, progress entry, crew count |
| `StationGoalSystem.cs` | Pick, assign, evaluate, complete, reward, round-end text, crew count |
| `StationGoalSystem.Delivery.cs` | Paper text, fax delivery, announcements, examine |
| `StationGoalSystem.Guarantee.cs` | Safety-net timer |
| `StationGoalRuleSystem.cs` | `StationEventSystem<StationGoalRuleComponent>` |
| `StationGoalCommand.cs` | `stationgoal` admin command |
| `Conditions/StationGoalCounterConditionComponent.cs` + `StationGoalCounterConditionSystem.cs` | Station counters: technologies, cargo bounties, salvage jobs, funds |
| `Conditions/StationGoalItemsSoldConditionComponent.cs` | Items sold through cargo (whitelist / stack types) |
| `Conditions/StationGoalGasSoldConditionComponent.cs` | Moles of listed gases sold in canisters |
| `Conditions/StationGoalSalesConditionSystem.cs` | Handles `EntitySoldEvent` for the two components above |
| `Conditions/StationGoalPowerExportConditionComponent.cs` + `StationGoalPowerExportConditionSystem.cs` | Energy sold by power transmission lasers |
| `Conditions/StationGoalExosuitsConditionComponent.cs` + `StationGoalExosuitsConditionSystem.cs` | New intact exosuits |

C# - `Content.Goobstation.Shared/_GraveShift/StationGoals/StationGoalCVars.cs`
(namespace `Content.Goobstation.Shared._GraveShift.StationGoals`). Every `[CVarDefs]` class in the repository sits in a
Shared or Common assembly (`Content.Goobstation.Shared/MisandryBox/Thunderdome/ThunderdomeCVars.cs` is the
feature-local precedent), so the CVars go there even though they are `CVar.SERVERONLY`.

Data:

| File | Contents |
|---|---|
| `Resources/Prototypes/_GraveShift/GameRules/station_goals.yml` | `StationGoalEventsTable`, `StationGoalDirective` |
| `Resources/Prototypes/_GraveShift/StationGoals/goals.yml` | `BaseStationGoal` + 11 goal prototypes |
| `Resources/Prototypes/_GraveShift/Entities/categories.yml` | `entityCategory` `StationGoals` |
| `Resources/Prototypes/_GraveShift/Entities/Objects/Misc/station_goal_paper.yml` | `PaperStationGoal` |
| `Resources/Prototypes/_GraveShift/Entities/Structures/Machines/station_goal_fax.yml` | `FaxMachineStationGoal` (for mappers) |
| `Resources/Prototypes/_GraveShift/Guidebook/station_goals.yml` | `guideEntry` `StationGoals` |
| `Resources/Locale/en-US/_GraveShift/station-goals.ftl` | All text |
| `Resources/ServerInfo/_GraveShift/Guidebook/Command/StationGoals.xml` | Guidebook page |

Tests - `Content.IntegrationTests/Tests/_GraveShift/StationGoals/`: `StationGoalPrototypeTest.cs`,
`StationGoalRuleTest.cs`, `StationGoalConditionTest.cs`.

Every new file starts with the SPDX header in the form its type needs (`//`, `#`, or an XML comment). These are the
first `_GraveShift` folders in the Goob code modules, in `Resources/Prototypes` and in the integration tests (only
`Resources/Locale/en-US/_GraveShift/` exists today).

### 2.2 Existing files touched (three one-to-three-line edits, each marked "GraveShift")

| File | Change | Why |
|---|---|---|
| `Resources/Prototypes/GameRules/events.yml`, table `BasicCalmEventsTable` | Append after the existing `FestiveEventTable` nested selector: `- !type:NestedSelector # GraveShift - station goal directive` / `tableId: StationGoalEventsTable` | `BasicCalmEventsTable` is nested by `BasicGameRulesTable` and `BasicGameRulesTableNoAntag` (`GameRules/roundstart.yml`), `BasicGameRulesTableLowpop` (`_Goobstation/GameRules/addtional_tables.yml`) and `GameDirectorRulesTable` (`_Goobstation/GameRules/game_director.yml`); `SecretPlusTable` / `SecretPlusTableLowpop` (`_Goobstation/GameRules/secretplus.yml`) nest the basic tables. One line reaches the basic, ramping, Secret+, Survival+, lowpop and game-director schedulers. |
| `Resources/Prototypes/GameRules/roundstart.yml`, table `DynamicGameRulesTable` | Append the same nested selector | The Dynamic preset (`game_presets.yml`, id `Dynamic`) runs `DynamicStationEventScheduler`, a basic scheduler over this table (today only `CargoGiftsTable` and `CalmPestEventsTable`). |
| `Resources/Prototypes/Guidebook/command.yml`, guide entry `Command` | Add `children:` / `- StationGoals # GraveShift` (the entry has no children today; the file has no trailing newline - add one) | Registers the page under Command (`Command` is itself a child in `Guidebook/shiftandcrew.yml`). A guide entry that is nobody's child would show up as a root entry. |

**Do not** add `StationGoalDirective` to the `table:` inside `DynamicRule` (`GameRules/dynamic_rules.yml`): that table
starts rules with `StartGameRule` without `CanRun`, and its `MaxRuleOccurenceCondition` counts through
`GameTicker.GetOccurrences`, which only sees rules that still have a `GameRuleComponent`.

No C# file outside the new folders changes and `fax_machine.yml` is not touched. `EventManagerSystem.CanRun`
(`Content.Server/StationEvents/EventManagerSystem.cs`) already counts occurrences from
`ServerGameTicker.GetRoundGameRules`, the round history.

### 2.3 The event and its table

```yaml
# SPDX-License-Identifier: AGPL-3.0-or-later
# Resources/Prototypes/_GraveShift/GameRules/station_goals.yml

- type: entityTable
  id: StationGoalEventsTable
  table: !type:AllSelector
    children:
    - id: StationGoalDirective

- type: entity
  parent: BaseGameRule            # no start delay (BaseStationEvent adds 10-20 s)
  id: StationGoalDirective
  components:
  - type: StationEvent
    weight: 20                    # StationEventComponent.WeightVeryHigh
    earliestStart: 15
    minimumPlayers: 5
    maxOccurrences: 1             # once per round
    duration: null                # stays active for the round (precedent: DerelictCyborgSyndicateSpawn)
    occursDuringRoundEnd: false
    eventType: Neutral
  - type: GameRule
    chaosScore: 0                 # SecretPlusTest requires a non-null chaos score (precedent: FloorGoblinSpawn)
  - type: StationGoalRule
```

- No `startAnnouncement`: the announcement text depends on the goal, so the system sends it.
- No `chaos:` block: the goal changes none of the Game Director's metrics, so the director treats it as a calm event
  (see 3.1).
- `GameRuleComponent` puts the entity in the `GameRules` category, hidden from the spawn menu.

### 2.4 Components (all server-only, none networked)

```csharp
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(StationGoalRuleSystem), typeof(StationGoalSystem))]
public sealed partial class StationGoalRuleComponent : Component
{
    /// Set by the admin command before the rule starts; null = weighted random pick.
    [DataField] public EntProtoId<StationGoalComponent>? ForcedGoal;

    /// Set by the admin command: issue even when the feature's enabled CVar is off.
    [DataField] public bool AdminSent;

    /// Where the paper goes. Command = marked faxes and nuke-code faxes (with fallback); All = every station fax.
    [DataField] public StationGoalDelivery Delivery = StationGoalDelivery.Command;

    /// False = the announcement only says that a directive arrived.
    [DataField] public bool AnnounceDetails = true;

    /// True once this rule has run its issue step (whether or not a goal could be assigned).
    /// Any other rule that starts later in the round stays inert.
    [DataField] public bool Issued;

    /// The goal entity this rule holds, if any.
    [DataField] public EntityUid? Goal;

    [DataField] public TimeSpan EvaluateInterval = TimeSpan.FromSeconds(10);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextEvaluation;
}

public enum StationGoalDelivery : byte { Command, All }
```

(`AutoGenerateComponentPause` + `TimeOffsetSerializer` + `AutoPausedField` is the pattern of
`Content.Goobstation.Server/StationEvents/SecretPlus/SecretPlusComponent.cs`.)

```csharp
[RegisterComponent, Access(typeof(StationGoalSystem))]
public sealed partial class StationGoalComponent : Component
{
    // ---- definition ----
    [DataField(required: true)] public LocId Name;
    [DataField(required: true)] public LocId Summary;    // one sentence: announcement and round end
    [DataField(required: true)] public LocId Briefing;   // paragraph on the paper
    [DataField] public float Weight = 1f;
    [DataField] public int MinPlayers;
    /// Every listed department needs at least one living member.
    [DataField] public List<ProtoId<DepartmentPrototype>> RequiredDepartments = new();
    /// At least one living crew member must hold any one of these jobs.
    [DataField] public List<ProtoId<JobPrototype>> RequiredJobs = new();
    [DataField] public bool RequiresLavaland;
    /// Credits paid on completion. Null = the reward_credits CVar; 0 = none.
    [DataField] public int? RewardCredits;
    /// Null = split with SharedCargoSystem.CreateAccountDistribution.
    [DataField] public ProtoId<CargoAccountPrototype>? RewardAccount;

    // ---- state, set when the goal is assigned ----
    [DataField] public EntityUid? Station;
    [DataField] public TimeSpan IssuedAt;       // round time
    [DataField] public int CrewAtIssue;
    [DataField] public int Reference;           // four-digit number printed on the paper
    [DataField] public int Credits;             // reward resolved at issue, so paper and payout agree
    [DataField] public bool Completed;
    [DataField] public TimeSpan? CompletedAt;   // round time
    [DataField] public float Progress;          // 0..1, last evaluation
}

[RegisterComponent] public sealed partial class StationGoalFaxComponent : Component;
[RegisterComponent] public sealed partial class StationGoalPaperComponent : Component;
```

```csharp
[DataDefinition]
public sealed partial class StationGoalTarget
{
    [DataField(required: true)] public double Base;
    [DataField] public double PerPlayer;     // added per living crew member at issue
    [DataField] public double? Max;
    [DataField] public double Step = 1;      // result is rounded to a multiple of this, never below one step
}
```

Condition components (each `[RegisterComponent]`, `[Access]` limited to its system; `Required` and running totals are
plain `[DataField]`s with zero defaults so a spawned prototype serialises exactly like its prototype - required by
`PrototypeSaveTest`):

| Component | Definition fields | Runtime fields |
|---|---|---|
| `StationGoalCounterConditionComponent` | `Counter` (enum `StationGoalCounter`: `Technologies`, `CargoBounties`, `SalvageJobs`, `StationFunds`), `Target` (how much must be added after the directive arrives), `Task` / `Status` (`LocId`, required) | `Required`, `Baseline`, `Best` |
| `StationGoalItemsSoldConditionComponent` | `Whitelist`, `Blacklist` (`EntityWhitelist?`), `StackTypes` (`List<ProtoId<StackPrototype>>`), `Target`, `Task` / `Status` (required) | `Required`, `Sold` |
| `StationGoalGasSoldConditionComponent` | `Gases` (`HashSet<Gas>`, required), `Target`, `Task` / `Status` (required) | `Required`, `Sold` (moles) |
| `StationGoalPowerExportConditionComponent` | `Target` (joules), `Task` / `Status` (required) | `Required`, `Transmitted`; `Seen` (`Dictionary<EntityUid, double>`, not a data field) |
| `StationGoalExosuitsConditionComponent` | `Excluded` (`HashSet<EntProtoId>`), `Target`, `Task` / `Status` (required) | `Required`; `Preexisting`, `Counted` (`HashSet<EntityUid>`, not data fields) |

### 2.5 Events (`StationGoalEvents.cs`)

```csharp
/// Raised on a freshly spawned candidate goal. A condition cancels when its data source is missing
/// (no research server, no bank account, no job board...). Cancelled candidates are deleted.
[ByRefEvent]
public record struct StationGoalRequirementCheckEvent(EntityUid Station, StationGoalCrew Crew, bool Cancelled = false);

/// Raised once the goal is accepted: conditions resolve their targets and record baselines.
[ByRefEvent]
public readonly record struct StationGoalAssignedEvent(EntityUid Station, StationGoalCrew Crew);

/// Raised whenever progress is needed. Every condition adds exactly one entry, even when its source vanished.
[ByRefEvent]
public readonly record struct StationGoalGetProgressEvent(EntityUid Station, List<StationGoalProgressEntry> Entries);

/// Task: sentence for the paper. Status: line for examine / round end. Both already localised.
public readonly record struct StationGoalProgressEntry(string Task, string Status, float Fraction);

public sealed class StationGoalCrew
{
    public int Players;                                   // living crew with a body (+ debug player bias)
    public readonly Dictionary<ProtoId<DepartmentPrototype>, int> Departments = new();
    public readonly Dictionary<ProtoId<JobPrototype>, int> Jobs = new();
}
```

### 2.6 Systems

Conventions (the Goob server project has `<WarningsAsErrors>nullable;RA0049;RA0051</WarningsAsErrors>`):
`public sealed partial class X : EntitySystem`, `[Dependency] private Foo _foo = default!;` (not `readonly`, as in
`NullspaceCommand` and `SecretPlusSystem`), `ProtoMan` / `Loc` / `Log` from `EntitySystem`, static prototype ids as
`private static readonly EntProtoId ...` so the YAML linter validates them.

Several data components carry `[Access(...)]` for their own systems (`SalvageJobsDataComponent`,
`TechnologyDatabaseComponent`, `StationBankAccountComponent`). This feature only **reads** them, which the access
analyzer allows for non-friends; never write to them directly (the bank is written only through
`SharedCargoSystem.UpdateBankAccount`).

#### `StationGoalRuleSystem : StationEventSystem<StationGoalRuleComponent>`

| Override | Behaviour |
|---|---|
| `Started(Entity<StationGoalRuleComponent, GameRuleComponent> rule, ref GameRuleStartedEvent args)` | `base.Started(rule, ref args)` (admin log; no end time because `duration` is null), then `_goals.IssueFromRule((rule, rule.Comp1))`. Never ends the rule and never logs above info level. |
| `ActiveTick(EntityUid uid, StationGoalRuleComponent comp, GameRuleComponent gameRule, float frameTime)` | Returns unless `comp.Goal` is set and `Timing.CurTime >= comp.NextEvaluation`; sets `NextEvaluation = Timing.CurTime + comp.EvaluateInterval`; calls `_goals.Evaluate(goal)`. The rule is **not** ended when the goal is met - it stays the round's single goal rule so an admin replacement reuses it. |
| `AppendRoundEndText(Entity<StationGoalRuleComponent> rule, ref RoundEndTextAppendEvent args)` | `_goals.AppendRoundEndText(goal, ref args)` when `rule.Comp.Goal` exists. Called for ended rules too, so `cleargamerules` does not lose the verdict. |

`Added` and `Ended` are not overridden.

#### `StationGoalSystem` (core)

Dependencies: `IPlayerManager`, `IRobustRandom`, `IGameTiming`, `IConfigurationManager`, `IAdminLogManager`,
`ServerGameTicker`, `EventManagerSystem`, `StationSystem` (the shared class in `Content.Shared/Station/Systems`;
`GetOwningStation` and `TryGetRandomStation<T>` are declared there), `SharedMindSystem`, `SharedJobSystem`,
`MobStateSystem`, `CargoSystem` (server subclass of `SharedCargoSystem`), `ChatSystem` (server), `FaxSystem`,
`EntityWhitelistSystem`.

Subscriptions: `RoundRestartCleanupEvent` (reset the safety-net timer), `StationGoalPaperComponent` + `ExaminedEvent`,
`PrototypesReloadedEventArgs` (drop the cached goal list), CVars through `Subs.CVar`.

| Method | What it does |
|---|---|
| `IEnumerable<EntityPrototype> EnumerateGoalPrototypes()` | Non-abstract entity prototypes that have `StationGoalComponent` (cached). |
| `StationGoalCrew CountCrew()` | Walks `IPlayerManager.Sessions`: attached entity, no `GhostComponent`, not `MobStateSystem.IsDead`; `Players++`; then mind -> `SharedJobSystem.MindTryGetJobId` -> `TryGetAllDepartments`. Same routine as the private `GameDirectorSystem.CountActivePlayers` (`GameDirectorSystem.Helpers.cs`); adds `EventManagerSystem.PlayerCountBias` to `Players` so the Goob debug CVar works here too. |
| `double ResolveTarget(StationGoalTarget target, int crew)` | `(Base + PerPlayer * crew) * difficulty`, capped at `Max * difficulty`, rounded to a multiple of `Step` with `MidpointRounding.AwayFromZero`, at least one step. |
| `bool IssueFromRule(Entity<StationGoalRuleComponent> rule)` | See flow below. |
| `bool SendGoal(EntProtoId<StationGoalComponent>? id, [NotNullWhen(true)] out Entity<StationGoalComponent>? goal)` | Admin entry point (command and tests). If any entity with `StationGoalRuleComponent` has `Issued`: replace on that rule (delete old goal, assign, deliver, "replaced" or "issued" announcement); random pick when `id` is null. Otherwise `ServerGameTicker.AddGameRule(Rule, force: true)`, set `ForcedGoal` and `AdminSent`, `StartGameRule` on the new entity. Refuses outside `GameRunLevel.InRound`. |
| `bool TryAssign(EntProtoId id, EntityUid station, StationGoalCrew crew, bool ignoreRequirements, out Entity<StationGoalComponent>? goal)` | `Spawn(id, MapCoordinates.Nullspace)` (objectives and game rules do the same), raise `StationGoalRequirementCheckEvent` (delete and fail when cancelled and not forced), fill state, raise `StationGoalAssignedEvent`. |
| `void Withdraw(Entity<StationGoalRuleComponent> rule)` | Admin: announcement, delete the goal entity, `rule.Comp.Goal = null`. The rule entity is kept (see the history note at the top of section 2). |
| `int Deliver(Entity<StationGoalComponent> goal, StationGoalDelivery mode, List<string> faxNames)` | Builds the printout and queues it (2.7). Also used by `resend`. |
| `List<StationGoalProgressEntry> GetProgress(Entity<StationGoalComponent> goal)` | Raises `StationGoalGetProgressEvent`. |
| `bool Evaluate(EntityUid goal)` | No-op when the goal is completed or its station is gone. Stores `Progress` (average of clamped fractions). When there is at least one entry and all fractions are >= 1, calls `Complete` and returns true. |
| `void Complete(Entity<StationGoalComponent> goal)` | Sets `Completed` / `CompletedAt`, pays `Credits` (`UpdateBankAccount((station, null), credits, RewardAccount)` or the overload taking `CreateAccountDistribution((station, bank))`), announces, admin-logs (`LogType.EventRan`, `LogImpact.Medium`). |
| `void AppendRoundEndText(EntityUid goal, ref RoundEndTextAppendEvent args)` | `args.AddLine` the header, verdict and each status line. |
| `bool TryGetCurrentGoal(out Entity<StationGoalComponent> goal)` | The goal of the rule that has `Issued` (examine and `status`). |
| `bool TryStartGuaranteedGoal(int playerCount, TimeSpan roundTime)` | Safety net, see below. |

`IssueFromRule` flow:

1. If another entity with `StationGoalRuleComponent` already has `Issued`: admin log "station goal already issued this
   round", return false (this keeps any second rule inert, whichever path created it).
2. If the feature is disabled by CVar and `AdminSent` is false: info log, return false (do not set `Issued`).
3. Set `Issued = true`.
4. Station: `StationSystem.TryGetRandomStation<StationEventEligibleComponent>`. None: info log, return false.
5. `CountCrew()`.
6. Forced goal: `TryAssign(..., ignoreRequirements: true)`. Otherwise build the candidate list from
   `EnumerateGoalPrototypes()` using only prototype data (`Weight > 0`, `MinPlayers`, `RequiredDepartments`,
   `RequiredJobs`, `RequiresLavaland` = any entity with `LavalandMapComponent`), drop last round's goal if others
   remain, then repeat: weighted pick, `TryAssign`; on failure remove the candidate and try again.
7. Nothing assignable: `Log.Info` (never `Log.Error` or `Log.Warning` that tests treat as failure - server errors
   fail integration tests), return false.
8. Store `rule.Comp.Goal`, remember the id for next round (a private field on the system), `Deliver`, announce,
   admin log (`LogType.EventRan`).

Safety net (`StationGoalSystem.Guarantee.cs`):

```csharp
private static readonly EntProtoId Rule = "StationGoalDirective";
private TimeSpan? _guaranteeAt;          // round time; rolled lazily once per round, cleared on RoundRestartCleanupEvent
private TimeSpan _nextGuaranteeCheck;    // throttle, 15 s

public override void Update(float frameTime)
{
    if (!_enabled || !_guarantee || _ticker.RunLevel != GameRunLevel.InRound || _timing.CurTime < _nextGuaranteeCheck)
        return;
    _nextGuaranteeCheck = _timing.CurTime + TimeSpan.FromSeconds(15);
    _guaranteeAt ??= TimeSpan.FromMinutes(_random.NextFloat(_guaranteeMin, _guaranteeMax) / _events.EventSpeedup);
    var now = _ticker.RoundDuration();
    if (now < _guaranteeAt || !AnySchedulerActive())
        return;
    TryStartGuaranteedGoal(_player.PlayerCount + _events.PlayerCountBias, now);
}

public bool TryStartGuaranteedGoal(int playerCount, TimeSpan roundTime)
{
    if (!_events.EventsEnabled
        || !ProtoMan.Resolve(Rule, out var proto)
        || !proto.TryComp<StationEventComponent>(out var stationEvent, EntityManager.ComponentFactory)
        || !_events.CanRun(proto, stationEvent, playerCount, roundTime))
        return false;
    return _ticker.StartGameRule(Rule, out _);
}
```

`AnySchedulerActive()` is true when `GameTicker.IsGameRuleActive<T>()` holds for any of
`BasicStationEventSchedulerComponent`, `RampingStationEventSchedulerComponent`
(`Content.Server.StationEvents.Components`), `SecretPlusComponent`, `GameDirectorComponent`
(`Content.Goobstation.Server.StationEvents...`). This keeps the safety net out of sandbox and other
scheduler-less presets.

The safety net adds no rule of its own: it asks the same `CanRun` every scheduler asks (once per round, minimum
players, earliest start, round end, ignored rules) and then starts the ordinary event. If a scheduler or an admin
already produced a `StationGoalDirective` this round, `CanRun` is false and nothing happens. After the window it keeps
checking every 15 s, so a round that reaches 5 players late still gets its goal. The public method with explicit
arguments makes it testable without waiting 25 minutes.

#### Condition systems

One pattern: on `StationGoalRequirementCheckEvent` cancel when the data source is missing; on
`StationGoalAssignedEvent` set `Required = _goals.ResolveTarget(...)` and record the baseline; on
`StationGoalGetProgressEvent` update running totals and add one entry built from the component's `Task` / `Status`
locale ids (arguments `current`, `required`, and `baseline` for funds). Handlers are idempotent: progress is asked for
by the rule tick, by examine, by the command and at round end.

**`StationGoalCounterConditionSystem`** - one reader per counter:

| Counter | Read from (station = the goal's station) | Requirement |
|---|---|---|
| `Technologies` | Highest `TechnologyDatabaseComponent.UnlockedTechnologies.Count` among entities with `ResearchServerComponent` whose `StationSystem.GetOwningStation` is the station | such a server exists and at least 3 `TechnologyPrototype`s are still locked on it; `Required` is capped at the number still locked (about 110 technology prototypes exist) |
| `CargoBounties` | Count of `StationCargoBountyDatabaseComponent.History` entries with `Result == CargoBountyHistoryData.BountyResult.Completed` (the list is only appended to, `CargoSystem.Bounty.cs`; skipped bounties have `Result == Skipped`) | component on the station |
| `SalvageJobs` | `SalvageJobsDataComponent.CompletedJobs.Count` | component on the station, an entity with `SalvageJobBoardConsoleComponent` owned by the station, and jobs left; `Required` is capped at the jobs left (11 salvage job prototypes in `Catalog/Bounties/salvage_jobs.yml`, each can be completed once) |
| `StationFunds` | Sum of `StationBankAccountComponent.Accounts` values | component on the station |

Every counter measures what was added after the directive arrived: value = `current - Baseline`. For the three
count-up counters `Best` keeps the highest value seen, so a destroyed research server does not erase progress.
`StationFunds` follows the live balance (no `Best` - money spent again does not count, until the goal latches as met)
and its lines show absolute figures, "balance now / balance to reach" where balance to reach = `Baseline + Required`.

**`StationGoalSalesConditionSystem`** - subscribes the broadcast, by-ref `EntitySoldEvent(HashSet<EntityUid> Sold,
EntityUid Station)` (`Content.Server/Cargo/Systems/CargoSystem.TradeStation.cs`; `CargoSystem.Bounty` and
`SalvageJobBoardSystem` subscribe the same event, raised in `SellGoods` before the goods are deleted). For each goal
whose `StationGoalComponent.Station == args.Station` and that is not completed, it walks every sold entity and all of
its transform children recursively (`Transform(uid).ChildEnumerator`): `Sold` only holds the top-level entities found
on the pallets, so goods inside a crate are reached only through the children.

- Items: if `StackTypes` is set, an entity counts when its `StackComponent.StackTypeId` is listed; otherwise it counts
  when `EntityWhitelistSystem.CheckBoth(uid, Blacklist, Whitelist)` passes. A stack counts as `StackComponent.Count`.
- Gas: for each `GasCanisterComponent`, add `Air.GetMoles(gas)` for every listed gas (`Air` is declared on the base
  `GasMaxPressureHolderComponent`).

Loose goods on a sale pallet are sold too (`GetEntitiesOnCargoPallets` looks up dynamic and sundry entities;
`GetPalletGoods` only skips anchored, unsellable and zero-price ones), so both loose and crated goods count.

**`StationGoalPowerExportConditionSystem`** - on progress, for every `PTLComponent`
(`Content.Goobstation.Shared/Power/PTL/PTLComponent.cs`) owned by the station, add the increase of
`PTLComponent.TotalEnergy` since the value last seen for that entity. `PTLSystem.SellPower`
(`Content.Goobstation.Server/Power/PTL/PTLSystem.cs`) is the only place `TotalEnergy` grows and is called only while
the beam is unobstructed, so only energy actually sold counts. Seeding `Seen` at assignment makes energy sold before
the directive not count. No requirement beyond staffing: a laser can be ordered (`CargoEngineeringPTL`, 5000 credits)
and `MachinePowerTransmissionLaserFlatpack` is in the Chief Engineer's locker fill (`Catalog/Fills/Lockers/heads.yml`).

**`StationGoalExosuitsConditionSystem`** - at assignment remembers every existing `MechComponent` entity. On progress
an exosuit is added to `Counted` the first time it is seen owned by the goal's station, was not there at assignment
and its prototype is not in `Excluded`; the value is the number of counted exosuits that still exist and are not
`MechComponent.Broken`. Leaving the station later (a mining exosuit on Lavaland) does not un-count it.

### 2.7 Delivery: fax, paper, announcement, examine

Target faxes (`Deliver`): enumerate `FaxMachineComponent`, keep those whose `StationSystem.GetOwningStation` is the
goal's station. `Command` mode: those with `StationGoalFaxComponent` **or** `FaxMachineComponent.ReceiveNukeCodes`;
if none, one random station fax. `All` mode: every station fax. Returns the count and fills `faxNames` with
`FaxMachineComponent.FaxName`.

Printout - the call `NukeCodePaperSystem.SendNukeCodes` (`Content.Server/Nuke/NukeCodePaperSystem.cs`) makes:

```csharp
var printout = new FaxPrintout(
    content,                                              // assembled directive text
    Loc.GetString("station-goal-paper-name"),
    null,                                                 // label
    PaperStationGoal,                                     // static EntProtoId "PaperStationGoal"
    "paper_stamp-centcom",
    new List<StampDisplayInfo>
    {
        new()
        {
            StampedName = Loc.GetString("stamp-component-stamped-name-centcom"),
            StampedColor = Color.FromHex("#006600"),
            StampLargeIcon = "large_stamp-centcom",       // Goob field; values as RubberStampCentcom declares
        },
    },
    locked: true,
    senderFaxName: Loc.GetString("station-goal-fax-sender"));
_fax.Receive(faxUid, printout, null, faxComp);
```

`FaxSystem.SpawnPaperFromQueue` spawns `printout.PrototypeId`, sets the content, applies the stamps, sets
`PaperComponent.EditingDisabled` and the entity name. `FaxSystem.Copy` and `FaxSystem.Send` pass
`metadata.EntityPrototype.ID`, the stamps and the locked flag along, so copies and re-faxed directives are still
`PaperStationGoal` (a re-faxed one gets the usual sender-info line appended).

Paper text: built in C# as lines joined with `\n`, each line one single-line Fluent message. Markup limited to the
paper tags `[color]`, `[head]`, `[bold]`, `[bullet/]`. Station, fax and account names go through
`FormattedMessage.EscapeText` before they are placed in the paper or in examine text. The reference number is passed
to Fluent as a string (no thousands separator).

Prototypes:

```yaml
# Resources/Prototypes/_GraveShift/Entities/Objects/Misc/station_goal_paper.yml
- type: entity
  parent: Paper
  id: PaperStationGoal
  name: station goal directive
  description: A long-term project order from Central Command. The status strip along its footer keeps itself up to date.
  categories: [ HideSpawnMenu ]
  components:
  - type: StationGoalPaper

# Resources/Prototypes/_GraveShift/Entities/Structures/Machines/station_goal_fax.yml
- type: entity
  parent: FaxMachineBase
  id: FaxMachineStationGoal
  suffix: Station Goals
  components:
  - type: FaxMachine
    name: "Bridge"
  - type: StationGoalFax
```

Entity names and descriptions stay plain strings in YAML (`EntityPrototypeLocalizationTest` fails entity prototypes
whose name or description is a locale id).

Mapper note: nothing has to be mapped. To have more than the Captain's office receive directives, place
`FaxMachineStationGoal` (bridge, Head of Personnel's office, conference room) and rename it in the fax UI as usual.
The feature adds no lathe recipe, research entry, cargo product, vending stock or storage fill, so those consistency
tests are not involved.

Announcements: server `ChatSystem.DispatchFilteredAnnouncement(Filter.Empty().AddWhere(_ticker.UserHasJoinedGame),
message)` - the filter `StationEventSystem.Added` uses - so miners on Lavaland hear it too
(`DispatchStationAnnouncement` is station-scoped). Default sender and sound. Plain-text strings.

Examine (`StationGoalPaperComponent`, `ExaminedEvent`, only when `args.IsInDetailsRange`, inside
`using (args.PushGroup(nameof(StationGoalPaperComponent)))`): header naming the current goal and its state, then one
`PushMarkup` per status line; "no station goal is in force" when there is none.

### 2.8 Admin command

`StationGoalCommand : LocalizedEntityCommands`, `[AdminCommand(AdminFlags.Fun)]` (the flag `addgamerule` uses in
`ServerGameTicker.GameRule.cs`), `Command => "stationgoal"`, shape of
`Content.Goobstation.Server/Nullspace/NullspaceCommand.cs`.

| Usage | Effect |
|---|---|
| `stationgoal send <goalId or random>` | `StationGoalSystem.SendGoal`. A named goal skips requirement checks. The rule lands in the round history, so the random event will not also fire. |
| `stationgoal status` | Prints goal id, station, issue time, state and each status line. |
| `stationgoal resend` | Faxes the current directive again. |
| `stationgoal clear` | Withdraws the current goal. |

`GetCompletion`: first argument `send/status/resend/clear`; second argument for `send`: `random` plus the ids from
`EnumerateGoalPrototypes()` through `CompletionResult.FromHintOptions`. All output through `cmd-stationgoal-*` locale
keys; errors with `shell.WriteError`. Each use that changes state is admin-logged (`LogType.AdminCommands`, with the
admin's session).

### 2.9 CVars (`StationGoalCVars`, all `CVar.SERVERONLY`)

| CVar | Default | Meaning |
|---|---|---|
| `graveshift.station_goal.enabled` | true | Off: the event does nothing when picked and the safety net is off. Admin commands still work. |
| `graveshift.station_goal.guarantee` | true | Safety net on or off. |
| `graveshift.station_goal.guarantee_min_minutes` | 25 | Start of the window in which the safety net's minute is rolled. |
| `graveshift.station_goal.guarantee_max_minutes` | 45 | End of that window. |
| `graveshift.station_goal.difficulty` | 1.0 | Multiplier on every target. |
| `graveshift.station_goal.reward_credits` | 15000 | Credits paid when a goal is met, unless the goal sets its own `rewardCredits`. |

The event can also be removed from all schedulers with no code through the ticker's ignored-rules CVar, because
`CanRun` checks `GameTicker.IsIgnored`.

### 2.10 Goals

```yaml
# Resources/Prototypes/_GraveShift/Entities/categories.yml
- type: entityCategory
  id: StationGoals
  name: entity-category-name-station-goals
  hideSpawnMenu: true

# Resources/Prototypes/_GraveShift/StationGoals/goals.yml
- type: entity
  abstract: true
  id: BaseStationGoal
  categories: [ StationGoals ]     # inheritable (EntityCategoryPrototype.Inheritable defaults to true)

- type: entity
  parent: BaseStationGoal
  id: StationGoalMidnightOil
  components:
  - type: StationGoal
    name: station-goal-midnight-oil-name
    summary: station-goal-midnight-oil-summary
    briefing: station-goal-midnight-oil-briefing
    requiredDepartments: [ Science ]
    rewardAccount: Science
  - type: StationGoalCounterCondition
    counter: Technologies
    task: station-goal-task-technologies
    status: station-goal-status-technologies
    target: { base: 6, perPlayer: 0.15, max: 14 }
```

The launch set (11). "Crew" = living crew when the goal is issued. Numbers are first estimates sized against
neighbouring content; all are YAML. Department ids (`Science`, `Engineering`, `Cargo`), job ids and account ids
(`Cargo`, `Engineering`, `Medical`, `Science`, `Security`, `Service`) were checked.

| # | Id / name | What the crew must do | How it is checked | Target: base + per crew (cap) | Offered when | Reward |
|---|---|---|---|---|---|---|
| 1 | `StationGoalMidnightOil` "Midnight Oil" | Unlock further technologies | `Counter: Technologies`, since issue | 6 + 0.15 (14) | Science staffed; research server on station | to Science |
| 2 | `StationGoalIronWatch` "Iron Watch" | Build new exosuits and keep them intact (Vim and H.A.M.T.R. do not count) | Exosuits condition; `excluded: [MechVim, MechVimBattery, MechHamtr, MechHamtrBattery]` | 1 + 0.04 (3) | A `Roboticist` or `ResearchDirector` is alive | to Science |
| 3 | `StationGoalLighthouse` "Operation Lighthouse" | Sell power with the power transmission laser | Power export condition (`PTLComponent.TotalEnergy`) | 2 GJ + 0.08 GJ (6 GJ), step 0.1 GJ | Engineering staffed | to Engineering |
| 4 | `StationGoalRareAir` "Rare Air" | Ship canisters of refined gas through cargo | Gas sold: `Tritium, Frezon, BZ, Healium, Nitrium, Pluoxium` | 800 + 16 mol (2400), step 100 | An `AtmosphericTechnician` or `ChiefEngineer` is alive | to Engineering |
| 5 | `StationGoalFullOrderBook` "Full Order Book" | Complete cargo bounties | `Counter: CargoBounties`, since issue | 3 + 0.08 (8) | Cargo staffed | split |
| 6 | `StationGoalRainyDayFund` "Rainy Day Fund" | Raise the combined balance of all station accounts by a set amount | `Counter: StationFunds` (live balance against the balance at issue) | +15000 + 500 (+40000), step 1000 | Station has a bank account | split |
| 7 | `StationGoalWreckClearance` "Wreck Clearance" | Complete jobs from the salvage job board | `Counter: SalvageJobs`, since issue | 2 + 0.05 (5) | Job board console on station; a `SalvageSpecialist` or `ShaftMiner` is alive | split |
| 8 | `StationGoalHardCurrency` "Hard Currency" | Sell refined uranium, diamond or bananium | Items sold, `stackTypes: [Uranium, Diamond, Bananium]` | 30 + 1.5 (120), step 10 | A `ShaftMiner` or `SalvageSpecialist` is alive | split |
| 9 | `StationGoalAshCensus` "Ash Census" | Sell fauna trophies from Lavaland | Items sold, `stackTypes: [WatcherWing, WatcherMagmaWing, WatcherIceWing, LegionSkull, GoliathHide]` | 6 + 0.15 (16) | Lavaland exists; a `ShaftMiner` or `SalvageSpecialist` is alive | split |
| 10 | `StationGoalNightHarvest` "Night Harvest" | Sell fresh produce | Items sold, whitelist component `Produce` | 40 + 1.5 (120), step 5 | A `Botanist` is alive | to Service |
| 11 | `StationGoalMidnightBuffet` "Midnight Buffet" | Sell whole dishes: bread, cake, soup | Items sold, whitelist tags `Bread, Cake, Soup`, blacklist tag `Slice` | 10 + 0.3 (30) | A `Chef` is alive | to Service |

Weights: 1.0, except 0.6 for Rainy Day Fund (it needs no particular department and should not crowd out the others).

Anti-exploit rule for "sell X" goals: **nothing that Cargo can order may count**, otherwise the crew buys it and sells
it back for the reward. Checked: `Catalog/Cargo/cargo_materials.yml` sells gold, silver and plasma crates (so those
stacks are excluded from Hard Currency), `Catalog/Cargo/cargo_food.yml` sells pizza crates (so the `Pizza` tag is
excluded from Midnight Buffet; `Pie` is excluded because cream pies come from clown kits); the tritium canister
product is commented out in `cargo_atmospherics.yml`; no exosuit crate exists.

Passive income matters for Rainy Day Fund: `StationBankAccountComponent.IncreasePerSecond = 2` pays the station about
7200 credits an hour, so the floor of +15000 cannot be reached by simply waiting within a normal shift at low
population.

Considered and left out of the launch set (can be added later as YAML + locale, or with one small condition):

- A medical goal. Counting revivals would reward killing and reviving colleagues; selling medicines is exploitable
  because nearly every medicine reagent already ships in kits and crates. No clean, ungameable counter exists today.
- An evacuation head-count goal judged at round end: needs special round-end judging and its data
  (`EmergencyShuttleSystem.IsTargetEscaping` at summary time) could not be confirmed by reading.
- Xenobiology bounties and anomaly cores (one more counter value / one more whitelist).

### 2.11 Locale (`Resources/Locale/en-US/_GraveShift/station-goals.ftl`)

Wording is ours and can be edited freely. About 95 keys.

```ftl
# SPDX-License-Identifier: AGPL-3.0-or-later

entity-category-name-station-goals = Station goals
guide-entry-station-goals = Station Goals

## Paper
station-goal-paper-name = station goal directive
station-goal-fax-sender = Central Command
station-goal-paper-letterhead = [color=#006600][head=2]CENTRAL COMMAND[/head][/color]
station-goal-paper-reference = Station goal directive {$id} - {$station} - issued {$time} into the shift
station-goal-paper-rule = ----------------------------------------
station-goal-paper-title = [head=3]{$name}[/head]
station-goal-paper-objectives = [bold]Objectives[/bold]
station-goal-paper-objective = [bullet/]{$task}
station-goal-paper-reward-account = On completion {$credits} credits will be released to the {$account} account.
station-goal-paper-reward-split = On completion {$credits} credits will be released to the station's accounts.
station-goal-paper-reward-none = No payment is attached to this goal; it goes on the station's record.
station-goal-paper-status-note = The strip below updates itself. Examine this directive to read it.
station-goal-paper-signature = - Central Command, Night Operations Desk

## Announcements (plain text, no markup)
station-goal-announce-issued = Central Command has set a station goal: {$name}. {$summary} The directive was faxed to: {$faxes}.
station-goal-announce-issued-no-fax = Central Command has set a station goal: {$name}. {$summary} No fax machine aboard accepted the directive.
station-goal-announce-issued-quiet = A station goal directive from Central Command has arrived at: {$faxes}. Command staff are to brief the crew.
station-goal-announce-replaced = Central Command has replaced the station goal. New goal: {$name}. {$summary}
station-goal-announce-withdrawn = Central Command has withdrawn the station goal "{$name}".
station-goal-announce-completed = Station goal "{$name}" has been met. Well done.
station-goal-announce-completed-reward = Station goal "{$name}" has been met. {$credits} credits have been released to {$account}.
station-goal-account-named = the {$account} account
station-goal-account-split = the station's accounts

## Examine (status strip)
station-goal-examine-open = Status strip - [bold]{$name}[/bold]: in progress, {$percent}% overall.
station-goal-examine-met = Status strip - [bold]{$name}[/bold]: [color=green]met[/color] at {$time}.
station-goal-examine-none = The status strip is blank. No station goal is in force.

## Round end
station-goal-round-end-header = [color=#2ed2fd][bold]Station goal: {$name}[/bold][/color] - {$summary}
station-goal-round-end-met = [color=green]Met[/color] {$time} into the shift.
station-goal-round-end-not-met = [color=red]Not met[/color] ({$percent}% reached).

## Objective and status lines
station-goal-task-technologies = Unlock {$required} further technologies at the research server.
station-goal-status-technologies = Technologies unlocked since the directive: {$current} / {$required}
station-goal-task-bounties = Complete {$required} cargo bounties.
station-goal-status-bounties = Cargo bounties completed since the directive: {$current} / {$required}
station-goal-task-funds = Raise the combined balance of the station's accounts to {$required} credits. It stood at {$baseline} when this directive was issued.
station-goal-status-funds = Combined balance: {$current} / {$required} credits
station-goal-task-salvage-jobs = Complete {$required} jobs from the salvage job board.
station-goal-status-salvage-jobs = Salvage jobs completed since the directive: {$current} / {$required}
station-goal-task-power = Sell {POWERJOULES($required)} with a power transmission laser.
station-goal-status-power = Energy sold since the directive: {POWERJOULES($current)} / {POWERJOULES($required)}
station-goal-task-gas = Sell canisters holding {$required} mol in total of tritium, frezon, BZ, healium, nitrium or pluoxium.
station-goal-status-gas = Refined gas sold: {$current} / {$required} mol
station-goal-task-exosuits = Build {$required} new exosuits and keep them in working order. Vim and H.A.M.T.R. units do not count.
station-goal-status-exosuits = New exosuits in working order: {$current} / {$required}
station-goal-task-hard-currency = Sell {$required} units of refined uranium, diamond or bananium.
station-goal-status-hard-currency = Refined materials sold: {$current} / {$required}
station-goal-task-ash-census = Sell {$required} fauna trophies from Lavaland: watcher wings, legion skulls or goliath hide plates.
station-goal-status-ash-census = Trophies sold: {$current} / {$required}
station-goal-task-night-harvest = Sell {$required} pieces of fresh produce, loose on the pallet or in crates.
station-goal-status-night-harvest = Produce sold: {$current} / {$required}
station-goal-task-midnight-buffet = Sell {$required} whole dishes - bread, cakes or soups, not slices.
station-goal-status-midnight-buffet = Dishes sold: {$current} / {$required}

## Goals
station-goal-midnight-oil-name = Midnight Oil
station-goal-midnight-oil-summary = Push the research programme forward before the day shift arrives.
station-goal-midnight-oil-briefing = The laboratories have gone quiet and the board wants results on its desk by morning. Put the station's research points to work instead of letting them pile up.
station-goal-iron-watch-name = Iron Watch
station-goal-iron-watch-summary = Build new exosuits and keep them standing.
station-goal-iron-watch-briefing = Central Command is reviewing which stations can field heavy equipment without calling for help. Robotics is to put new exosuits on the floor and keep them in one piece.
station-goal-lighthouse-name = Operation Lighthouse
station-goal-lighthouse-summary = Keep a power transmission laser fed and firing.
station-goal-lighthouse-briefing = A relay buoy off your bow is running on reserve cells. Set up a power transmission laser with a clear line into open space and give it everything the engine can spare. A laser can be ordered through Cargo; the Chief Engineer's locker holds one.
station-goal-rare-air-name = Rare Air
station-goal-rare-air-summary = Bottle refined gas and ship it out.
station-goal-rare-air-briefing = The fleet tenders are short of refined gas. Atmospherics is to bottle its best work and send the canisters out with Cargo.
station-goal-full-order-book-name = Full Order Book
station-goal-full-order-book-summary = Clear the cargo bounty board.
station-goal-full-order-book-briefing = Our clients do not care what time it is on your station. Work through the bounty board; every department can help fill a crate.
station-goal-rainy-day-fund-name = Rainy Day Fund
station-goal-rainy-day-fund-summary = Build up a cash reserve and resist spending it.
station-goal-rainy-day-fund-briefing = Head office would like proof that this station can hold on to money. Every department account counts towards the total. Earn more than you spend until the reserve is reached.
station-goal-wreck-clearance-name = Wreck Clearance
station-goal-wreck-clearance-summary = Work the salvage job board.
station-goal-wreck-clearance-briefing = The lanes around the station are littered with wrecks, and somebody is paying to have them picked clean. Take jobs from the salvage job board and see them through.
station-goal-hard-currency-name = Hard Currency
station-goal-hard-currency-summary = Refine rare materials and sell them.
station-goal-hard-currency-briefing = The mint needs feedstock that cannot simply be ordered in. Refine what the miners bring home and send it out on the pallets rather than into the lathes.
station-goal-ash-census-name = Ash Census
station-goal-ash-census-summary = Bring back specimens from the ash wastes.
station-goal-ash-census-briefing = Our xenobiologists want to know what is still alive down on Lavaland, and they would like proof. Trophies only - nobody here wants a live one.
station-goal-night-harvest-name = Night Harvest
station-goal-night-harvest-summary = Grow food for a relief convoy.
station-goal-night-harvest-briefing = A relief convoy is loading tonight and its pantry is empty. Hydroponics is to grow whatever grows fastest and send it out fresh.
station-goal-midnight-buffet-name = Midnight Buffet
station-goal-midnight-buffet-summary = Cater for the officers' mess at Central Command.
station-goal-midnight-buffet-briefing = The officers' mess has heard things about your kitchen and would like to find out whether they are true. Whole dishes only, made aboard.

## Admin command
cmd-stationgoal-desc = Sends, shows, re-faxes or withdraws this round's station goal.
cmd-stationgoal-help = Usage: stationgoal send <goalId|random> | stationgoal status | stationgoal resend | stationgoal clear
cmd-stationgoal-hint-action = send, status, resend or clear
cmd-stationgoal-hint-goal = goal prototype id, or "random"
cmd-stationgoal-not-in-round = A station goal can only be sent while a round is running.
cmd-stationgoal-unknown-goal = "{$goal}" is not a station goal prototype.
cmd-stationgoal-no-station = There is no event-eligible station to give a goal to.
cmd-stationgoal-no-goal = No station goal is in force.
cmd-stationgoal-none-possible = No station goal is possible on this station right now.
cmd-stationgoal-sent = Station goal {$goal} sent to {$station} ({$faxes} fax machines).
cmd-stationgoal-replaced = Station goal replaced with {$goal}.
cmd-stationgoal-resent = Directive re-faxed to {$faxes} fax machines.
cmd-stationgoal-cleared = Station goal {$goal} withdrawn.
cmd-stationgoal-status-header = {$goal} for {$station}, issued {$time}, {$state}, {$percent}% overall.
cmd-stationgoal-state-open = open
cmd-stationgoal-state-met = met
```

`POWERJOULES` is registered in `Content.Shared/Localizations/ContentLocalizationManager.cs`. The account name shown
on the paper is the `CargoAccountPrototype` id's localized name if that prototype exposes one, otherwise the id.

### 2.12 Guidebook

`Resources/Prototypes/_GraveShift/Guidebook/station_goals.yml`:

```yaml
- type: guideEntry
  id: StationGoals
  name: guide-entry-station-goals
  text: "/ServerInfo/_GraveShift/Guidebook/Command/StationGoals.xml"
```

The XML page starts with the SPDX XML comment and `<Document>` like `Resources/ServerInfo/Guidebook/Command.xml`:
what a station goal is, that it arrives once at an unpredictable time, where the paper prints
(`<GuideEntityEmbed Entity="FaxMachineCaptain"/>`, `<GuideEntityEmbed Entity="PaperStationGoal"/>`), how to read the
status strip, that copies can be made at any fax, what the reward is, that failing costs nothing, and a short list of
goal families. No exact numbers (they scale).

### 2.13 Art and sound

| Need | Source |
|---|---|
| Directive paper sprite | Inherited from `Paper` (`Objects/Misc/bureaucracy.rsi`: `paper`, `paper_words`, stamp overlay `paper_stamp-centcom`) |
| Large stamp in the paper window | Existing `large_stamp-centcom` in the same RSI |
| Fax machine | Existing `Structures/Machines/fax_machine.rsi` through `FaxMachineBase` |
| Announcement sound | Default announcement sound |
| Print sound | `FaxMachineComponent.PrintSound` (existing) |

Nothing new is drawn or recorded; no `meta.json` changes.

---

## 3. Interaction with existing systems

### 3.1 Once per round under every scheduler

| Scheduler | How it picks | Why the limit holds |
|---|---|---|
| Basic (`BasicStationEventSchedulerSystem`), Ramping (`RampingStationEventSchedulerSystem`) | `EventManagerSystem.RunRandomEvent(table)` -> `AvailableEvents()` -> `CanRun` | `CanRun` returns false when the round history holds `maxOccurrences` rules of the prototype. |
| Secret+ / Survival+ (`SecretPlusSystem.SelectFromTable`) | `EventManagerSystem.AvailableEvents(...)` -> `CanRun`, then chaos weighting | Same check. With `ignoreTimings` (only `SecretPlusAdmeme`) the time and player arguments are overridden but the occurrence count still applies. `ChooseEvent` needs a non-null chaos score; 0 is weighted like a mild event. |
| Game Director (`GameDirectorSystem.CanDirectorRun`) | Ends with `_event.CanRun(proto, stationEvent, count.InGame, roundDuration)` | Same check. An event with an empty `chaos` block is "calm": `ChooseEvent` only picks one when no ranked event helps, the beat allows calm events and it is not relaxing - so the director seldom picks the goal. This is the main reason for the safety net. |
| Dynamic preset | `DynamicStationEventScheduler` (basic scheduler over `DynamicGameRulesTable`) | Same as basic. The goal is deliberately not in `DynamicRule`'s own table (see 2.2). |
| Safety net | `TryStartGuaranteedGoal` | Calls the same `CanRun`. |
| Admin command, `addgamerule`, any path that skips `CanRun` (for example `SecretPlusSystem.SelectFromAllEvents` with `ignoreTimings`, unused by today's presets) | Adds the rule directly | The rule lands in the round history (`GameTicker.OnGameRuleAdded` records every non-silent rule), so schedulers and the safety net see one occurrence; a second rule stays inert through the `Issued` check in `IssueFromRule`. |

The history is cleared on round restart (`AllRoundGameRules.Clear()` in `ServerGameTicker.RoundFlow.cs`).

How often the schedulers alone would pick it (rough, from summing `weight` over the tables at about 30 players): the
goal holds about 6 percent of the weight in the basic table, 4 percent under Secret+, 3 percent in the director's
table. A basic scheduler rolls every 3 to 10 minutes, so without the safety net roughly one round in three has a goal
by the one-hour mark, fewer under the Game Director.

### 3.2 Overlaps - what this is not, and what it must not break

- **Goob Station Report** (`Content.Goobstation.Common/StationReport`): a paper by the Nanotrasen Representative shown
  at round end. Independent; both add to the round-end text.
- **NTR tasks** (`Content.Goobstation.Shared/NTR`, server side): personal task documents for the Nanotrasen
  Representative. Independent.
- **Cargo bounties, salvage job board, research, power laser, bank**: read-only data sources. The feature writes only
  to the bank, through `SharedCargoSystem.UpdateBankAccount`.
- **`EntitySoldEvent`**: a third broadcast subscriber; it reads the sold entities and does not change the sale. Goods
  that complete a cargo bounty and also match a goal count for both - intended.
- **Fax machines**: no prototype is changed. Nuke-code behaviour, the steal objective and saved maps are unaffected.
- **Client**: `Content.Client/Entry/EntryPoint.cs` calls `IgnoreMissingComponents()`, so server-only components in
  prototype files load cleanly on the client. No new prototype kind.
- **Round-end currency** (Goobcoins): untouched.

---

## 4. Tests

### 4.1 New integration tests (`Content.IntegrationTests/Tests/_GraveShift/StationGoals/`)

All derive from `GameTest` (as `EventSchedulerTest` does). Fixture for the rule and condition tests:
`PoolSettings { Dirty = true, DummyTicker = false, Connected = true, Map = PoolManager.TestStation }`. The test
station (`TestStation`, `Entities/Stations/test.yml`) has `StationEventEligible` but no bank account. Shared setup:
find the station, `EnsureComp<StationBankAccountComponent>`, spawn `FaxMachineCaptain` on the station grid and call
`PowerReceiverSystem.SetNeedsPower(fax, false)` so it prints without wiring (as `DisposalUnitTest` does).

**`StationGoalPrototypeTest`**
1. Every non-abstract entity prototype with `StationGoalComponent`: `Weight >= 0`; `Loc.HasString` for `Name`,
   `Summary`, `Briefing`; at least one condition component; an items-sold condition has stack types or a whitelist
   (an empty filter would count everything sold). At least one goal has `Weight > 0`.
2. For each goal: spawn it, raise `StationGoalAssignedEvent` and `StationGoalGetProgressEvent` against the bare test
   station; assert at least one entry, every entry's `Task` and `Status` non-empty, every `Fraction` within 0..1
   (proves each condition tolerates a station without its data source; a missing locale key shows up as a logged
   error and fails the test).
3. `StationGoalDirective` has `StationEventComponent.MaxOccurrences == 1`, a non-null `GameRuleComponent.ChaosScore`,
   and is returned by `EntityTableSystem.GetSpawns` for `BasicCalmEventsTable` and for `DynamicGameRulesTable`.

**`StationGoalRuleTest`**
1. *Issue and fax.* `StationGoalSystem.SendGoal("StationGoalRainyDayFund", out var goal)`. Assert: returns true;
   exactly one `StationGoalRuleComponent` exists, it has `Issued` and its `Goal` is the returned entity; the goal's
   `Station` is the station; the fax's `PrintingQueue.Count == 1` and the printout has
   `PrototypeId == "PaperStationGoal"`, `StampState == "paper_stamp-centcom"`, `Locked`, one stamp. After
   `RunSeconds(5)`: exactly one entity with `StationGoalPaperComponent`; its `PaperComponent.Content` contains the
   localised goal name; `EditingDisabled`; `StampedBy.Count == 1`.
2. *Once per round.* After 1: `EventManagerSystem.CanRun(proto, stationEvent, 100, TimeSpan.FromHours(1))` is false
   and `TryStartGuaranteedGoal(100, TimeSpan.FromHours(1))` is false.
3. *Second rule is inert.* After 1: `StartGameRule(StationGoalDirective)` again; still exactly one entity with
   `StationGoalComponent` whose `Station` is set, and the fax queue did not grow.
4. *Safety net.* Fresh round: `TryStartGuaranteedGoal(100, TimeSpan.FromHours(1))` returns true and
   `ServerGameTicker.GetRoundGameRules(StationGoalDirective)` has one entry; a second call returns false and the count
   stays one. With `[EnsureCVar(Side.Server, typeof(StationGoalCVars), nameof(StationGoalCVars.Enabled), false)]` a
   started rule assigns no goal and does not set `Issued`.
5. *Fallback fax.* No command fax, one plain `FaxMachineBase` on the grid: the printout is queued there.
6. *No fax.* No fax at all: the goal is assigned, nothing throws, no error is logged.
7. *Completion and reward.* Forced Rainy Day Fund; `RunSeconds(11)`: not completed. Read `Required`, record the
   account total, deposit `Required` credits with `UpdateBankAccount`, `RunSeconds(11)`. Assert: `Completed`; the
   total grew by at least the deposit plus the goal's `Credits` and by less than the deposit plus twice that (passive
   income may tick); the rule is still active; after another `RunSeconds(11)` the total has grown by less than
   `Credits` (paid once).
8. *Round-end text.* Raise a `RoundEndTextAppendEvent` broadcast by ref; `Text` contains the localised goal name and
   the "met" line after 7, the "not met" line for an open goal.
9. *Command.* Through `IConsoleHost.ExecuteCommand` (as `ForceMapTest` does):
   `stationgoal send StationGoalRainyDayFund` assigns that goal and puts one `StationGoalDirective` in the history;
   `stationgoal send StationGoalFullOrderBook` deletes the first goal entity, assigns the new one, leaves one rule in
   the history and grows the fax queue by one; `stationgoal clear` leaves no assigned goal while
   `GetRoundGameRules(StationGoalDirective)` still has one entry; `stationgoal send NotAGoal` assigns nothing.

**`StationGoalConditionTest`**
1. *Items sold, recursion and stacks.* Assign Hard Currency. Spawn `CrateGenericSteel`, insert a `SheetUranium` stack
   (read its `StackComponent.Count`) and one unrelated item; raise
   `new EntitySoldEvent(new HashSet<EntityUid> { crate }, station)` by ref, broadcast. Assert `Sold` equals the stack
   count. Raise it again with a different station uid: unchanged. Sell an `IngotGold` stack: unchanged.
2. *Whitelist and blacklist.* Assign Midnight Buffet; sell a crate with `FoodBreadPlain` and `FoodBreadPlainSlice`:
   `Sold == 1`.
3. *Gas.* Assign Rare Air; spawn `TritiumCanister`, read `Air.GetMoles(Gas.Tritium)` (assert above zero), add some
   `Gas.Oxygen`; sell: `Sold` equals the tritium moles only.
4. *Technologies.* Spawn `ResearchAndDevelopmentServer` on the grid before assigning Midnight Oil; unlock two
   technologies through the research system's public API; the progress entry reports 2. Delete the server: still 2.
5. *Exosuits.* Spawn `MechRipley` before assigning Iron Watch (must not count); spawn a second `MechRipley` and a
   `MechVim` afterwards: value 1. Break the counted one with `MechSystem.BreakMech`: value 0.
6. *Power.* Spawn `MachinePowerTransmissionLaser`, assign Operation Lighthouse, raise `TotalEnergy` by 1e9: progress
   reports 1e9; ask again: still 1e9.
7. *Target scaling.* `ResolveTarget({ base: 6, perPlayer: 0.15, max: 14 }, crew)` gives 6 at 0 crew, 9 at 20, 14 at
   200; with difficulty 0.5 at 20 crew gives 5; a target that would round to 0 gives one step.

### 4.2 Existing tests that exercise the feature

| Test | What it does with our content |
|---|---|
| `EventSchedulerTest.TestEventScheduler` (`Tests/GameRules/EventSchedulerTest.cs`; one case per prototype with `StationEvent`) | Asserts the event cannot be built now with one player, can be built at minute 15 with 5 players, is the one picked, `StartGameRule` returns true, and after one run cannot be built again (`maxOccurrences: 1`). Our `Started` runs on the test map: no bank, so it takes the "nothing possible" path and must log no error and must not end the rule. |
| `StartEndGameRulesTest.TestAllConcurrent` | Starts every game rule at once on the test map, ticks three times, ends them all. Covers `Started`, `ActiveTick` and ending. |
| `SecretPlusTest.ValidateChaosScores` (`Tests/_Goobstation/SecretPlus/`) | Every rule reachable from a Secret+ table needs a non-null `chaosScore`; ours is 0. |
| `PrototypeSaveTest` | Spawns the rule, paper, fax and every goal and requires the saved components to equal the prototype. All our components are passive data with default-valued state. |
| Entity spawn/delete sweeps | Goals, paper and fax are spawned and deleted in isolation. |
| `EntityPrototypeLocalizationTest` | Our YAML names are plain strings, not locale ids. |
| `GuideEntryPrototypeTests.Validate` | Parses the new guidebook page on the client. |
| YAML linter | Validates the nested selectors, `duration: null`, the `LocId` / `ProtoId` / `EntProtoId` fields and the static prototype ids in the C#. |

---

## 5. Implementation plan (each step builds and can be merged alone)

1. **Skeleton.** `StationGoalCVars`; `StationGoalRuleComponent`, `StationGoalComponent`, the two markers;
   `StationGoalRuleSystem` with no overrides; `station_goals.yml` (table + rule), `categories.yml`, paper and fax
   prototypes, `BaseStationGoal`; the two nested-selector lines; the locale keys those need. Run the YAML linter,
   `EventSchedulerTest`, `StartEndGameRulesTest`, `SecretPlusTest`, `PrototypeSaveTest`.
2. **Core.** `StationGoalTarget`, `StationGoalEvents`, `StationGoalSystem` (enumerate, crew count, pick, assign,
   `SendGoal`, `IssueFromRule` without paper); counter condition with only `StationFunds`; goal
   `StationGoalRainyDayFund`. Add `StationGoalPrototypeTest`, rule test 3.
3. **Delivery.** Paper text, fax targeting with fallback, announcements, examine. Rule tests 1, 5, 6.
4. **Evaluation.** `Evaluate`, `Complete`, reward, round-end text, difficulty and reward CVars. Rule tests 7, 8 and
   condition test 7.
5. **Remaining counters** (`Technologies`, `CargoBounties`, `SalvageJobs`) and goals 1, 5, 7. Condition test 4.
6. **Sales conditions** (items, gas) and goals 4, 8, 9, 10, 11. Condition tests 1-3.
7. **Power and exosuits** conditions and goals 2, 3. Condition tests 5, 6.
8. **Safety net** and its CVars. Rule tests 2, 4.
9. **Admin command** (thin wrapper over `SendGoal`, `Withdraw`, `Deliver`, `GetProgress`) and its locale. Rule test 9.
10. **Guidebook** entry, page and the `command.yml` child.
11. **Full pass**: YAML linter and the whole integration suite; then a played round per scheduler family (Secret+,
    Game Director) with `stationevents.debug_speedup` to watch the event fire once, and calibration of the targets.

If the owner chooses "role-play only" for the tracking decision, steps 4 to 7 and the status strip are skipped and the
goal prototypes keep only the `StationGoal` component (the paper then lists the briefing without numbers).

---

## 6. Risks

1. **Game Director rarely picks calm events**, and the other schedulers pick the goal in only a minority of rounds
   (3.1). Without the safety net many rounds have no goal.
2. **Target numbers are estimates** sized from prototype data (bounty rewards with a median near 3100 credits,
   salvage jobs at 7500, the laser's 1 MW minimum output, passive income of 7200 credits an hour, 11 salvage jobs) and
   not from play. Operation Lighthouse, Rare Air and Hard Currency are the least certain. The difficulty CVar and the
   YAML targets exist for tuning.
3. **The existing event tests run our code on a bare map.** Any error log, exception or self-ending during `Started`
   fails `EventSchedulerTest` / `StartEndGameRulesTest`.
4. **Sale goals: confirm in play** that produce, whole dishes, Lavaland trophies and a gas canister each sell on the
   trade station pallets (non-zero price) and are counted, loose and crated.
5. **Buy-and-sell-back.** Any future cargo product that contains a counted item reopens the exploit closed in 2.10;
   whoever adds cargo products or sale goals must re-check.
6. **A goal can become impossible after it is issued.** It stays open and ends "not met"; admins can replace it.
7. **Photocopies.** Fax copies keep the prototype. Goob's separate photocopier, if any, was not examined; plain-paper
   copies would simply lack the status strip.
8. **Upstream merges.** Three small edits in official files (two table lines, one guidebook child), each a single
   marked addition at the end of a list.
9. **Player count sources differ.** Basic schedulers count connected players, the director counts players in game,
   goal eligibility counts living crew with a job. A goal can be skipped as unstaffed on a server that looks populated.
10. **Disabled by CVar.** With `enabled` false a scheduler can still pick the event once and get nothing for that
    roll. To remove it from the schedulers entirely, add `StationGoalDirective` to the ignored-rules CVar instead.
11. **Access analyzer.** The counters read fields of components restricted with `[Access]`. Reads are permitted; if
    the analyzer objects to a particular expression, copy the value through the owning system's public API instead.
12. **`cleargamerules` mid-round** ends the goal rule: evaluation stops (the verdict still prints at round end). An
    admin can `stationgoal send` again; the old rule entity still has `Issued`, so the goal is re-attached to it but
    is no longer ticked. Acceptable for an admin-only command; if it matters, `SendGoal` can re-add
    `GameRuleComponent`-less handling later.

---

## 7. Owner decisions

Each answer maps to a value that already exists in the design.

1. **`frequency` - How often should a station goal turn up?** (It can never happen more than once in a round.)
   - *Every round* - every round with enough crew and an event scheduler gets exactly one goal at an unpredictable
     time: schedulers may roll it, and a safety net fires it if they have not by a randomly chosen minute.
     **(recommended)**
   - *Left to chance* - a goal appears only when a scheduler happens to roll it: roughly one round in three within
     the first hour, fewer under Goob's Game Director mode.
   - *Rare treat* - low weight and no safety net: most rounds have no goal.
   Applied by: `graveshift.station_goal.guarantee` (true / false / false) and the event's `weight` (20 / 20 / 5).

2. **`timing` - How far into the round may the goal arrive?**
   - *Early* - from minute 10, by minute 25 at the latest.
   - *Middle* - from minute 15, by minute 45 at the latest. **(recommended)**
   - *Late* - from minute 30, by minute 60 at the latest.
   Applied by: the event's `earliestStart` and the two `guarantee_*_minutes` CVars (the "latest" minute only exists
   with the safety net on).

3. **`min_crew` - How many players must be online before a goal can be issued?** 5 **(recommended)** / 10 / 20.
   Applied by: the event's `minimumPlayers`.

4. **`tracking` - Should the game measure the goal, or is it a role-play document only?**
   - *Tracked by the game* **(recommended)** / *Role-play only*.
   Applied by: implementing or skipping plan steps 4 to 7.

5. **`reward` - What does the crew get for meeting the goal?** (Failing never costs anything.)
   - *Recognition only* (0) / *15000 credits* **(recommended)** / *40000 credits*.
   Applied by: `graveshift.station_goal.reward_credits`.

6. **`visibility` - Who learns about the goal, and where does the paper print?**
   - *Announce to everyone, paper at the Captain's fax* **(recommended)** / *Paper only, vague announcement* /
     *Announce to everyone, paper at every fax*.
   Applied by: `announceDetails` and `delivery` on the `StationGoalRule` component of `StationGoalDirective`.

7. **`difficulty` - How demanding should goals be?** Relaxed (x0.6) / Moderate (x1.0) **(recommended)** /
   Demanding (x1.5). Applied by: `graveshift.station_goal.difficulty`.

---

## 8. Defaults chosen (owner can change later)

- Player-facing term "station goal"; the document is a "station goal directive"; folder and ids `StationGoal...`.
- One goal per round, for one station; no immediate repeat of last round's goal.
- Event: weight 20, earliest start 15 min, minimum 5 players, not once evacuation can no longer be recalled, chaos
  score 0, type Neutral, no start delay, stays active for the round.
- Safety net: minute rolled in 25-45 (scaled by `stationevents.debug_speedup`), checked every 15 s, only when an event
  scheduler rule is active, keeps trying until the round ends.
- Targets scale with living crew between a floor and a cap (table in 2.10); progress evaluated every 10 s; completion
  latches.
- Reward 15000 credits (about five typical cargo bounties, two salvage jobs); to the Science / Engineering / Service
  account for single-department goals, otherwise split with the station's normal distribution; no Goobcoins; no
  penalty for failing.
- Paper goes to marked faxes and nuke-code faxes (the Captain's), else one random station fax; announcement to
  everyone in the round with name and summary.
- The directive is locked and carries the Central Command stamp; copies are allowed.
- Goal weights 1.0, except 0.6 for Rainy Day Fund.
- Sale goals count nothing Cargo can order: Hard Currency = uranium, diamond, bananium; Midnight Buffet = bread,
  cake, soup (no slices); refined gases = tritium, frezon, BZ, healium, nitrium, pluoxium.
- Exosuit goal ignores Vim and H.A.M.T.R. units and exosuits that existed before the directive.
- Everything is measured from the moment the directive arrives.
- Admin command `stationgoal send|status|resend|clear` with flag Fun; a named goal skips requirement checks; sending
  while a goal exists replaces it.
- CVar prefix `graveshift.station_goal.`.

---

## 9. Changes from the draft

Corrections of fact (checked against the code at HEAD):

1. **`FaxMachineCaptain` already has `receiveNukeCodes: true`.** The draft's edit to `fax_machine.yml` (adding a
   marker component to the Captain's fax) was unnecessary. Delivery now targets marked faxes **or** nuke-code faxes;
   the official file is not touched (three edits to existing files instead of four).
2. **`StationEventSystem<T>` and `GameRuleSystem<T>` are in Content.Shared now**, and already provide `ChatSystem`,
   `Station`, `AdminLogManager`, `GameTicker`, `Timing`, `RobustRandom`. The draft described them as server classes.
   Added the consequences that matter: ending a rule removes `GameRuleComponent`, and the round history skips deleted
   rule entities, so the rule entity must never be deleted.
3. **"Crate them before they go on the pallet" was wrong.** Loose goods on sale pallets are sold and listed in
   `EntitySoldEvent.Sold`; only the crate-content case needs the child recursion. Wording and locale fixed.
4. **Buy-and-sell-back exploit missed.** Gold, silver and plasma crates and pizza crates are cargo products, so the
   draft's Hard Currency and Midnight Buffet could be met by ordering goods and selling them back for the reward.
   Hard Currency now counts uranium, diamond and bananium only; Midnight Buffet drops pizza and pie. The rule is
   written down for future goals.
5. **Passive income missed.** The station earns about 7200 credits an hour by itself; the draft's low-population
   Rainy Day Fund target (+8000 + 600 per crew) could be met by waiting. Raised to +15000 + 500 per crew.
6. **Technology prototype count** is about 110, not 108 (no design impact).
7. **Dynamic preset:** the draft's conclusion was right; added the reason the goal must stay out of `DynamicRule`'s
   own table (`MaxRuleOccurenceCondition` only counts rules that still have a `GameRuleComponent`).
8. **Rough odds added** for the frequency decision (weight share per scheduler table), which the draft asserted
   without numbers.

Design changes (simpler, or safer):

9. **The rule no longer ends when the goal is met.** Ending it made each later admin `send` create another rule
   entity, another goal and a second round-end block. One rule per round now holds the goal; replacement and
   withdrawal reuse it; an `Issued` flag keeps any extra rule inert whatever path started it.
10. **Safety net only runs when an event scheduler rule is active**, so sandbox and scheduler-less presets do not
    get a goal out of nowhere; the "give up" timer and its CVar were removed (it now keeps checking cheaply).
11. **Removed Goobcoin rewards** (and the dependency on the currency manager): a persistent-currency payout in most
    rounds is an economy risk for no gameplay gain. The reward decision now offers credit amounts only.
12. **Removed the `tracked` CVar.** Whether the game tracks goals is an owner decision that decides whether the
    tracking code is written at all, not a runtime switch.
13. **Removed "Everyone Clocks Out"** and all round-end-judged machinery (`JudgedAtRoundEnd`, `Judged`, special
    examine and reward text): the only goal needing it, with a data source that could not be confirmed by reading.
    Removed the two spare goals, the xenobiology counter and `MaxPlayers` (unused).
14. **Medical goal:** considered at the task's suggestion and rejected with reasons (2.10).
15. **Tests:** four files merged into three; the command test now also asserts that withdrawing keeps the rule in the
    round history.
16. **Owner decisions cut from eight to seven:** "scale targets with crew" is now a default (a fixed target is never
    right for both a quiet night and a full server); the rest are shorter.
17. **Risks added:** access-analyzer note for `[Access]`-restricted data components, `cleargamerules` behaviour,
    future cargo products reopening the sell-back exploit.

Draft claims that were checked and stand: `CanRun` counts from the round history; the table nesting that makes one
line in `BasicCalmEventsTable` reach basic, ramping, Secret+, lowpop and Game Director; `SecretPlusTest` needing a
non-null chaos score; `EventSchedulerTest` and `StartEndGameRulesTest` behaviour; the `FaxPrintout` constructor,
`FaxSystem.Receive`, copy/send keeping the prototype id; `EntitySoldEvent`; `PTLComponent.TotalEnergy` growing only in
`SellPower`; bounty history, salvage job and bank data fields; all cited stack, entity, job, department, account and
gas ids; `LocalizedEntityCommands` and the `Fun` flag; the CVar location precedent; the guidebook registration; the
maps without a Captain's fax (`lambda.yml`, `reach.yml`).

Memory: the read-only memory store was empty; nothing in this design comes from it.
