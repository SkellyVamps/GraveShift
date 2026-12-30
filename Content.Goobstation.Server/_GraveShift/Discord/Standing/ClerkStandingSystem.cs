// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Linking;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.Roles;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Standing;

/// <summary>
/// Hands out the roles for standing points and command jobs, and posts who has earned a high one.
/// </summary>
/// <remarks>
/// Nothing is looked at while a round is running or its points are not settled: roles would show who got points, and so who was an
/// antagonist. Only the round's end tells. This file knows when to compare, the other part does it.
/// </remarks>
public sealed partial class ClerkStandingSystem : EntitySystem
{
    /// <summary>
    /// How long the next lobby waits for the word that the last round is settled. It never comes if the database failed.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromMinutes(2);

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private ClerkLinkSystem _links = default!;
    [Dependency] private MeritSystem _merits = default!;
    [Dependency] private MeritManager _records = default!;
    [Dependency] private MeritGateSystem _gates = default!;
    [Dependency] private ServerGameTicker _ticker = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    /// <summary>
    /// The last round that has begun, and the last one whose points are final or were waited for long enough. 0 for none since the start.
    /// </summary>
    private int _played;
    private int _settled;

    private DateTimeOffset _lobbySince;

    /// <summary>
    /// After a round, when its roles and posts are done, whether they worked or not: the number of the round, and what it moved for
    /// each account and department. Private messages come here, so that nobody reads about points before their role is there.
    /// </summary>
    public event Func<int, IReadOnlyDictionary<NetUserId, Dictionary<string, int>>, Task>? RoundDone;

