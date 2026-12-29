// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Database;

namespace Content.Goobstation.Server._GraveShift.Discord.Commands;

// "/ban" and "/roleban". Like the commands in the game they name the account and the computer it was used on last.
public sealed partial class ClerkPlayerCommandSystem
{
    /// <param name="Time">Null for a ban without an end.</param>
    /// <param name="Text">"for 3 days"</param>
    private sealed record BanLength(TimeSpan? Time, string Text);

    private sealed record BanRequest(ClerkPlayer Player, string Reason, BanLength Length, NoteSeverity Severity);

    /// <summary>
    /// What happens to the computer of somebody who gets a ban.
    /// </summary>
    private enum ComputerState : byte
    {
        Banned,

        /// <summary>
        /// Somebody with equal or higher rights uses it too, and from Discord nobody can ban them.
        /// </summary>
        Spared,

        Unknown,
    }

    /// <summary>
    /// Neither a length nor "permanent" is refused, and so is a length together with "permanent". Nobody with equal or higher rights,
    /// see <see cref="ClerkTargetRule.LowerRights"/>.
    /// </summary>
    public async Task AskToBan(ClerkCall call)
    {
        if (await ReadBan(call) is { } ban)
            await AskForBan(call, ban, null);
    }

    /// <summary>
    /// The same for a job, an antagonist or a whole department, which becomes one ban for all its jobs.
    /// </summary>
    public async Task AskToRoleBan(ClerkCall call)
    {
        if (!TryFindRole(call.Text(RoleOption) ?? string.Empty, out var role))
        {
            await call.Answer(Loc.GetString("clerk-roleban-unknown-role"));
            return;
        }

        if (await ReadBan(call) is { } ban)
            await AskForBan(call, ban, role);
    }

    /// <summary>
    /// Reads what both kinds of bans have in common. If something is missing, the staff member is told and the result is null.
    /// </summary>
    private async Task<BanRequest?> ReadBan(ClerkCall call)
    {
        if (!TryReadLength(call, out var length))
        {
            await call.Answer(Loc.GetString("clerk-ban-length-missing"));
            return null;
        }

        if (await ReadText(call, ReasonOption, MaxReasonLength) is not { } reason
            || await _clerk.Actions.FindPlayer(call) is not { } player)
        {
            return null;
        }

        return new BanRequest(player, reason, length, ReadSeverity(call));
    }

    /// <summary>
    /// Either a number with a unit, or "permanent" without a number. Everything else is refused, so nobody bans for ever by accident.
    /// </summary>
    private bool TryReadLength(ClerkCall call, [NotNullWhen(true)] out BanLength? length)
    {
        length = null;
        var unit = call.Text(UnitOption);
        if (unit == Permanent)
        {
            if (call.Text(LengthOption) != null)
                return false;

            length = new BanLength(null, Loc.GetString("clerk-ban-permanent"));
            return true;
        }

        if (call.Number(LengthOption) is not { } number || number is < 1 or > MaxLength)
            return false;

        TimeSpan? time = unit switch
        {
            "minutes" => TimeSpan.FromMinutes(number),
            "hours" => TimeSpan.FromHours(number),
            "days" => TimeSpan.FromDays(number),
            "weeks" => TimeSpan.FromDays(7 * number),
            _ => null,
        };
        if (time == null)
            return false;

        length = new BanLength(time,
            Loc.GetString("clerk-ban-length", ("unit", unit!), ("one", number == 1), ("number", Number(number))));
        return true;
    }

    private async Task AskForBan(ClerkCall call, BanRequest ban, BanRole? role)
    {
        var found = await FindComputer(call.Actor!, ban.Player);
        await _clerk.Actions.Ask(call,
            new ClerkAction(
                Loc.GetString("clerk-ban-card",
                    ("from", role == null ? Loc.GetString("clerk-ban-server") : ClerkText.ToDiscord(role.Label)),
                    ("length", ban.Length.Text),
                    ("player", ClerkActions.About(ban.Player)),
                    ("severity", SeverityName(ban.Severity)),
                    ("reason", ClerkText.ToDiscord(ban.Reason)),
                    ("computer", Describe(found.State))),
                Loc.GetString("clerk-ban-log",
                    ("from", role?.Label ?? Loc.GetString("clerk-ban-server")),
                    ("length", ban.Length.Text),
                    ("player", ClerkActions.LogName(ban.Player)),
                    ("severity", SeverityName(ban.Severity)),
                    ("reason", ban.Reason)),
                click => Ban(click, ban, role, found))
            {
                Target = ban.Player.Account,
                Rule = ClerkTargetRule.LowerRights,
                Counts = role == null ? DiscordActionKind.Ban : DiscordActionKind.RoleBan,
                Check = async asked =>
                {
                    // Looked up again with the rights at the click, but before the last checks, because it can take a while.
                    found = await FindComputer(asked.Actor!, ban.Player);
                    return null;
                },
                Dangerous = true,
            });
    }

    private async Task<ClerkOutcome> Ban(
        ClerkCall call,
        BanRequest ban,
        BanRole? role,
        (ImmutableTypedHwid? Hardware, ComputerState State) computer)
    {
        BanDef made;
        if (role == null)
        {
            var info = new CreateServerBanInfo(ban.Reason);
            Fill(info);
            made = await _bans.CreateServerBanAsync(info);
        }
        else
        {
            var info = new CreateRoleBanInfo(ban.Reason);
            Fill(info);
            foreach (var job in role.Jobs)
            {
                info.AddJob(job);
            }

            if (role.Antag is { } antag)
                info.AddAntag(antag);
            made = await _bans.CreateRoleBanAsync(info);
        }

        _knownBans.Clear();
        return new ClerkOutcome(Result(ClerkText.ToDiscord, time => ClerkText.Time(time)), Log: Result(text => text, PlainTime));

        void Fill(CreateBanInfo info)
        {
            info.AddUser(ban.Player.Account, ban.Player.Name)
                .WithBanningAdmin(call.Actor!.Account)
                .AddHWId(computer.Hardware)
                .WithSeverity(ban.Severity);
            if (ban.Length.Time is { } time)
                info.WithDuration(time);
        }

        string Result(Func<string, string> clean, Func<DateTimeOffset, string> show)
        {
            return Loc.GetString("clerk-ban-done",
                ("name", clean(ban.Player.Name)),
                ("from", role == null ? Loc.GetString("clerk-ban-server") : clean(role.Label)),
                ("ends", made.ExpirationTime != null),
                ("end", made.ExpirationTime is { } end ? show(end) : string.Empty),
                ("number", Number(made.Id ?? 0)),
                ("computer", Describe(computer.State)));
        }
    }

    /// <summary>
    /// The hardware number that the ban names too, or null. A computer that somebody with equal or higher
    /// rights came in from last is left out, or a ban of their housemate would be a ban of them.
    /// </summary>
    private async Task<(ImmutableTypedHwid? Hardware, ComputerState State)> FindComputer(ClerkActor staff, ClerkPlayer player)
    {
        if (await _clerk.Rights.GetComputer(player.Account) is not { } hardware)
            return (null, ComputerState.Unknown);

        foreach (var account in await _db.GetAccountsByHardwareAsync(hardware))
        {
            if (account != player.Account && !await _clerk.Rights.MayPunish(staff, account))
                return (null, ComputerState.Spared);
        }

        return (hardware, ComputerState.Banned);
    }

    private string Describe(ComputerState computer)
    {
        return Loc.GetString($"clerk-ban-computer-{computer.ToString().ToLowerInvariant()}");
    }
}
