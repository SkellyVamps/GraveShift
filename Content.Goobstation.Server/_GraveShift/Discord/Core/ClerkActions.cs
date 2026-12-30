// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Shared.Administration;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// Which accounts an action may not be used on.
/// </summary>
public enum ClerkTargetRule : byte
{
    Anybody,

    /// <summary>
    /// Nobody with equal or higher rights, see <see cref="ClerkRights.MayPunish"/>. For kicks and bans.
    /// </summary>
    LowerRights,

    /// <summary>
    /// None of the staff member's own accounts, except for owners. For lifting bans.
    /// </summary>
    NotOneself,
}

/// <summary>
/// What came of an action.
/// </summary>
/// <param name="Answer">What the staff member is told. It is ready for Discord, so names in it are cleaned already.</param>
/// <param name="Done">False if nothing happened. Then it does not count for the limit.</param>
/// <param name="Log">For the staff log, in one line and as it is, since names are cleaned there. Null for the answer.</param>
public sealed record ClerkOutcome(string Answer, bool Done = true, string? Log = null);

/// <summary>
/// Something that staff do to the game or to a player from Discord.
/// </summary>
/// <param name="Card">
/// What will happen, and to whom, for the confirm click. It is ready for Discord. See <see cref="ClerkActions.About"/>.
/// </param>
/// <param name="Log">
/// What is done, for the staff log and the admin log. Hand names in as they are. Never the text of a note, or whether it is secret.
/// </param>
/// <param name="Do">
/// Does it. It runs directly after the last checks, so read in <see cref="Check"/> what it needs from the database. Name accounts by their number here, never by their name, and get the staff member
/// from the call that is handed in.
/// </param>
public sealed record ClerkAction(string Card, string Log, Func<ClerkCall, Task<ClerkOutcome>> Do)
{
    /// <summary>
    /// The game account it is about.
    /// </summary>
    public NetUserId? Target { get; init; }

    public ClerkTargetRule Rule { get; init; }

    /// <summary>
    /// Which limit it counts for, or null for none.
    /// </summary>
    public DiscordActionKind? Counts { get; init; }

    /// <summary>
    /// Looks whether it can be done at all: null, or what the staff member is told instead. It is asked before the card and again at
    /// the click, with the call of that moment. For what has to be read from the database. The staff log gets the text too.
    /// </summary>
    public Func<ClerkCall, Task<string?>>? Check { get; init; }

    /// <summary>
    /// The same for the state of the game. It is asked at the very last moment too, with nothing in between.
    /// </summary>
    public Func<string?>? Ready { get; init; }

    /// <inheritdoc cref="ClerkConfirmation.Round"/>
    public int? Round { get; init; }

    /// <inheritdoc cref="ClerkConfirmation.Dangerous"/>
    public bool Dangerous { get; init; }
}

/// <summary>
/// The one way of every staff action: checks, confirm click, checks again, limit, staff log, action, staff log. Main thread only.
/// </summary>
/// <remarks>
/// <para>The core checks the right, the staff channel, the stop switch and the staff log, before the card and at the click. This adds who
/// may be touched, the limits, and what the action itself asks for.</para>
/// <para>An action is counted before it happens. It is taken back if it did not happen, but not after an error, because then nobody
/// knows.</para>
/// </remarks>
public sealed partial class ClerkActions(ClerkSystem clerk)
{
    /// <summary>
    /// The name of the option with a game account. It gets suggestions by itself.
    /// </summary>
    public const string PlayerOption = "player";

    /// <summary>
    /// The limits count this time.
    /// </summary>
    public static readonly TimeSpan Window = TimeSpan.FromHours(1);

    private static readonly TimeSpan KeepFor = TimeSpan.FromDays(30);
    private const int MaxNameLength = 64;

    /// <summary>
    /// Which kinds share a limit, and its setting.
    /// </summary>
    internal static readonly (DiscordActionKind[] Kinds, CVarDef<int> Setting)[] Limits =
    [
        ([DiscordActionKind.Ban, DiscordActionKind.RoleBan, DiscordActionKind.Kick], ClerkCVars.StaffActionsPerHour),
        ([DiscordActionKind.Unban], ClerkCVars.StaffUnbansPerHour),
        ([DiscordActionKind.Restart], ClerkCVars.StaffRestartsPerHour),
    ];

    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private readonly ClerkSystem _clerk = clerk;

    /// <summary>
    /// Only the core calls it.
    /// </summary>
    internal void Initialize()
    {
        _clerk.BecameReady += DeleteOld;
    }