    public override void Initialize()
    {
        base.Initialize();

        _retry = new ClerkRetry(_clerk);
        _cleaning = new ClerkRetry(_clerk);
        AddRoles();
        _clerk.AddChannel(ClerkCVars.StandingChannel,
            ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages,
            Loc.GetString("clerk-feature-standing"));

        _clerk.BecameReady += OnReady;
        _clerk.RolesMade += OnRolesMade;
        _clerk.MemberChanged += OnMemberChanged;
        _clerk.Heartbeat += OnHeartbeat;
        _links.LinksChanged += OnLinksChanged;
        _merits.RoundSettled += OnRoundSettled;
        _records.RecordChanged += OnRecordChanged;
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnRunLevelChanged);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _clerk.BecameReady -= OnReady;
        _clerk.RolesMade -= OnRolesMade;
        _clerk.MemberChanged -= OnMemberChanged;
        _clerk.Heartbeat -= OnHeartbeat;
        _links.LinksChanged -= OnLinksChanged;
        _merits.RoundSettled -= OnRoundSettled;
        _records.RecordChanged -= OnRecordChanged;
    }

    /// <summary>
    /// Names all roles for "/clerk roles" and "/clerk check".
    /// </summary>
    private void AddRoles()
    {
        if (ProtoMan.TryIndex(MeritMath.Rules, out var rules))
        {
            foreach (var id in rules.Departments)
            {
                var department = ProtoMan.TryIndex(id, out var proto) ? Loc.GetString(proto.Name) : id.Id;
                for (var rank = 1; rank <= StandingRoles.Ranks.Count; rank++)
                {
                    _clerk.AddRole(StandingRoles.RankKey(id, rank), Loc.GetString($"clerk-standing-role-{rank}", ("department", department)));
                }
            }
        }

        foreach (var job in StandingRoles.CommandJobs)
        {
            if (ProtoMan.TryIndex<JobPrototype>(job, out var proto))
                _clerk.AddRole(StandingRoles.CommandKey(job), Loc.GetString("clerk-standing-role-command", ("job", proto.LocalizedName)));
        }
    }

    /// <summary>
    /// Compares the roles of everybody with the database, at the latest when the round is over.
    /// </summary>
    /// <remarks>
    /// The task can take minutes, since roles change slowly, so do not wait for it in a handler. It also ends early if a round is running.
    /// </remarks>
    public Task CompareAll()
    {
        _everybody = true;
        return Run();
    }

    /// <summary>
    /// Compares the roles of one person with the database, at the latest when the round is over.
    /// </summary>
    /// <inheritdoc cref="CompareAll" path="/remarks"/>
    public Task Compare(ulong discord)
    {
        _people.Add(discord);
        return Run();
    }

    #region When to compare

    /// <summary>
    /// Whether no round is running and the points of the last one are final.
    /// </summary>
    private bool IsBetweenRounds => _ticker.RunLevel != GameRunLevel.InRound && _settled == _played && !_merits.IsSettling;

    /// <summary>
    /// Whether the present standing points may be shown to others: no round is running, and antagonists have lost what they got. At all
    /// other times use <see cref="GetCountedStanding"/>.
    /// </summary>
    public bool PointsAreFinal => IsBetweenRounds && _cleaned == _ticker.RoundId;

    /// <summary>
    /// Whether roles may be compared at this moment. While the service record is switched off, all roles stay as they are.
    /// </summary>
    private bool MayCompare => _clerk.State == ClerkState.Ready && _cfg.GetCVar(MeritCVars.Enabled) && IsBetweenRounds;

    private void OnRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New == GameRunLevel.InRound)
        {
            _played = _ticker.RoundId;
            _uncounted.Add(_ticker.RoundId);
        }
        else if (args.New == GameRunLevel.PreRoundLobby)
            _lobbySince = _clerk.Clock.GetUtcNow();
    }

    private void OnRoundSettled(int round, IReadOnlyDictionary<NetUserId, Dictionary<string, int>> sums)
    {
        _uncounted.Remove(round);
        if (round == _played)
            _settled = round;

        if (_clerk.State == ClerkState.Off)
            return;

        _clerk.Hand(() =>
        {
            _rounds.Enqueue((round, sums));

            // A lobby that still has the number of the old round is just being made. The game waits for the database then, and lets this
            // work run in the middle of it. So after "restart now" the heartbeat goes on.
            return _ticker.RunLevel == GameRunLevel.PreRoundLobby && _ticker.RoundId == round ? Task.CompletedTask : Start();
        });
    }

    private void OnRecordChanged(NetUserId account)
    {
        // Only noted, also in a round. The heartbeat or the end of the round looks at it.
        if (_clerk.State != ClerkState.Off)
            _accounts.Add(account);
    }

    private Task OnReady()
    {
        // Anything can have happened while the bot was away.
        _retry.Worked();
        _everybody = true;
        return Start();
    }

    private Task OnRolesMade()
    {
        _everybody = true;
        return Start();
    }

    private async Task OnMemberChanged(ClerkMemberChange change)
    {
        if (change.Kind != ClerkMemberChangeKind.Joined)
            return;

        try
        {
            // Discord took their roles when they left, so without a link there is nothing to do. A crowd of strangers must not keep
            // the players waiting.
            if (await _db.GetMainDiscordLinkAsync(change.User) == null)
                return;
        }
        catch
        {
            _people.Add(change.User);
            throw;
        }

        _people.Add(change.User);
        await Start();
    }

    private Task OnHeartbeat()
    {
        var now = _clerk.Clock.GetUtcNow();
        if (_ticker.RunLevel == GameRunLevel.PreRoundLobby
            && _settled != _played
            && !_merits.IsSettling
            && now - _lobbySince >= SettleTime)
        {
            _settled = _played;
            _everybody = true;
        }

        if (now >= _nextEverybody)
            _everybody = true;

        if (_rounds.Count > 0 || MayCompare && !PointsAreFinal && !_cleaning.IsPause)
            return Start();

        return _retry.IsPause || !_everybody && _people.Count == 0 && _accounts.Count == 0 ? Task.CompletedTask : Start();
    }

    private async Task OnLinksChanged(ClerkLinkChange change)
    {
        if (_clerk.State == ClerkState.Off)
            return;

        // Also after the end of a link, in case taking the roles does not work now.
        _people.Add(change.Discord);
        if (change.Kind == ClerkLinkChangeKind.Unlinked)
        {
            _clerk.Hand(() =>
            {
                _ = TakeNow(change.Discord);
                return Task.CompletedTask;
            });
            return;
        }

        _clerk.Hand(Start);
        if (change.Kind == ClerkLinkChangeKind.Linked
            && _cfg.GetCVar(MeritCVars.Enabled)
            && !IsBetweenRounds
            && await HasRoles())
            change.Notes.Add(Loc.GetString("clerk-standing-after-round"));
    }

    /// <summary>
    /// Lets the comparison run by itself. Nobody waits for it, because roles go through one slow queue.
    /// </summary>
    private Task Start()
    {
        _ = Run();
        return Task.CompletedTask;
    }

    #endregion

    /// <summary>
    /// Tells the others about the rounds whose roles are done.
    /// </summary>
    private void TellRounds()
    {
        while (_rounds.TryDequeue(out var done))
        {
            foreach (var handler in RoundDone?.GetInvocationList() ?? [])
            {
                // Each on its own, so that an error in one does not stop the others.
                _clerk.Hand(() => ((Func<int, IReadOnlyDictionary<NetUserId, Dictionary<string, int>>, Task>) handler)(done.Round, done.Sums));
            }
        }
    }
}
