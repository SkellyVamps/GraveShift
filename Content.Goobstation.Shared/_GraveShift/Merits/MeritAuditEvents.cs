// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// What a department inspector decided.
/// </summary>
public enum MeritAuditVerdict : byte
{
    NoFinding = 0,
    Commended = 1,
    Reprimanded = 2,
}

/// <summary>
/// The audit an inspector is conducting, as part of <see cref="MeritStateEvent"/>.
/// </summary>
/// <param name="Department">The department under audit.</param>
/// <param name="SecondsUntilVerdict">Seconds until a commendation or reprimand is possible. 0 when it is.</param>
/// <param name="Verdict">The verdict, once given.</param>
/// <param name="Affected">How many entries the verdict recorded: one for each head of the department.</param>
[Serializable, NetSerializable]
public sealed record MeritAuditData(string Department, int SecondsUntilVerdict, MeritAuditVerdict? Verdict, int Affected);

/// <summary>
/// Client to server: the inspector's verdict. The answer is a <see cref="MeritIssueResultEvent"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritAuditVerdictRequestEvent(MeritAuditVerdict verdict) : EntityEventArgs
{
    public readonly MeritAuditVerdict Verdict = verdict;
}
