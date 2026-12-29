// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Common.Patrons;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Linking;
using Content.Server._GraveShift.Discord;
using Content.Server._RMC14.LinkAccount;
using Content.Server.Database;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Patrons;

/// <summary>
/// Gives patron levels to linked players who have a patron role on Discord or boost the server, and ends them some days after the role is
/// gone. Levels that were given by hand are never touched.
/// </summary>
/// <remarks>
/// As long as no role is set, nobody gets anything, boosters neither, and Discord is not asked. This file knows when to look at whom, the
/// other part does it.
/// </remarks>
public sealed partial class ClerkPatronSystem : EntitySystem
{
    /// <summary>
    /// How often everybody is looked at. That also ends levels whose days are over.
    /// </summary>
    public static readonly TimeSpan EverybodyInterval = TimeSpan.FromHours(1);

    private const int MaxGraceDays = 3650;

    /// <summary>
    /// The settings and the levels in the database that they bring, the best one first. Boosters get the last one.
    /// </summary>
    private static readonly (CVarDef<string> Setting, int Tier)[] Settings =
    [
        (ClerkCVars.PatronRoleLighthouse, 1),
        (ClerkCVars.PatronRoleBeacon, 2),
        (ClerkCVars.PatronRoleFloodlight, 3),
        (ClerkCVars.PatronRoleLantern, 4),
        (ClerkCVars.PatronRoleEmber, BoosterTier),
    ];

    private const int BoosterTier = 5;

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private ClerkLinkSystem _links = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private LinkAccountManager _patrons = default!;
    [Dependency] private UserDbDataManager _userData = default!;

    public override void Initialize()
    {
        base.Initialize();

        _retry = new ClerkRetry(_clerk);
        _clerk.AddCheck(DescribeForCheck);
        _clerk.BecameReady += CheckAll;
        _clerk.Heartbeat += OnHeartbeat;
        _clerk.MemberChanged += OnMemberChanged;
        _links.LinksChanged += OnLinksChanged;

        foreach (var (setting, _) in Settings)
        {
            Subs.CVar(_cfg, setting, _ => OnSettingChanged());
        }

        Subs.CVar(_cfg, ClerkCVars.BoosterPerks, _ => OnSettingChanged());
        Subs.CVar(_cfg, ClerkCVars.PatronGraceDays, _ => OnSettingChanged());
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _clerk.BecameReady -= CheckAll;
        _clerk.Heartbeat -= OnHeartbeat;
        _clerk.MemberChanged -= OnMemberChanged;
        _links.LinksChanged -= OnLinksChanged;
    }

    #region When to look

    private Task CheckAll()
    {
        // Anything can have happened while the bot was away.
        _retry.Worked();
        _everybody = true;
        return Start();
    }

    private void OnSettingChanged()
    {
        if (_clerk.State == ClerkState.Ready)
            _clerk.Hand(CheckAll);
    }

    private Task OnHeartbeat()
    {
        if (_clerk.Clock.GetUtcNow() >= _nextEverybody)
            _everybody = true;

        return _retry.IsPause || !_everybody && _people.Count == 0 && _accounts.Count == 0 ? Task.CompletedTask : Start();
    }

    private Task OnMemberChanged(ClerkMemberChange change)
    {
        if (_unused)
            return Task.CompletedTask;

        // The roles come with the news, so Discord need not be asked. That matters when many people get a role at once.
        _people[change.User] = change.Kind == ClerkMemberChangeKind.Left ? new HashSet<ulong>() : change.Roles;
        return Start();
    }

    private Task OnLinksChanged(ClerkLinkChange change)
    {
        if (_unused || _clerk.State == ClerkState.Off)
            return Task.CompletedTask;

        // What was heard from Discord last is as good as a question.
        _people.TryAdd(change.Discord, null);
        if (change.Kind == ClerkLinkChangeKind.Unlinked)
            _accounts.UnionWith(change.Players);

        // Their levels are gone from the database, so nothing would be found to have changed.
        if (change.Erased is { } erased)
            _untold.UnionWith(erased);

        // The person waits for an answer.
        _clerk.Hand(Start);
        return Task.CompletedTask;
    }

    /// <summary>
    /// Nobody waits for the check, because a big Discord server has a long list of members.
    /// </summary>
    private Task Start()
    {
        _ = Run();
        return Task.CompletedTask;
    }

    #endregion

    #region "/clerk check"

    private async Task<IReadOnlyList<ClerkCheckLine>> DescribeForCheck()
    {
        var lines = new List<ClerkCheckLine>();
        var rows = (await _db.GetDiscordPatronsAsync()).Where(row => row is { FromDiscord: true, State.EndedAt: null }).ToList();
        var used = Settings.Where(level => !string.IsNullOrWhiteSpace(_cfg.GetCVar(level.Setting))).ToList();
        if (used.Count == 0)
        {
            Add(true, "clerk-patrons-check-off", ("first", ClerkCVars.PatronRoleEmber.Name), ("last", ClerkCVars.PatronRoleLighthouse.Name));
        }
        else
        {
            var present = await _clerk.Discord.GetRoles();
            foreach (var (setting, tier) in used)
            {
                var feature = Loc.GetString("clerk-feature-patrons", ("level", NameOf(tier)));
                if (_clerk.Number(setting) is { } role && present.Any(r => r.Id == role))
                    Add(true, "clerk-check-role", ("feature", feature), ("role", $"<@&{role}>"));
                else
                    Add(false, "clerk-check-role-missing", ("feature", feature), ("setting", setting.Name));
            }

            if (!_cfg.GetCVar(ClerkCVars.BoosterPerks))
                Add(true, "clerk-patrons-check-boosters-off", ("setting", ClerkCVars.BoosterPerks.Name));
            else if (present.FirstOrDefault(r => r.IsBooster) is { } booster)
                Add(true, "clerk-patrons-check-boosters", ("role", $"<@&{booster.Id}>"), ("level", NameOf(BoosterTier)));
            else
                Add(true, "clerk-patrons-check-boosters-none", ("level", NameOf(BoosterTier)));
        }

        if (used.Count > 0 || rows.Count > 0)
        {
            Add(true, "clerk-patrons-check-count",
                ("count", rows.Count),
                ("leaving", rows.Count(row => row.State.RoleLostAt != null)),
                ("days", GraceDays));
        }

        if (_failed)
            Add(false, "clerk-patrons-check-failed");
        return lines;

        void Add(bool fine, string text, params (string, object)[] args)
        {
            lines.Add(new ClerkCheckLine(fine, Loc.GetString(text, args)));
        }
    }

    private string NameOf(int tier)
    {
        return ProtoMan.GetPatronTierByDatabaseId(tier) is { } proto ? Loc.GetString(proto.Name) : tier.ToString();
    }

    #endregion

    private int GraceDays => Math.Clamp(_cfg.GetCVar(ClerkCVars.PatronGraceDays), 0, MaxGraceDays);
}
