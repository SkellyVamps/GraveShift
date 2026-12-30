// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.Server._GraveShift.Discord;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Server._GraveShift.Discord.Updates;

// What the cards say. Changes, branch and commit come from the signed file only, never from the text of the release on GitHub. They are
// still text of others here: no formatting, no links, no pings, and cut to length.
public sealed partial class ClerkUpdateSystem
{
    // Discord allows 1024 for a field, 4096 for the text and 6000 for everything together.
    private const int MaxField = 1000;
    private const int MaxState = 1500;
    private const int MaxChange = 220;
    private const int MaxChanges = 8;

    [Dependency] private IConfigurationManager _cfg = default!;

    /// <param name="state">Said in place of the state in the report.</param>
    private ClerkPost Build(UpdateVersion version, UpdateOverview overview, UpdateReport? report, string? state = null)
    {
        var text = new StringBuilder(Safe(state ?? StateText(version, overview, report), MaxState));
        if (state == null && report?.Warning is { } warning)
            text.Append("\n\n").Append(Loc.GetString("clerk-update-careful", ("text", Safe(warning, MaxState))));

        var fields = new List<ClerkField>();
        var isRunning = version == overview.Running;
        if (!isRunning && overview.Running is { } running)
            Add("clerk-update-field-running", Safe(running.ToString()), true);

        var release = report?.Release;
        if (release != null)
            Add("clerk-update-field-download", Loc.GetString("clerk-update-size", ("mb", (release.Size / 1_000_000).ToString())), true);
        if (report?.Approval is { } approval)
        {
            Add("clerk-update-field-approved",
                Loc.GetString("clerk-update-approver",
                    ("name", Safe(approval.By.Name, 300)),
                    ("kind", approval.By.Kind.ToString()),
                    ("time", ClerkText.Time(approval.At))),
                false);
        }

        if (release != null)
            Add("clerk-update-field-changes", ChangesText(report!.Changes), false);
        if (report?.Database is { } database)
            Add("clerk-update-field-database", Safe(_updates.DatabaseText(database), MaxField), false);
        if (report?.NewSettings is { Count: > 0 } settings)
            Add("clerk-update-field-settings", Loc.GetString("clerk-update-settings", ("settings", Safe(string.Join(", ", settings), 700))), false);

        var info = release?.Info ?? (isRunning ? overview.RunningInfo : null);
        if (info != null)
            Add("clerk-update-field-built", Safe(_updates.BuiltFromText(info), MaxField), false);

        return new ClerkPost
        {
            Embeds =
            [
                new ClerkEmbed
                {
                    Title = Loc.GetString(IsNewer(version, overview) ? "clerk-update-title-new" : "clerk-update-title", ("version", version.ToString())),
                    Text = text.ToString(),
                    Color = ColorOf(report?.Step),
                    Fields = fields,
                },
            ],
            Buttons = state == null ? MakeButtons(version, overview, report) : [],
        };

        void Add(string name, string value, bool inline) => fields.Add(new ClerkField(Loc.GetString(name), value, inline));
    }

    private ClerkPost BuildMoved(UpdateVersion version, ulong channel)
    {
        return new ClerkPost
        {
            Embeds =
            [
                new ClerkEmbed
                {
                    Title = Loc.GetString("clerk-update-title", ("version", version.ToString())),
                    Text = Loc.GetString("clerk-update-moved", ("channel", ClerkText.Channel(channel))),
                },
            ],
        };
    }

    private List<ClerkButton> MakeButtons(UpdateVersion version, UpdateOverview overview, UpdateReport? report)
    {
        var buttons = new List<ClerkButton>();
        if (report is { CanInstall: true, Problem: null, Release: not null })
        {
            buttons.Add(new ClerkButton(ClerkId.Make(InstallButton, version.ToString()),
                Loc.GetString("clerk-update-install"),
                report.Warning == null ? ClerkButtonStyle.Green : ClerkButtonStyle.Red));
        }

        if (report is { CanCancel: true })
            buttons.Add(new ClerkButton(ClerkId.Make(CancelButton, version.ToString()), Loc.GetString("clerk-update-cancel")));

        // Between two commits, because a tag on GitHub can be moved. Both were checked to be 40 hex digits.
        if (report?.Release?.Info.Commit is { } commit && overview.RunningInfo?.Commit is { } from && from != commit)
        {
            buttons.Add(new ClerkButton(string.Empty, Loc.GetString("clerk-update-link"))
            {
                Url = $"https://github.com/{SignedRelease.Repository}/compare/{from}...{commit}",
            });
        }

        return buttons;
    }

