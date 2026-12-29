// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// How far an approval is. The names are written into update/approvals.json, so they must stay the same.
/// </summary>
public enum ApprovalStage : byte
{
    /// <summary>Somebody has approved it. Nothing has begun.</summary>
    Approved,

    /// <summary>It is being downloaded, checked and tried, or it is on hold. There is no order for the script.</summary>
    Preparing,

    /// <summary>
    /// The order is there, or was. This is written before the order, so an approval never leads to a second one after a restart.
    /// </summary>
    Spent,

    // The end of an approval. From here nothing leads back, only a new approval.

    Installed,

    /// <summary>See <see cref="UpdateApproval.Why"/>.</summary>
    NotInstalled,
    TakenBack,
    Cancelled,

    /// <summary>A newer version was approved and is ready.</summary>
    Replaced,

    /// <summary>After a restart it was <see cref="Spent"/>, but nothing says what became of it. Staff have to approve it again.</summary>
    Interrupted,
}

public enum ApproverKind : byte
{
    /// <summary>The console of the server, or of the panel.</summary>
    Console,

    /// <summary>An admin in the game.</summary>
    Game,

    /// <summary>An admin through the Night Clerk.</summary>
    Discord,
}

/// <summary>
/// Who has approved something. Their right is asked again as long as the order waits.
/// </summary>
/// <param name="Account">Null for the console.</param>
/// <param name="Discord">Only for <see cref="ApproverKind.Discord"/>.</param>
public sealed record UpdateApprover(ApproverKind Kind, string Name, NetUserId? Account = null, ulong? Discord = null);

/// <summary>
/// One approval of one version. Never changed, only replaced by another record.
/// </summary>
public sealed record UpdateApproval
{
    public required UpdateVersion Version { get; init; }

    /// <summary>
    /// The checksum of the server zip that was approved. If the release has another one later, the approval does not count for it.
    /// </summary>
    public required string Sha256 { get; init; }

    public required UpdateApprover By { get; init; }

    /// <summary>
    /// When it was approved. It counts for <see cref="ApprovalRules.ValidFor"/>.
    /// </summary>
    public required DateTimeOffset At { get; init; }

    public required ApprovalStage Stage { get; init; }

    /// <summary>
    /// Why it was not installed: a word of start.sh, such as "copy", or one of ours. For a text see the locale files.
    /// </summary>
    public string? Why { get; init; }

    /// <summary>
    /// The version that was on trial when this was approved, if somebody has confirmed that it goes in over it. Null: a trial comes first.
    /// </summary>
    public UpdateVersion? OverTrial { get; init; }

    /// <summary>
    /// Whether it is still going to be installed.
    /// </summary>
    public bool IsActive => Stage is ApprovalStage.Approved or ApprovalStage.Preparing or ApprovalStage.Spent;
}

/// <summary>
/// All approvals that the game remembers, oldest first. At most two are active: one that is <see cref="ApprovalStage.Spent"/>, or was until
/// it was put on hold, and a newer one that will take its place when it is ready too.
/// </summary>
public sealed record ApprovalBook(ImmutableList<UpdateApproval> Approvals)
{
    public static readonly ApprovalBook Empty = new([]);

    /// <summary>
    /// The version whose order is there or on its way.
    /// </summary>
    public UpdateApproval? Spent => Approvals.LastOrDefault(a => a.Stage == ApprovalStage.Spent);

    /// <summary>
    /// The version that is being prepared or on hold, the newest if there are two.
    /// </summary>
    public UpdateApproval? Coming => Approvals.LastOrDefault(a => a.Stage is ApprovalStage.Approved or ApprovalStage.Preparing);

    /// <summary>
    /// The last approval of a version, also one that has ended.
    /// </summary>
    public UpdateApproval? Get(UpdateVersion version) => Approvals.LastOrDefault(a => a.Version == version);
}

