// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.Database;
using Content.Shared.Database;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits;

// What the department audit writes into the service record: the points of a verdict, the auditor's accepted
// reports and the Command point they earn. None of it uses anyone's allowance.
public sealed partial class MeritSystem
{
    // Auditors whose reward of this round is taken, or being looked at. Round state.
    private readonly HashSet<NetUserId> _auditRewarded = new();

    /// <summary>
    /// Raised before the round's antagonist undo, at the round end and again when the round is cleaned up.
    /// True when it is the clean-up.
    /// </summary>
    public event Action<bool>? RoundClosing;

    /// <summary>
    /// Everyone an audit of a department ordered now would count for: one line per account with a crew
    /// character whose job is in the department, the newest such character. The dead and the departed
    /// included.
    /// </summary>
    public List<(EntityUid Mind, NetUserId Account)> AuditMembers(ProtoId<DepartmentPrototype> department)
    {
        var members = new Dictionary<NetUserId, EntityUid>();
        foreach (var mindId in _crew.Keys)
        {
            if (!TryComp<MindComponent>(mindId, out var mind)
                || AccountOf(mind) is not { } account
                || !DepartmentsOf(mindId).Contains(department))
                continue;

            if (!members.TryGetValue(account, out var other) || IsNewerMind(mindId, other))
                members[account] = mindId;
        }

        return members.Select(pair => (pair.Value, pair.Key)).ToList();
    }

    /// <summary>
    /// Writes to the admin log for the department audit.
    /// </summary>
    public void AuditLog(LogImpact impact, string text)
    {
        AdminLog(impact, text);
    }

    /// <summary>
    /// Tells the admins about the department audit: the admin log and an admin alert in chat.
    /// </summary>
    public void AuditAlert(string text)
    {
        AlertAlways(text);
    }

    /// <summary>
    /// The points every member of an audited department gains or loses by a verdict.
    /// </summary>
    public async Task ApplyAuditVerdict(
        IReadOnlyList<(EntityUid Mind, NetUserId Account)> members,
        ProtoId<DepartmentPrototype> department,
        int amount,
        string auditor,
        string reason)
    {
        var work = new List<Task<bool>>();
        foreach (var (mind, account) in members)
        {
            work.Add(ApplyAuditPoints(mind, account, department, amount, auditor, reason));
        }

        // Once for the whole department: every rank holder's roster is built again.
        if ((await Task.WhenAll(work)).Contains(true))
            RefreshAuthorities();
    }

    /// <summary>
    /// One member's share of a verdict. A change that would move nothing leaves no line. Undone at round end
    /// for an antagonist like any other received change.
    /// </summary>
    /// <returns>Whether points moved. Never faults.</returns>
    private async Task<bool> ApplyAuditPoints(
        EntityUid memberMind,
        NetUserId account,
        ProtoId<DepartmentPrototype> department,
        int amount,
        string auditor,
        string reason)
    {
        try
        {
            var generation = _generation;
            var row = AuditRow(account, department.Id, amount, auditor, reason);
            row.Antag = AntagMark(memberMind, account);
            row.ReceiverName = EntryName(memberMind);
            row.ReceiverJob = CurrentJob(memberMind)?.Id;

            if (await _manager.Apply(row, refuseNoEffect: true) is not { Stored: true } stored)
                return false;

            var sameRound = row.RoundId == _ticker.RoundId && generation == _generation;
            if (sameRound)
                _roundRows[row.Id] = row;

            AdminLog(LogImpact.Low,
                $"Department audit: {PlayerName(account)} ({row.ReceiverName}) in {row.Department}: asked {Signed(amount)}, applied {Signed(stored.Applied)}, now {stored.Points} (entry {row.Id})");

            // The round's undo has run already: judged at once.
            if (UndoneRound == row.RoundId && ShouldUndo(row))
            {
                row.Status = (int) StandingChangeStatus.Undone;
                await UndoRows(account, new[] { row.Id }, row.RoundId);
                return true;
            }

            if (sameRound)
            {
                Gain(account, stored.Applied);
                CheckGainAlert(account);
            }

            TellAuditChange(account, row, stored.Applied, stored.Points);
            return true;
        }
        catch (Exception e)
        {
            Log.Warning($"Could not finish an audit change for {account}: {e}");
            return false;
        }
    }