    private string StateText(UpdateVersion version, UpdateOverview overview, UpdateReport? report)
    {
        if (!IsNewer(version, overview))
            return report?.Text ?? Loc.GetString("clerk-update-older", ("running", overview.Running?.ToString() ?? string.Empty));

        // Whatever became of it before, it can't be installed now.
        var why = overview.Off is { } off
            ? _updates.OffText(off)
            : overview.LastCheck != null && report is (null or { Release: null, Problem: null, Approval: not { IsActive: true } })
                ? Loc.GetString("clerk-update-gone")
                : null;
        if (why == null)
            return report?.Text ?? string.Empty;
        return report?.Approval != null ? $"{report.Text} {why}" : why;
    }

    private string ChangesText(IReadOnlyList<ReleaseChange> changes)
    {
        if (changes.Count == 0)
            return Loc.GetString("clerk-update-changes-none");

        var text = new StringBuilder();
        var shown = 0;
        foreach (var change in changes)
        {
            var line = Loc.GetString("clerk-update-change", ("type", change.Type), ("text", Safe(change.Message, MaxChange)));
            if (shown == MaxChanges || text.Length + line.Length > MaxField - 100)
                break;

            text.Append(line).Append('\n');
            shown++;
        }

        if (shown < changes.Count)
            text.Append(Loc.GetString("clerk-update-changes-more", ("count", changes.Count - shown)));
        return text.ToString().TrimEnd();
    }

    private static uint ColorOf(UpdateStep? step) => step switch
    {
        UpdateStep.New => 0x3498DB,
        UpdateStep.Approved or UpdateStep.Downloading or UpdateStep.Checking or UpdateStep.OnTrial => 0xF1C40F,
        UpdateStep.Ready or UpdateStep.Installing or UpdateStep.Installed => 0x2ECC71,
        UpdateStep.OnHold or UpdateStep.TakenBack or UpdateStep.Interrupted => 0xE67E22,
        UpdateStep.Rejected or UpdateStep.Failed or UpdateStep.NotInstalled => 0xE74C3C,
        _ => 0x95A5A6,
    };

    private static string Safe(string text, int max = ClerkText.MaxLength) => ClerkText.Cut(ClerkText.ToDiscord(ClerkText.OneLine(text)), max);

    /// <summary>
    /// What "/clerk check" says besides the channel: why nothing would come there, or why no update could be approved.
    /// </summary>
    private Task<IReadOnlyList<ClerkCheckLine>> Check()
    {
        var lines = new List<ClerkCheckLine>();
        if (!string.IsNullOrWhiteSpace(_cfg.GetCVar(UpdateCVars.Channel)) && _manager.Started)
        {
            var overview = _updates.GetOverview();
            if (overview.Off is { } off)
            {
                // Switched off on purpose is no fault.
                Add(off == UpdateOff.SwitchedOff, _updates.OffText(off));
            }
            else
            {
                Add(overview.Webhook == WebhookState.Works, _updates.WebhookText(overview.Webhook));
                if (overview.DiskLimitMb < 0)
                    Add(false, _updates.HoldText(UpdateHold.DiskLimit));
                if (overview.LastError is { } error)
                    Add(false, _updates.ErrorText(error));
            }
        }

        return Task.FromResult<IReadOnlyList<ClerkCheckLine>>(lines);

        void Add(bool fine, string text) => lines.Add(new ClerkCheckLine(fine, Loc.GetString("clerk-update-check", ("text", Safe(text)))));
    }
}
