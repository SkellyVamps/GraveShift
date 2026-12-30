// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Shared.Players.PlayTimeTracking;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Goobstation.Server._GraveShift.Discord.Linking;

// What players do themselves: link with a code, unlink, confirm staff rights, and get their coins.
public sealed partial class ClerkLinkSystem
{
    private const string FormRoute = "link-form";
    private const string CodeField = "code";

    /// <summary>
    /// Longer than a code, as people also copy what stands around it.
    /// </summary>
    private const int MaxCodeLength = 200;

    private const int MaxNameLength = 64;

    /// <summary>
    /// Connected players who get their coins as soon as they have played long enough.
    /// </summary>
    private readonly HashSet<NetUserId> _waiting = new();

    /// <summary>
    /// Which Discord account each connected staff member was asked about last.
    /// </summary>
    private readonly Dictionary<NetUserId, ulong> _asked = new();

    private enum CoinState : byte
    {
        /// <summary>There are no coins for linking, or not for this account.</summary>
        None,
        Paid,

        /// <summary>The player has not played long enough yet.</summary>
        Later,

        /// <summary>The account or the person had them before.</summary>
        Before,
    }

    private void InitializePlayers()
    {
        _clerk.AddCommand(new ClerkCommand("link", Loc.GetString("clerk-command-link"))
            {
                Options =
                [
                    new ClerkOption(CodeField, Loc.GetString("clerk-command-link-code")) { Required = true, Max = MaxCodeLength },
                ],
            },
            RedeemCode);
        _clerk.AddCommand(new ClerkCommand("unlink", Loc.GetString("clerk-command-unlink")), AskToUnlink);

        _clerk.AddForm(FormRoute,
            new ClerkForm(string.Empty,
                Loc.GetString("clerk-link-form"),
                [
                    new ClerkFormField(CodeField, Loc.GetString("clerk-link-form-code"))
                    {
                        MaxLength = MaxCodeLength,
                        Placeholder = Loc.GetString("clerk-link-form-hint"),
                    },
                ]),
            RedeemCode);
        _clerk.AddButton("link", null, new ClerkRoute { Form = FormRoute });
        _clerk.AddChannel(ClerkCVars.LinkChannel,
            ClerkPermissions.ViewChannel | ClerkPermissions.SendMessages,
            Loc.GetString("clerk-feature-linking"));
        _clerk.AddPanel("linking", ClerkCVars.LinkChannel, BuildPanel);
    }

    private ClerkPost BuildPanel()
    {
        var text = Loc.GetString("clerk-link-panel", ("minutes", _cfg.GetCVar(ClerkCVars.LinkCodeMinutes)));
        if (_cfg.GetCVar(ClerkCVars.LinkReward) is > 0 and var coins)
        {
            text += "\n\n" + Loc.GetString("clerk-link-panel-coins",
                ("coins", _currency.Stringify(coins)),
                ("hours", _cfg.GetCVar(ClerkCVars.LinkRewardHours)));
        }

        text += "\n\n" + Loc.GetString("clerk-link-panel-data");
        return new ClerkPost(text)
        {
            Buttons = [new ClerkButton(ClerkId.Make("link"), Loc.GetString("clerk-link-button"), ClerkButtonStyle.Green)],
        };
    }

    #region Linking

    [GeneratedRegex("[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}")]
    private static partial Regex Code();