    private void TellAuditChange(NetUserId account, StandingChange row, int applied, int points)
    {
        if (!_player.TryGetSessionById(account, out var session))
            return;

        Tell(session,
            Loc.GetString("merits-audit-notice",
                ("department", DepartmentName(row.Department)),
                ("amount", Signed(applied)),
                ("reason", row.Reason),
                ("points", points)));
        SendState(session);
    }

    /// <summary>
    /// Records an accepted report on the auditor's account and pays the reward when one is due: a Command
    /// point for every so many accepted reports on record, at most once a round. The reward line points at
    /// the report that completed it, which is what tells it apart from a member's verdict line.
    /// </summary>
    public async Task RecordAuditReport(NetUserId auditor, string name, string reason, string rewardReason)
    {
        var generation = _generation;
        var claimed = false;
        try
        {
            var report = AuditRow(auditor, MeritMath.CommandDepartment, 0, name, reason);
            report.Kind = (int) StandingChangeKind.AuditReport;

            if ((await _manager.Apply(report))?.Id == null)
            {
                AdminLog(LogImpact.Medium, $"An accepted audit report of {PlayerName(auditor)} could not be stored");
                return;
            }

            // A round that was cleaned up in the meantime must not take the next round's reward.
            if (generation != _generation || !(claimed = _auditRewarded.Add(auditor)))
                return;

            if (!await PayAuditReward(auditor, name, rewardReason, report))
                Release();
        }
        catch (Exception e)
        {
            Log.Warning($"Could not finish an audit report of {auditor}: {e}");
            Release();
        }

        void Release()
        {
            if (claimed && generation == _generation)
                _auditRewarded.Remove(auditor);
        }
    }

    /// <returns>Whether a reward line was stored.</returns>
    private async Task<bool> PayAuditReward(NetUserId auditor, string name, string rewardReason, StandingChange report)
    {
        if (!await RewardDue(auditor, report.RoundId))
            return false;

        var reward = AuditRow(auditor, MeritMath.CommandDepartment, 1, name, rewardReason);
        reward.RoundId = report.RoundId;
        reward.RelatedId = report.Id;

        if (await _manager.Apply(reward) is not { Stored: true } stored)
            return false;

        AdminLog(LogImpact.Low,
            $"Department audit: {PlayerName(auditor)} earned a Command point for accepted reports, now {stored.Points} (entry {reward.Id})");

        if (_player.TryGetSessionById(auditor, out var session))
            SendState(session);

        return true;
    }

    private async Task<bool> RewardDue(NetUserId auditor, int roundId)
    {
        var rows = await _manager.GetEntriesOffline(auditor);
        var counted = rows.Where(row => row.Status != (int) StandingChangeStatus.Voided).ToList();

        var reports = counted.Count(row => row.Kind == (int) StandingChangeKind.AuditReport);
        var rewards = counted
            .Where(row => row.Kind == (int) StandingChangeKind.Audit && row.RelatedId != null)
            .ToList();

        return rewards.All(row => row.RoundId != roundId)
               && StandingMath.RewardDue(reports, rewards.Count, _cfg.GetCVar(MeritCVars.AuditReportsPerPoint));
    }

    /// <summary>
    /// A row written by Central Command, under the auditor's character name.
    /// </summary>
    private StandingChange AuditRow(NetUserId receiver, string department, int amount, string auditor, string reason)
    {
        return new StandingChange
        {
            ReceiverUserId = receiver.UserId,
            AuthorUserId = null,
            Department = department,
            Amount = amount,
            Kind = (int) StandingChangeKind.Audit,
            Status = (int) StandingChangeStatus.Applied,
            Reason = Truncate(reason, MeritMath.MaxReasonLength),
            AuthorName = Truncate(auditor, MaxNameLength),
            RoundId = _ticker.RoundId,
            IssuedAt = DateTime.UtcNow,
        };
    }

    /// <summary>
    /// Whether a change received now by this mind is to be undone at round end. Decided at once, written
    /// with the row, never sent to a client.
    /// </summary>
    private bool AntagMark(EntityUid mindId, NetUserId account)
    {
        return _cfg.GetCVar(MeritCVars.AntagUndo) switch
        {
            "while_antag" => TryComp<MindComponent>(mindId, out var mind) && HasCountedAntagRole(mindId, mind),
            "whole_round" => _antagAccounts.Contains(account),
            _ => false,
        };
    }
}