    private Task DeleteOld() => _db.RemoveOldDiscordActionsAsync(_clerk.Clock.GetUtcNow() - KeepFor);

    /// <summary>
    /// Registers a command that ends in <see cref="Ask"/>. Its description is the text "clerk-command-" with the name after it.
    /// </summary>
    public void AddCommand(string name, AdminFlags need, ClerkHandler handler, params ClerkOption[] options)
    {
        _clerk.AddCommand(new ClerkCommand(name, Loc.GetString($"clerk-command-{name.Replace(' ', '-')}"))
            {
                Access = ClerkCommandAccess.Staff,
                Options = options,
            },
            handler,
            new ClerkRoute { Need = need, StaffChannelOnly = true, StaffAction = true });

        if (options.Any(o => o.Name == PlayerOption))
            _clerk.AddSuggestions(name, PlayerOption, (_, typed) => _clerk.Players.Suggest(typed));
    }

    /// <summary>
    /// The required option for <see cref="FindPlayer"/>.
    /// </summary>
    public static ClerkOption MakePlayerOption()
    {
        return new ClerkOption(PlayerOption, Loc.GetString("clerk-option-player")) { Required = true, Suggests = true, Max = MaxNameLength };
    }

    /// <summary>
    /// Finds the account in <see cref="PlayerOption"/>. If there is none, the staff member is told and the result is null.
    /// </summary>
    public async Task<ClerkPlayer?> FindPlayer(ClerkCall call)
    {
        var typed = call.Text(PlayerOption) ?? string.Empty;
        var player = await _clerk.Players.Find(typed);
        if (player == null)
            await call.Answer(Loc.GetString("clerk-action-unknown-player", ("name", ClerkText.ToDiscord(typed))));
        return player;
    }

    /// <summary>
    /// The line of a card that says which account is meant.
    /// </summary>
    public static string About(ClerkPlayer player)
    {
        return Loc.GetString("clerk-action-player",
            ("name", ClerkText.ToDiscord(player.Name)),
            ("account", player.Account.ToString()),
            ("first", ClerkText.Time(player.FirstSeen, 'd')),
            ("last", ClerkText.Time(player.LastSeen)));
    }

    /// <summary>
    /// The same for the staff log.
    /// </summary>
    public static string LogName(ClerkPlayer player) => $"{player.Name} ({player.Account})";

    /// <summary>
    /// Checks whether an action is possible, and shows its card with the two buttons. All the rest happens at the click.
    /// </summary>
    /// <param name="call">
    /// A command from <see cref="AddCommand"/>, or a button of which the route has <see cref="ClerkRoute.Need"/>,
    /// <see cref="ClerkRoute.StaffAction"/>, and <see cref="ClerkRoute.StaffChannelOnly"/> or <see cref="ClerkRoute.OnlyIn"/>.
    /// </param>
    public async Task Ask(ClerkCall call, ClerkAction action)
    {
        var route = call.Route;
        if (!route.StaffAction || !route.StaffChannelOnly && route.OnlyIn == null || route.Need == AdminFlags.None)
            throw new InvalidOperationException($"{call.Name} has no route for staff actions.");
        if (action.Rule != ClerkTargetRule.Anybody && action.Target == null)
            throw new ArgumentException("Whom is it about?", nameof(action));

        if (await FindRefusal(call, action) is { } refusal)
        {
            await Refuse(call, action, refusal);
            return;
        }

        await _clerk.Confirm.Ask(call, new ClerkConfirmation(new ClerkPost(ClerkText.Cut(action.Card)), click => Run(click, action))
        {
            Round = action.Round,
            Dangerous = action.Dangerous,
        });
    }

    /// <summary>
    /// Does an action at once, without a card and a second click, but with all checks, the limit and the staff log. For forms, which are a
    /// second step already. The caller has made sure that it comes from the right channel.
    /// </summary>
    /// <param name="call">Its route has <see cref="ClerkRoute.Need"/> and <see cref="ClerkRoute.StaffAction"/>.</param>
    public Task DoNow(ClerkCall call, ClerkAction action)
    {
        if (!call.Route.StaffAction || call.Route.Need == AdminFlags.None)
            throw new InvalidOperationException($"{call.Name} has no route for staff actions.");
        if (action.Rule != ClerkTargetRule.Anybody && action.Target == null)
            throw new ArgumentException("Whom is it about?", nameof(action));

        return Run(call, action);
    }

