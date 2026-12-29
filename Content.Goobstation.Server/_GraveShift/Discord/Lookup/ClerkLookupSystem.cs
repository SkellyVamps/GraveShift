// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Standing;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.Database;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Lookup;

/// <summary>
/// Shows players their own record ("/record"), and staff the record of anybody ("/lookup").
/// </summary>
/// <remarks>
/// Nobody ever sees an address or a hardware number here. A player's own record never mentions notes, hidden bans or who gave a ban.
/// </remarks>
public sealed partial class ClerkLookupSystem : EntitySystem
{
    private const string RecordRoute = "record";
    private const string RecordBansRoute = "record-bans";
    private const string ShareRoute = "record-share";

    /// <summary>
    /// How often one person can show their standing. The slow mode of a channel does not hold the bot back.
    /// </summary>
    public static readonly TimeSpan SharePause = TimeSpan.FromMinutes(10);

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private MeritGateSystem _gates = default!;
    [Dependency] private ClerkStandingSystem _standing = default!;
    [Dependency] private MeritManager _manager = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;

    public override void Initialize()
    {
        base.Initialize();

        var own = new ClerkRoute { NeedsLink = true };
        var click = own with { Acknowledge = ClerkAck.Update };
        _clerk.AddCommand(new ClerkCommand("record", Loc.GetString("clerk-command-record")), Record, own);
        _clerk.AddButton(RecordRoute, Record, click);
        _clerk.AddButton(RecordBansRoute, RecordBans, click);
        _clerk.AddButton(ShareRoute, Share, click);

        InitializeStaff();
    }

    /// <summary>
    /// The main link of whoever asks. Never of anybody whom a button names.
    /// </summary>
    private async Task<DiscordLinkInfo?> FindOwn(ClerkCall call)
    {
        var link = await _db.GetMainDiscordLinkAsync(call.User);
        if (link == null)
            await Tell(call, "clerk-need-link");
        return link;
    }

    /// <summary>
    /// Tells only this person something. A card with buttons stays as it is.
    /// </summary>
    private Task Tell(ClerkCall call, string text)
    {
        return call.Route.Acknowledge == ClerkAck.Update
            ? call.Interaction.FollowUp(new ClerkPost(Loc.GetString(text)), true)
            : call.Answer(Loc.GetString(text));
    }

    private async Task Record(ClerkCall call)
    {
        if (await FindOwn(call) is { } link)
            await call.Answer(await OwnRecord(link, false));
    }

    /// <summary>
    /// What a player may see of their own record.
    /// </summary>
    /// <param name="shared">For everybody in the channel: only the standing, never a ban.</param>
    public async Task<ClerkPost> OwnRecord(DiscordLinkInfo link, bool shared)
    {
        var fields = new List<ClerkField>();
        var buttons = new List<ClerkButton>();
        if (shared)
        {
            if (await ReadStanding(link.Player) is { } standing)
                AddPoints(fields, standing);

            return Card(Loc.GetString("clerk-record-shared", ("discord", ClerkText.Person(link.Discord))), link.PlayerName, fields, buttons);
        }

        await AddPlaytime(fields, link.Player);
        if (await ReadStanding(link.Player) is { } own)
        {
            AddPoints(fields, own);
            AddJobs(fields, own);
            buttons.Add(new ClerkButton(ClerkId.Make(ShareRoute), Loc.GetString("clerk-record-share"), ClerkButtonStyle.Blue));
        }

        // Without any there is no field, since "none" would be untrue for somebody with a hidden ban.
        var bans = await ReadOwnBans(link.Player);
        if (bans.Count > 0)
        {
            AddField(fields, "bans", Shorten(bans.Select(DescribeOwnBan), bans.Count));
            buttons.Add(new ClerkButton(ClerkId.Make(RecordBansRoute, "0"), Loc.GetString("clerk-record-bans")));
        }

        return Card(Loc.GetString("clerk-record-text"), link.PlayerName, fields, buttons);
    }

    #region Bans

    private async Task RecordBans(ClerkCall call)
    {
        if (await FindOwn(call) is not { } link)
            return;

        var bans = await ReadOwnBans(link.Player);
        var page = new ClerkPage(ReadPage(call.Argument), bans.Count);
        await call.Answer(MakePage(
            Loc.GetString("clerk-record-bans-title", ("name", ClerkText.ToDiscord(link.PlayerName))),
            Loc.GetString("clerk-record-bans-none"),
            page.Of(bans).Select(DescribeOwnBan),
            page,
            number => ClerkId.Make(RecordBansRoute, number.ToString(CultureInfo.InvariantCulture)),
            ClerkId.Make(RecordRoute)));
    }

    /// <summary>
    /// The active bans that a player may read about, the newest first. Staff hide some on purpose.
    /// </summary>
    private async Task<List<BanDef>> ReadOwnBans(NetUserId account)
    {
        var bans = new List<BanDef>();
        foreach (var ban in await ReadBans(account, onlyActive: true))
        {
            // "Deleted" means hidden here.
            if (ban.Id is { } id && await _db.GetBanAsNoteAsync(id) is { Deleted: false })
                bans.Add(ban);
        }

        return bans;
    }

    /// <summary>
    /// One ban in the words for its player: never who gave it, or that somebody did.
    /// </summary>
    private string DescribeOwnBan(BanDef ban)
    {
        return Loc.GetString("clerk-record-ban",
            ("ban", BanName(ban)),
            ("since", ClerkText.Time(ban.BanTime, 'D')),
            ("ends", ban.ExpirationTime != null),
            ("end", ban.ExpirationTime is { } end ? ClerkText.Time(end) : string.Empty),
            ("reason", Typed(ban.Reason)));
    }

    #endregion

    #region Sharing

    /// <summary>
    /// Shows the standing of whoever clicked to everybody in the channel.
    /// </summary>
    private async Task Share(ClerkCall call)
    {
        if (WhyNotShare() is { } refusal)
        {
            await Tell(call, refusal);
            return;
        }

        if (await FindOwn(call) is not { } link)
            return;

        var post = await OwnRecord(link, true);

        // A round may have started while the database was busy, and points of it may be in there.
        if (WhyNotShare() is { } late)
        {
            await Tell(call, late);
            return;
        }

        if (!_clerk.Flood.FirstIn(SharePause, call.User, "share"))
        {
            await Tell(call, "clerk-record-share-again");
            return;
        }

        await call.Interaction.FollowUp(post, false);
    }

    /// <summary>
    /// Points of a running round tell what happens in it, and those that antagonists got are only taken back after it. So nobody shows
    /// theirs before that, just as roles and posts wait.
    /// </summary>
    private string? WhyNotShare()
    {
        if (!HasStanding(out _))
            return "clerk-record-no-standing";

        return _standing.PointsAreFinal ? null : "clerk-record-share-later";
    }

    #endregion
}
