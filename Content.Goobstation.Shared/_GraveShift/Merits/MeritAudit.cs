// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// The auditor's handheld terminal. It answers only to an inspector who arrived in the role.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class MeritAuditTerminalComponent : Component
{
    /// <summary>
    /// How long the terminal takes to print a document.
    /// </summary>
    [DataField]
    public TimeSpan PrintDelay = TimeSpan.FromSeconds(3);
}

[Serializable, NetSerializable]
public enum MeritAuditTerminalUiKey : byte
{
    Key,
}

/// <summary>
/// What an auditor may report about a department.
/// </summary>
[Serializable, NetSerializable]
public enum MeritAuditOutcome : byte
{
    Clean,
    Minor,
    Serious,
    Obstructed,
    Impossible,
}

/// <summary>
/// The shortest and longest text of a report, after trimming.
/// </summary>
public static class MeritAuditText
{
    public const int MinLength = 40;
    public const int MaxLength = 1000;
}

/// <summary>
/// A report waiting for its verdict.
/// </summary>
[Serializable, NetSerializable]
public readonly record struct MeritAuditPending(string Department, TimeSpan VerdictAt);

/// <summary>
/// Client to server: the window was opened and asks what it may show.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritAuditRefreshMessage : BoundUserInterfaceMessage;

/// <summary>
/// Client to server: order the next audit.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritAuditStartMessage : BoundUserInterfaceMessage;

/// <summary>
/// Client to server: file the report on the open audit.
/// </summary>
[Serializable, NetSerializable]
public sealed class MeritAuditReportMessage(MeritAuditOutcome outcome, string text) : BoundUserInterfaceMessage
{
    public readonly MeritAuditOutcome Outcome = outcome;
    public readonly string Text = text;
}

/// <summary>
/// Server to the one player looking at the terminal. Someone who is not the auditor is told that and
/// nothing else.
/// </summary>
/// <param name="Department">The department of the open audit, null when none is open.</param>
/// <param name="ReportFrom">The game time from which its report may be filed.</param>
/// <param name="Message">The answer to the last request, empty for none.</param>
[Serializable, NetSerializable]
public sealed class MeritAuditStatusMessage(
    bool authorised,
    string? department = null,
    TimeSpan reportFrom = default,
    int auditsLeft = 0,
    List<MeritAuditPending>? pending = null,
    string message = "") : BoundUserInterfaceMessage
{
    public readonly bool Authorised = authorised;
    public readonly string? Department = department;
    public readonly TimeSpan ReportFrom = reportFrom;
    public readonly int AuditsLeft = auditsLeft;
    public readonly List<MeritAuditPending> Pending = pending ?? new List<MeritAuditPending>();
    public readonly string Message = message;
}