    private async Task RedeemCode(ClerkCall call)
    {
        if (!_clerk.Flood.MayTryCode(call.User))
        {
            await call.Answer(Loc.GetString("clerk-link-too-many"));
            return;
        }

        var result = new RedeemLinkCodeResult(RedeemLinkCodeStatus.BadCode, null, null);
        if (Guid.TryParse(Code().Match(call.Text(CodeField) ?? string.Empty).Value, out var code))
        {
            var age = TimeSpan.FromMinutes(_cfg.GetCVar(ClerkCVars.LinkCodeMinutes));
            result = await _db.RedeemLinkCodeAsync(call.User, code, age, _clerk.Clock.GetUtcNow());
        }

        if (result is not { Player: { } player, PlayerName: { } name })
        {
            _clerk.Flood.WrongCode(call.User);
            await call.Answer(Loc.GetString("clerk-link-bad-code"));
            return;
        }

        var shown = ClerkText.ToDiscord(name);
        if (result.Status != RedeemLinkCodeStatus.Linked)
        {
            await call.Answer(Loc.GetString(result.Status switch
                {
                    RedeemLinkCodeStatus.AlreadyYours => "clerk-link-already-yours",
                    RedeemLinkCodeStatus.AlreadyTaken => "clerk-link-already-taken",
                    _ => "clerk-link-has-main",
                },
                ("name", shown)));
            return;
        }

        var text = Loc.GetString("clerk-link-done", ("name", shown));
        await Try(async () => text += await DescribeCoins(player));
        foreach (var note in await AfterLink(call.User, player, name))
        {
            text += "\n" + note;
        }

        await call.Answer(ClerkText.Cut(text));
    }

    /// <summary>
    /// Pays the coins if it is time, and says how it stands. Empty if there is nothing to say.
    /// </summary>
    private async Task<string> DescribeCoins(NetUserId player)
    {
        var (state, played) = await PayCoins(player);
        if (state == CoinState.None)
            return string.Empty;

        return "\n" + Loc.GetString(state switch
            {
                CoinState.Paid => "clerk-link-coins-paid",
                CoinState.Later => "clerk-link-coins-later",
                _ => "clerk-link-coins-before",
            },
            ("coins", _currency.Stringify(_cfg.GetCVar(ClerkCVars.LinkReward))),
            ("hours", _cfg.GetCVar(ClerkCVars.LinkRewardHours)),
            ("played", (int) played.TotalHours),
            ("minutes", played.Minutes));
    }

    #endregion

    #region Unlinking

    private async Task AskToUnlink(ClerkCall call)
    {
        var links = await _db.GetDiscordLinksAsync(call.User);
        if (links.Count == 0)
        {
            await call.Answer(Loc.GetString("clerk-unlink-nothing"));
            return;
        }

        // The database looks at this again when it happens. This only spares a useless click.
        var days = _cfg.GetCVar(ClerkCVars.UnlinkDays);
        var last = (await _db.GetDiscordLinkHistoryAsync(call.User)).Where(l => l.UnlinkedBy == null).Max(l => l.UnlinkedAt);
        if (last?.AddDays(days) is { } allowed && allowed > _clerk.Clock.GetUtcNow())
        {
            await call.Answer(TooSoon(allowed));
            return;
        }

        var card = Loc.GetString("clerk-unlink-card",
            ("names", Names(links.Select(l => l.PlayerName))),
            ("count", links.Count),
            ("days", days));
        await _clerk.Confirm.Ask(call, new ClerkConfirmation(new ClerkPost(ClerkText.Cut(card)), Unlink) { Dangerous = true });
    }

    private async Task Unlink(ClerkCall call)
    {
        var wait = TimeSpan.FromDays(_cfg.GetCVar(ClerkCVars.UnlinkDays));
        var result = await _db.UnlinkDiscordAsync(call.User, wait, _clerk.Clock.GetUtcNow());
        if (result.Status == UnlinkDiscordStatus.Unlinked)
            await AfterUnlink(call.User, result.Ended.Select(l => l.Player));

        await call.Answer(result.AllowedAt is { } allowed
            ? TooSoon(allowed)
            : Loc.GetString(result.Status == UnlinkDiscordStatus.Unlinked ? "clerk-unlink-done" : "clerk-unlink-nothing"));
    }

    private string TooSoon(DateTimeOffset allowed)
    {
        return Loc.GetString("clerk-unlink-too-soon", ("time", ClerkText.Time(allowed, 'R')));
    }

