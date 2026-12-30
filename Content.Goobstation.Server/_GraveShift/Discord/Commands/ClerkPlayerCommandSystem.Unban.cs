// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared.Database;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Commands;

// "/unban", for server bans and role bans.
public sealed partial class ClerkPlayerCommandSystem
{
    private const int MaxRoleNames = 200;
    private const int MaxOtherNames = 200;

    private static readonly TimeSpan BansLastFor = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ReadBansAgainAfter = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Active bans for the suggestions, by what stands in the option for the player.
    /// </summary>
    private readonly Dictionary<string, (List<ClerkChoice> Bans, DateTimeOffset Time)> _knownBans = new();
    private readonly HashSet<string> _readingBans = new();

    /// <summary>
    /// Only bans that name the player. The card says whom else the ban names. Nobody lifts a ban on an account or computer of their own.
    /// </summary>
    public async Task AskToUnban(ClerkCall call)
    {
        if (await ReadText(call, ReasonOption, MaxReasonLength) is not { } why
            || await _clerk.Actions.FindPlayer(call) is not { } player)
        {
            return;
        }

        if (!int.TryParse(call.Text(BanOption), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || await _db.GetBanAsync(number) is not { } ban
            || !ban.UserIds.Contains(player.Account))
        {
            await call.Answer(Loc.GetString("clerk-unban-unknown", ("name", ClerkText.ToDiscord(player.Name))));
            return;
        }

        var others = new List<string>();
        foreach (var other in ban.UserIds.Where(id => id != player.Account))
        {
            others.Add((await _db.GetPlayerRecordByUserId(other))?.LastSeenUserName ?? other.ToString());
        }

        var isRole = ban.Type == BanType.Role;
        await _clerk.Actions.Ask(call,
            new ClerkAction(
                Loc.GetString("clerk-unban-card",
                    ("role", isRole),
                    ("number", Number(number)),
                    ("player", ClerkActions.About(player)),
                    ("roles", ClerkText.Cut(ClerkText.ToDiscord(RoleNames(ban)), MaxRoleNames)),
                    ("since", ClerkText.Time(ban.BanTime, 'D')),
                    ("ends", ban.ExpirationTime != null),
                    ("end", ban.ExpirationTime is { } end ? ClerkText.Time(end) : string.Empty),
                    ("reason", ClerkText.ToDiscord(ClerkText.OneLine(ban.Reason))),
                    ("more", others.Count > 0),
                    ("others", ClerkText.Cut(ClerkText.ToDiscord(string.Join(", ", others)), MaxOtherNames)),
                    ("why", ClerkText.ToDiscord(why))),
                Loc.GetString("clerk-unban-log",
                    ("role", isRole),
                    ("number", Number(number)),
                    ("player", ClerkActions.LogName(player)),
                    ("why", why)),
                click => Unban(click, number))
            {
                Target = player.Account,
                Rule = ClerkTargetRule.NotOneself,
                Counts = DiscordActionKind.Unban,
                Check = asked => CheckUnban(asked.Actor!, number),
            });
    }

    private async Task<string?> CheckUnban(ClerkActor staff, int number)
    {
        if (await _db.GetBanAsync(number) is not { } ban)
            return Describe(ChangeBanStatus.NotFound, number);
        if (ban.Unban != null)
            return Describe(ChangeBanStatus.AlreadyLifted, number);

        // The database compares with the real time too, not with the clock of the bot.
        if (ban.ExpirationTime <= DateTimeOffset.UtcNow)
            return Describe(ChangeBanStatus.Over, number);

        if (staff.IsOwner)
            return null;

        // The ban can name an account of their own beside the one that they typed.
        foreach (var account in ban.UserIds)
        {
            if (await _clerk.Rights.IsOwn(staff, account))
                return Loc.GetString("clerk-action-oneself");
        }

        // It may name only another account and still keep them out of the game.
        return await _clerk.Rights.HitsOwnComputer(staff, ban) ? Loc.GetString("clerk-unban-own-computer") : null;
    }

    private async Task<ClerkOutcome> Unban(ClerkCall call, int number)
    {
        var status = await _bans.PardonBan(number, call.Actor!.Account);
        _knownBans.Clear();
        return new ClerkOutcome(Describe(status, number), status == ChangeBanStatus.Done);
    }

    private string Describe(ChangeBanStatus status, int number)
    {
        var text = status switch
        {
            ChangeBanStatus.Done => "clerk-unban-done",
            ChangeBanStatus.NotFound => "clerk-unban-gone",
            ChangeBanStatus.AlreadyLifted => "clerk-unban-already",
            ChangeBanStatus.Over => "clerk-unban-over",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
        };
        return Loc.GetString(text, ("number", Number(number)));
    }

    private string RoleNames(BanDef ban) => string.Join(", ", ban.Roles?.Select(RoleName) ?? []);

    #region Suggestions

    /// <summary>
    /// The active bans of the chosen player. It has to answer at once, so they are read for the next letter if they are not known yet.
    /// </summary>
    public IReadOnlyList<ClerkChoice> SuggestBans(ClerkCall call, string typed)
    {
        if (call.Text(ClerkActions.PlayerOption) is not { } player)
            return [];

        var known = _knownBans.TryGetValue(player, out var bans);
        var age = known ? _clerk.Clock.GetUtcNow() - bans.Time : TimeSpan.MaxValue;
        if (age > ReadBansAgainAfter && _readingBans.Add(player))
            _clerk.Hand(() => ReadBans(player));

        return age > BansLastFor
            ? []
            : bans.Bans.Where(ban => ban.Name.Contains(typed, StringComparison.OrdinalIgnoreCase)).Take(MaxChoices).ToList();
    }

    private async Task ReadBans(string typed)
    {
        try
        {
            var choices = await _clerk.Players.Find(typed) is { } player ? await ReadActiveBans(player.Account) : [];

            var now = _clerk.Clock.GetUtcNow();
            foreach (var old in _knownBans.Where(b => now - b.Value.Time > BansLastFor).Select(b => b.Key).ToList())
            {
                _knownBans.Remove(old);
            }

            _knownBans[typed] = (choices, now);
        }
        finally
        {
            _readingBans.Remove(typed);
        }
    }

    /// <summary>
    /// The active server bans and role bans that name the account, the newest first, with their numbers.
    /// </summary>
    private async Task<List<ClerkChoice>> ReadActiveBans(NetUserId account)
    {
        return (await ReadActiveBans(account, BanType.Server))
            .Concat(await ReadActiveBans(account, BanType.Role))
            .Where(ban => ban.Id != null)
            .OrderByDescending(ban => ban.BanTime)
            .Select(MakeChoice)
            .ToList();
    }

    private Task<List<BanDef>> ReadActiveBans(NetUserId account, BanType type)
    {
        return _db.GetBansAsync(null, account, null, null, includeUnbanned: false, type);
    }

    private ClerkChoice MakeChoice(BanDef ban)
    {
        var name = Loc.GetString("clerk-unban-choice",
            ("role", ban.Type == BanType.Role),
            ("number", Number(ban.Id!.Value)),
            ("ends", ban.ExpirationTime != null),
            ("end", ban.ExpirationTime is { } end ? PlainTime(end) : string.Empty),
            ("reason", ClerkText.OneLine(ban.Reason)));
        return new ClerkChoice(ClerkText.Cut(name, MaxChoiceName), Number(ban.Id.Value));
    }

    #endregion
}
