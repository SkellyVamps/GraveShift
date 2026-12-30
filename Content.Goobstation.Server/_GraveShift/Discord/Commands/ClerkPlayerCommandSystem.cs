// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.StaffMenu;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Administration.Notes;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Goobstation.Server._GraveShift.Discord.Commands;

/// <summary>
/// "/kick", "/ban", "/roleban", "/unban", "/note" and "/warn". All of them go through <see cref="ClerkActions.Ask"/>.
/// </summary>
public sealed partial class ClerkPlayerCommandSystem : EntitySystem
{
    private const string ReasonOption = "reason";
    private const string LengthOption = "length";
    private const string UnitOption = "unit";
    private const string SeverityOption = "severity";
    private const string RoleOption = "role";
    private const string BanOption = "ban";
    private const string TextOption = "text";
    private const string SecretOption = "secret";
    private const string Permanent = "permanent";

    private const int MaxReasonLength = 500;
    private const int MaxTextLength = 1500;
    private const int MaxRoleLength = 100;
    private const int MaxLength = 100_000;

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private ClerkStaffMenuSystem _menu = default!;
    [Dependency] private IAdminNotesManager _notes = default!;
    [Dependency] private IBanManager _bans = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private ServerAdminNotesSystem _shownNotes = default!;

    public override void Initialize()
    {
        base.Initialize();

        var player = ClerkActions.MakePlayerOption();
        var reason = new ClerkOption(ReasonOption, Loc.GetString("clerk-option-why")) { Required = true, Max = MaxReasonLength };
        var length = new ClerkOption(LengthOption, Loc.GetString("clerk-option-length"), ClerkOptionKind.Number) { Min = 1, Max = MaxLength };
        var unit = new ClerkOption(UnitOption, Loc.GetString("clerk-option-unit"))
        {
            Choices = Choices("clerk-option-unit", "minutes", "hours", "days", "weeks", Permanent),
        };
        var severity = new ClerkOption(SeverityOption, Loc.GetString("clerk-option-severity"))
        {
            Choices = Choices("clerk-option-severity", Enum.GetNames<NoteSeverity>().Select(name => name.ToLowerInvariant()).ToArray()),
        };

        _clerk.Actions.AddCommand("kick", AdminFlags.Moderator, AskToKick, player, reason);
        _clerk.Actions.AddCommand("ban", AdminFlags.Ban, AskToBan, player, reason, length, unit, severity);
        _clerk.Actions.AddCommand("roleban",
            AdminFlags.Ban,
            AskToRoleBan,
            player,
            new ClerkOption(RoleOption, Loc.GetString("clerk-option-role")) { Required = true, Suggests = true, Max = MaxRoleLength },
            reason,
            length,
            unit,
            severity);
        _clerk.AddSuggestions("roleban", RoleOption, (_, typed) => SuggestRoles(typed));
        _clerk.Actions.AddCommand("unban",
            AdminFlags.Ban,
            AskToUnban,
            player,
            new ClerkOption(BanOption, Loc.GetString("clerk-option-ban")) { Required = true, Suggests = true, Max = 20 },
            reason with { Description = Loc.GetString("clerk-option-unban-why") });
        _clerk.AddSuggestions("unban", BanOption, SuggestBans);
        _clerk.Actions.AddCommand("note",
            AdminFlags.EditNotes,
            AskToNote,
            player,
            new ClerkOption(TextOption, Loc.GetString("clerk-option-note")) { Required = true, Max = MaxTextLength },
            severity with { Description = Loc.GetString("clerk-option-note-severity"), Required = true },
            new ClerkOption(SecretOption, Loc.GetString("clerk-option-secret"), ClerkOptionKind.YesNo) { Required = true });
        _clerk.Actions.AddCommand("warn",
            AdminFlags.EditNotes,
            AskToWarn,
            player,
            new ClerkOption(TextOption, Loc.GetString("clerk-option-warning")) { Required = true, Max = MaxTextLength });
        InitializeMenu();
        return;

        ClerkChoice[] Choices(string text, params string[] values)
        {
            return values.Select(value => new ClerkChoice(Loc.GetString($"{text}-{value}"), value)).ToArray();
        }
    }

    /// <summary>
    /// Disconnects somebody who is in the game. Nobody with equal or higher rights, see <see cref="ClerkTargetRule.LowerRights"/>.
    /// </summary>
    public async Task AskToKick(ClerkCall call)
    {
        if (await ReadText(call, ReasonOption, MaxReasonLength) is not { } reason
            || await _clerk.Actions.FindPlayer(call) is not { } player)
        {
            return;
        }

        await _clerk.Actions.Ask(call,
            new ClerkAction(
                Loc.GetString("clerk-kick-card", ("player", ClerkActions.About(player)), ("reason", ClerkText.ToDiscord(reason))),
                Loc.GetString("clerk-kick-log", ("player", ClerkActions.LogName(player)), ("reason", reason)),
                _ => Task.FromResult(Kick(player, reason)))
            {
                Target = player.Account,
                Rule = ClerkTargetRule.LowerRights,
                Counts = DiscordActionKind.Kick,
                Ready = () => IsHere(player.Account, out _) ? null : Loc.GetString("clerk-kick-away"),
                Dangerous = true,
            });
    }

    private ClerkOutcome Kick(ClerkPlayer player, string reason)
    {
        if (!IsHere(player.Account, out var session))
            return new ClerkOutcome(Loc.GetString("clerk-kick-away"), false);

        session.Channel.Disconnect(Loc.GetString("clerk-kick-message", ("reason", reason)));
        return new ClerkOutcome(
            Loc.GetString("clerk-kick-done", ("name", ClerkText.ToDiscord(player.Name))),
            Log: Loc.GetString("clerk-kick-done", ("name", player.Name)));
    }

    #region Helpers

    private bool IsHere(NetUserId account, [NotNullWhen(true)] out ICommonSession? session)
    {
        return _players.TryGetSessionById(account, out session) && session.Status != SessionStatus.Disconnected;
    }

    /// <summary>
    /// A typed text on one line, fit for the game. If nothing can be read in it, the staff member is told and the result is null.
    /// </summary>
    private async Task<string?> ReadText(ClerkCall call, string option, int maxLength)
    {
        // Discord sends no names for mentions in an option, so they become "@?".
        var text = ClerkText.ToGame(call.Text(option) ?? string.Empty, new Dictionary<ulong, string>(), maxLength);
        if (text != string.Empty)
            return text;

        await call.Answer(Loc.GetString("clerk-players-no-text"));
        return null;
    }

    private static NoteSeverity ReadSeverity(ClerkCall call)
    {
        return Enum.TryParse<NoteSeverity>(call.Text(SeverityOption), true, out var severity) && Enum.IsDefined(severity)
            ? severity
            : NoteSeverity.High;
    }

    private string SeverityName(NoteSeverity severity)
    {
        return Loc.GetString($"clerk-option-severity-{severity.ToString().ToLowerInvariant()}");
    }

    private static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// A date for the staff log and for suggestions, where Discord does not show its own kind of dates.
    /// </summary>
    private static string PlainTime(DateTimeOffset time)
    {
        return time.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
    }

    #endregion
}