    /// <summary>
    /// Names of accounts for a post.
    /// </summary>
    private static string Names(IEnumerable<string> names) => string.Join(", ", names.Select(ClerkText.ToDiscord));

    #endregion

    #region Coins

    /// <summary>
    /// Pays the coins for linking if they are still due and the account has played long enough. Otherwise a connected player waits for them.
    /// </summary>
    private async Task<(CoinState State, TimeSpan Played)> PayCoins(NetUserId player)
    {
        var coins = _cfg.GetCVar(ClerkCVars.LinkReward);
        var status = coins > 0 ? await _db.GetDiscordLinkRewardAsync(player) : DiscordLinkRewardStatus.NotMain;
        var played = TimeSpan.Zero;
        if (status == DiscordLinkRewardStatus.Open)
        {
            played = GetPlaytimeNow(player)
                     ?? (await _db.GetPlayTimes(player)).Find(p => p.Tracker == PlayTimeTrackingShared.TrackerOverall)?.TimeSpent
                     ?? TimeSpan.Zero;
            if (!IsEnough(played))
            {
                if (_players.TryGetSessionById(player, out _))
                    _waiting.Add(player);
                return (CoinState.Later, played);
            }

            status = await _db.GiveDiscordLinkRewardAsync(player, coins, _clerk.Clock.GetUtcNow());
        }

        _waiting.Remove(player);
        if (status != DiscordLinkRewardStatus.Given)
            return (status == DiscordLinkRewardStatus.AlreadyHad ? CoinState.Before : CoinState.None, played);

        Log.Info($"{player} got {coins} coins for linking a Discord account.");
        await Try(() => ShowCoins(player, coins));
        return (CoinState.Paid, played);
    }

    private bool IsEnough(TimeSpan played) => played >= TimeSpan.FromHours(_cfg.GetCVar(ClerkCVars.LinkRewardHours));

    private async Task ShowCoins(NetUserId player, int coins)
    {
        if (!_players.TryGetSessionById(player, out _))
            return;

        var balance = await _db.GetServerCurrency(player);
        if (!_players.TryGetSessionById(player, out var session) || session.Status != SessionStatus.InGame)
            return;

        _currencySystem.ShowAdded(session, balance, coins);
        _chat.DispatchServerMessage(session, Loc.GetString("clerk-link-coins-message", ("coins", _currency.Stringify(coins))));
    }

    private async Task PayWaiting()
    {
        // The playtime of connected players is in memory, so nobody has to ask the database every time.
        foreach (var player in _waiting.ToList())
        {
            if (GetPlaytimeNow(player) is { } played && IsEnough(played))
                await Try(() => PayCoins(player));
        }
    }

    /// <summary>
    /// The playtime of a connected player up to this moment, or null if it is not in memory.
    /// </summary>
    private TimeSpan? GetPlaytimeNow(NetUserId player)
    {
        if (!_players.TryGetSessionById(player, out var session) || !_playTime.TryGetTrackerTimes(session, out _))
            return null;

        _playTime.FlushTracker(session);
        return _playTime.GetOverallPlaytime(session);
    }

    #endregion

    #region Confirming staff rights

    /// <summary>
    /// If the main account of somebody on Discord has staff rights that its owner has not confirmed yet, asks them in the game.
    /// </summary>
    private async Task AskToConfirm(NetUserId player)
    {
        if (await FindUnconfirmed(player) is not { } discord)
            return;

        var name = await DescribePerson(discord);
        if (!_players.TryGetSessionById(player, out var session)
            || session.Status != SessionStatus.InGame
            || _asked.TryGetValue(player, out var asked) && asked == discord)
            return;

        _asked[player] = discord;
        _chat.DispatchServerMessage(session, Loc.GetString("clerk-confirm-question", ("discord", name)));
    }