    private async Task Run(ClerkCall call, ClerkAction action)
    {
        var refusal = await CheckTarget(call, action) ?? await CheckAction(call, action);
        if (refusal != null)
        {
            await Refuse(call, action, refusal);
            return;
        }

        int? counted = null;
        if (action.Counts is { } kind)
        {
            var (kinds, setting) = LimitOf(kind);
            var ticket = await _db.TakeDiscordActionAsync(call.Actor!.Account,
                kind,
                action.Target,
                kinds,
                LimitFor(call.Actor, setting),
                Window,
                _clerk.Clock.GetUtcNow());
            if (ticket.NextAt is { } next)
            {
                await Refuse(call, action, DescribeLimit(kind, next));
                return;
            }

            counted = ticket.Id;
        }

        // From here on nothing is awaited until the action begins, so what is checked now still holds then.
        refusal = CheckNow(action);
        if (refusal != null)
        {
            await TakeBack(counted);
            await Refuse(call, action, refusal);
            return;
        }

        _clerk.StaffLog.Before(call, action.Log);
        ClerkOutcome outcome;
        try
        {
            outcome = await action.Do(call);
        }
        catch
        {
            // The core writes the error into the log and tells the staff member.
            _clerk.StaffLog.After(call, Loc.GetString("clerk-action-log-error"));
            throw;
        }

        _clerk.StaffLog.After(call, outcome.Log ?? outcome.Answer);
        if (!outcome.Done)
            await TakeBack(counted);

        var answer = ClerkText.Cut(outcome.Answer);
        await (outcome.Done ? call.Answer(answer) : call.Refuse(answer));
    }

    private async Task TakeBack(int? counted)
    {
        if (counted is { } id)
            await _db.RemoveDiscordActionAsync(id);
    }

    private async Task<string?> FindRefusal(ClerkCall call, ClerkAction action)
    {
        if (await CheckTarget(call, action) is { } target)
            return target;

        if (action.Counts is { } kind)
        {
            var (kinds, setting) = LimitOf(kind);
            var now = _clerk.Clock.GetUtcNow();
            if (await _db.GetNextDiscordActionAsync(call.Actor!.Account, kinds, LimitFor(call.Actor, setting), Window, now) is { } next)
                return DescribeLimit(kind, next);
        }

        return await CheckAction(call, action) ?? action.Ready?.Invoke();
    }

    private async Task<string?> CheckTarget(ClerkCall call, ClerkAction action)
    {
        switch (action.Rule)
        {
            case ClerkTargetRule.LowerRights when !await _clerk.Rights.MayPunish(call.Actor!, action.Target!.Value):
                return Loc.GetString("clerk-action-equal-rights");
            case ClerkTargetRule.NotOneself when !call.Actor!.IsOwner && await _clerk.Rights.IsOwn(call.Actor!, action.Target!.Value):
                return Loc.GetString("clerk-action-oneself");
            default:
                return null;
        }
    }

    private static async Task<string?> CheckAction(ClerkCall call, ClerkAction action)
    {
        return action.Check == null ? null : await action.Check(call);
    }

    private string? CheckNow(ClerkAction action)
    {
        if (!_clerk.StaffActionsAllowed)
            return Loc.GetString("clerk-stopped");
        if (!_clerk.StaffLog.Works)
            return Loc.GetString("clerk-no-log");
        if (action.Round is { } round && round != _clerk.Round)
            return Loc.GetString("clerk-confirm-round");

        return action.Ready?.Invoke();
    }

    private static (DiscordActionKind[] Kinds, CVarDef<int> Setting) LimitOf(DiscordActionKind kind)
    {
        return Limits.Single(limit => limit.Kinds.Contains(kind));
    }

    // 0 is no limit. What owners do is written down all the same.
    private int LimitFor(ClerkActor actor, CVarDef<int> setting) => actor.IsOwner ? 0 : _cfg.GetCVar(setting);

    private string DescribeLimit(DiscordActionKind kind, DateTimeOffset next)
    {
        // Not a time of Discord, because the staff log and the game show this too.
        var wait = next - _clerk.Clock.GetUtcNow();
        return Loc.GetString("clerk-action-limit",
            ("kind", kind.ToString()),
            ("minutes", (int) Math.Max(Math.Ceiling(wait.TotalMinutes), 1)));
    }

    private Task Refuse(ClerkCall call, ClerkAction action, string why)
    {
        _clerk.StaffLog.Refused(call, why, action.Log);
        return call.Refuse(why);
    }
}