/// <summary>
/// The rules of Docs/Designs/auto-update-technical.md, 3.4. Pure: they only make a new book out of an old one. The caller writes it with
/// <see cref="Write"/> before it does what the new book says.
/// </summary>
/// <remarks>
/// A step that the rules don't allow throws an <see cref="InvalidOperationException"/>. That is a mistake in the caller, not of a person.
/// </remarks>
public static partial class ApprovalRules
{
    /// <summary>
    /// How long an approval and its order count. The script knows the same time.
    /// </summary>
    public static readonly TimeSpan ValidFor = TimeSpan.FromDays(7);

    // The words for UpdateApproval.Why that these rules use. The script has the same ones.
    public const string TooOld = "old";
    public const string NewerInUse = "older";

    /// <summary>Not a word of the script.</summary>
    public const string WentBack = "went-back";

    private const int Format = 1;
    private const int KeepEnded = 20;
    private const int MaxName = 100;

    [GeneratedRegex(@"\A[a-z-]{1,30}\z")]
    private static partial Regex Word();

    /// <summary>
    /// Adds an approval. One that was still being prepared is cancelled by it. One whose order is there stays until the new one is ready.
    /// </summary>
    /// <param name="overTrial">See <see cref="UpdateApproval.OverTrial"/>.</param>
    public static ApprovalBook Approve(
        ApprovalBook book,
        UpdateVersion version,
        string sha256,
        UpdateApprover by,
        DateTimeOffset now,
        UpdateVersion? overTrial = null)
    {
        if (!ReleaseReader.Sha256().IsMatch(sha256))
            throw new InvalidOperationException("An approval needs a checksum.");
        if (!IsComplete(by))
            throw new InvalidOperationException("An approval needs somebody who can be asked again.");
        if (book.Spent is { } spent && spent.Version >= version)
            throw new InvalidOperationException($"{spent.Version} is ready, so {version} can't be approved.");

        var name = ClerkText.OneLine(by.Name);
        var approvals = book.Approvals
            .Select(a => a.Stage is ApprovalStage.Approved or ApprovalStage.Preparing ? a with { Stage = ApprovalStage.Cancelled } : a)
            .Append(new UpdateApproval
            {
                Version = version,
                Sha256 = sha256,
                By = by with { Name = name.Length > MaxName ? name[..MaxName] : name },
                // As it will be read from the file.
                At = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds()),
                Stage = ApprovalStage.Approved,
                OverTrial = overTrial,
            });
        return new ApprovalBook(approvals.ToImmutableList());
    }

    /// <summary>
    /// The download begins, or goes on after a restart.
    /// </summary>
    public static ApprovalBook Prepare(ApprovalBook book, UpdateVersion version)
    {
        return Change(book, version, ApprovalStage.Preparing, ApprovalStage.Approved, ApprovalStage.Preparing);
    }

    /// <summary>
    /// Everything is ready. Written before the order. An older version whose order is there is replaced by this.
    /// </summary>
    public static ApprovalBook Spend(ApprovalBook book, UpdateVersion version)
    {
        if (book.Spent is { } spent && spent.Version >= version)
            throw new InvalidOperationException($"{spent.Version} is ready, so {version} can't be.");

        book = Change(book, version, ApprovalStage.Spent, ApprovalStage.Preparing);
        return new ApprovalBook(book.Approvals
            .Select(a => a.IsActive && a.Version < version ? a with { Stage = ApprovalStage.Replaced } : a)
            .ToImmutableList());
    }

    /// <summary>
    /// The order was taken away because something is not right at the moment. Only allowed after it is really gone.
    /// </summary>
    public static ApprovalBook Hold(ApprovalBook book, UpdateVersion version)
    {
        return Change(book, version, ApprovalStage.Preparing, ApprovalStage.Spent);
    }

    /// <summary>
    /// Ends an active approval.
    /// </summary>
    /// <param name="stage">One of the stages that are an end.</param>
    public static ApprovalBook End(ApprovalBook book, UpdateVersion version, ApprovalStage stage, string? why = null)
    {
        if (stage is ApprovalStage.Approved or ApprovalStage.Preparing or ApprovalStage.Spent)
            throw new InvalidOperationException($"{stage} is no end.");

        var approval = Active(book, version);
        return new ApprovalBook(book.Approvals.Replace(approval, approval with { Stage = stage, Why = CleanWord(why) }));
    }

    /// <summary>
    /// What is true after a start of the server, from what the script has left. Approvals that are too old end here as well.
    /// </summary>
    /// <remarks>
    /// One can still be <see cref="ApprovalStage.Spent"/> afterwards: then its order is there. That only happens if the script could not do
    /// its work.
    /// </remarks>
    public static ApprovalBook AfterStart(ApprovalBook book, ScriptState state, DateTimeOffset now)
    {
        var approvals = book.Approvals
            // Only the last approval of a version can have something to do with what the script did.
            .Select(a => ReferenceEquals(a, book.Get(a.Version)) ? AfterStart(a, state, now) : a)
            .ToImmutableList();

        // The owner has gone back since the last start. Whatever else was approved before that must not go in by itself now.
        // This is only seen at the first start after it, so an approval that is given later counts.
        if (approvals.Where((a, i) => a.Stage == ApprovalStage.TakenBack && book.Approvals[i].Stage != ApprovalStage.TakenBack).Any())
            approvals = approvals.ConvertAll(a => a.IsActive ? a with { Stage = ApprovalStage.NotInstalled, Why = WentBack } : a);
        return new ApprovalBook(approvals);
    }

    private static UpdateApproval AfterStart(UpdateApproval approval, ScriptState state, DateTimeOffset now)
    {
        var version = approval.Version;
        if (state.Current == version)
        {
            // Replaced: the server was killed after the newer one was noted and before its order was written.
            return approval.IsActive || approval.Stage == ApprovalStage.Replaced
                ? approval with { Stage = ApprovalStage.Installed, Why = null }
                : approval;
        }

        var result = state.Result?.Version == version ? state.Result : null;
        var goneBack = state.Current < version
            && (result?.TakenBack == true || state.Trial == version || state.Blocked.Any(b => b.Version == version));

        if (approval.Stage == ApprovalStage.Installed)
            return goneBack ? approval with { Stage = ApprovalStage.TakenBack } : approval;

        if (!approval.IsActive)
            return approval;

        if (approval.Stage == ApprovalStage.Spent && state.Ordered != version)
        {
            if (result is { TakenBack: false })
                return approval with { Stage = ApprovalStage.NotInstalled, Why = CleanWord(result.Why) };
            if (goneBack)
                return approval with { Stage = ApprovalStage.TakenBack };
            if (state.Current > version)
                return approval with { Stage = ApprovalStage.NotInstalled, Why = NewerInUse };
            return approval with { Stage = ApprovalStage.Interrupted };
        }

        if (state.Current > version)
            return approval with { Stage = ApprovalStage.NotInstalled, Why = NewerInUse };

        return IsTooOld(approval, now) ? approval with { Stage = ApprovalStage.NotInstalled, Why = TooOld } : approval;
    }

    /// <summary>
    /// Whether an approval does not count any more, as check_order in start.sh sees it.
    /// </summary>
    public static bool IsTooOld(UpdateApproval approval, DateTimeOffset now)
    {
        // One from the future: the clock was wrong, then or now.
        return now - approval.At > ValidFor || approval.At - now > TimeSpan.FromDays(1);
    }

    private static UpdateApproval Active(ApprovalBook book, UpdateVersion version)
    {
        return book.Get(version) is { IsActive: true } approval
            ? approval
            : throw new InvalidOperationException($"{version} is not approved.");
    }

    private static ApprovalBook Change(ApprovalBook book, UpdateVersion version, ApprovalStage to, params ApprovalStage[] from)
    {
        var approval = Active(book, version);
        if (!from.Contains(approval.Stage))
            throw new InvalidOperationException($"{version} can't go from {approval.Stage} to {to}.");

        return new ApprovalBook(book.Approvals.Replace(approval, approval with { Stage = to }));
    }

    private static string? CleanWord(string? why) => why != null && Word().IsMatch(why) ? why : null;

    private static bool IsComplete(UpdateApprover by) => by.Kind switch
    {
        ApproverKind.Console => true,
        ApproverKind.Game => by.Account != null,
        ApproverKind.Discord => by.Account != null && by.Discord != null,
        _ => false,
    };

    /// <summary>
    /// Reads update/approvals.json. Null if it is damaged. Then nothing in it counts, and staff have to approve again.
    /// </summary>
    public static ApprovalBook? Read(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 8 });
            var root = document.RootElement;
            if (root.GetProperty("format").GetInt32() != Format)
                return null;

            var approvals = root.GetProperty("approvals").EnumerateArray().Select(ReadApproval).ToImmutableList();
            var active = approvals.Where(a => a.IsActive).ToList();
            var right = active.Count <= 2
                && active.Count(a => a.Stage == ApprovalStage.Spent) <= 1
                && active.DistinctBy(a => a.Version).Count() == active.Count
                && active.All(a => ReferenceEquals(a, approvals.Last(b => b.Version == a.Version)));
            return right ? new ApprovalBook(approvals) : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException
            or FormatException or OverflowException or ArgumentException)
        {
            return null;
        }
    }

    private static UpdateApproval ReadApproval(JsonElement json)
    {
        var by = new UpdateApprover(
            Name<ApproverKind>(json.GetProperty("by")),
            Text(json, "name") ?? throw new FormatException(),
            Text(json, "account") is { } account ? new NetUserId(Guid.ParseExact(account, "D")) : null,
            Text(json, "discord") is { } discord ? ulong.Parse(discord, NumberStyles.None, CultureInfo.InvariantCulture) : null);
        var sha256 = Text(json, "sha256");
        var why = Text(json, "why");
        if (by.Name.Length > MaxName || !IsComplete(by) || sha256 == null || !ReleaseReader.Sha256().IsMatch(sha256) || why != CleanWord(why))
            throw new FormatException();

        return new UpdateApproval
        {
            Version = UpdateVersion.Read(Text(json, "version")) ?? throw new FormatException(),
            Sha256 = sha256,
            By = by,
            At = DateTimeOffset.FromUnixTimeSeconds(json.GetProperty("at").GetInt64()),
            Stage = Name<ApprovalStage>(json.GetProperty("stage")),
            Why = why,
            OverTrial = Text(json, "over_trial") is { } trial ? UpdateVersion.Read(trial) ?? throw new FormatException() : null,
        };
    }

    private static string? Text(JsonElement json, string name) => json.TryGetProperty(name, out var value) ? value.GetString() : null;

    // Enum.Parse also takes numbers and lists.
    private static T Name<T>(JsonElement json) where T : struct, Enum
    {
        return json.GetString() is { } name && Enum.GetNames<T>().Contains(name) ? Enum.Parse<T>(name) : throw new FormatException();
    }

    /// <summary>
    /// The text for the file. Of those that have ended only the newest 20 are kept.
    /// </summary>
    public static string Write(ApprovalBook book)
    {
        var ended = book.Approvals.Where(a => !a.IsActive).TakeLast(KeepEnded).ToHashSet(ReferenceEqualityComparer.Instance);
        var approvals = new JsonArray();
        foreach (var approval in book.Approvals.Where(a => a.IsActive || ended.Contains(a)))
        {
            var json = new JsonObject
            {
                ["version"] = approval.Version.ToString(),
                ["sha256"] = approval.Sha256,
                ["stage"] = approval.Stage.ToString(),
                ["at"] = approval.At.ToUnixTimeSeconds(),
                ["by"] = approval.By.Kind.ToString(),
                ["name"] = approval.By.Name,
            };
            if (approval.Why != null)
                json["why"] = approval.Why;
            if (approval.By.Account is { } account)
                json["account"] = account.UserId.ToString("D");
            // As text: many programs can't read such large numbers exactly.
            if (approval.By.Discord is { } discord)
                json["discord"] = discord.ToString(CultureInfo.InvariantCulture);
            if (approval.OverTrial is { } trial)
                json["over_trial"] = trial.ToString();
            approvals.Add((JsonNode) json);
        }

        var options = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.Default };
        return new JsonObject { ["format"] = Format, ["approvals"] = approvals }.ToJsonString(options) + "\n";
    }
}