    /// <summary>
    /// The Discord account that would have the staff rights of a connected player if they agreed.
    /// </summary>
    private async Task<ulong?> FindUnconfirmed(NetUserId player)
    {
        if (!_players.TryGetSessionById(player, out _)
            || await _db.GetDiscordLinkAsync(player) is not { IsMain: true, RightsConfirmedAt: null } link
            || await _clerk.Rights.Get(link.Discord) is not { Unconfirmed: true })
            return null;

        return link.Discord;
    }

    /// <summary>
    /// A player types "clerkconfirm". It only counts for the Discord account that they have been asked about.
    /// </summary>
    /// <returns>What they are told.</returns>
    public async Task<string> ConfirmRights(ICommonSession session)
    {
        var player = session.UserId;
        if (await _db.GetDiscordLinkAsync(player) is not { IsMain: true } link)
            return Loc.GetString("cmd-clerkconfirm-not-linked");

        if (link.RightsConfirmedAt == null && await FindUnconfirmed(player) != link.Discord)
            return Loc.GetString("cmd-clerkconfirm-no-staff");

        // Only for staff, since this asks Discord.
        var name = await DescribePerson(link.Discord);
        if (link.RightsConfirmedAt != null)
            return Loc.GetString("cmd-clerkconfirm-already", ("discord", name));

        if (!_asked.TryGetValue(player, out var asked) || asked != link.Discord)
        {
            _asked[player] = link.Discord;
            return Loc.GetString("clerk-confirm-question", ("discord", name));
        }

        if (!await _db.ConfirmDiscordRightsAsync(player, link.Discord, _clerk.Clock.GetUtcNow()))
            return Loc.GetString("cmd-clerkconfirm-not-linked");

        TellStaff("clerk-staff-confirmed", link.Discord, ("name", session.Name));
        return Loc.GetString("cmd-clerkconfirm-done", ("discord", name));
    }

    /// <summary>
    /// A staff member types "clerkconfirm off", for example because their Discord account was stolen. That ends the link, so that nobody
    /// else is needed for it, and it works while the stop switch is on. Players unlink themselves on Discord, where they have to wait.
    /// </summary>
    /// <returns>What they are told.</returns>
    public async Task<string> WithdrawRights(ICommonSession session)
    {
        var player = session.UserId;
        if (await _db.GetDiscordLinkAsync(player) is not { IsMain: true } link)
            return Loc.GetString("cmd-clerkconfirm-not-linked");

        if (link.RightsConfirmedAt == null && !await _clerk.Rights.IsStaff(player))
            return Loc.GetString("cmd-clerkconfirm-off-no-staff");

        var ended = await _db.EndDiscordLinksByOwnerAsync(player, Loc.GetString("clerk-withdrawn-reason"), _clerk.Clock.GetUtcNow());
        if (ended.Count == 0)
            return Loc.GetString("cmd-clerkconfirm-not-linked");

        var discord = ended[0].Discord;
        TellStaff("clerk-staff-withdrawn", discord, ("name", session.Name));
        await AfterUnlink(discord, ended.Select(l => l.Player));
        return Loc.GetString("cmd-clerkconfirm-off-done", ("discord", await DescribePerson(discord)));
    }

    /// <summary>
    /// A person on Discord for a text in the game: their name there, and their number, since anybody can take any name.
    /// </summary>
    private async Task<string> DescribePerson(ulong discord)
    {
        try
        {
            if (_clerk.State == ClerkState.Ready && await _clerk.Discord.GetMember(discord) is { } member)
            {
                var name = ClerkText.ToGame(member.Name, new Dictionary<ulong, string>(), MaxNameLength);
                return Loc.GetString("clerk-discord-person", ("name", name), ("number", discord.ToString()));
            }
        }
        catch (ClerkException)
        {
            // The number is enough.
        }

        return Loc.GetString("clerk-discord-number", ("number", discord.ToString()));
    }

    #endregion
}
