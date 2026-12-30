// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Common.ServerCurrency;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.StaffMenu;
using Content.Goobstation.Server.ServerCurrency;
using Content.Server._GraveShift.Discord;
using Content.Server._RMC14.LinkAccount;
using Content.Server.Administration;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.Database;
using Content.Server.Players.PlayTimeTracking;
using Content.Shared.Administration;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Goobstation.Server._GraveShift.Discord.Linking;

public enum ClerkLinkChangeKind : byte
{
    Linked,
    Unlinked,

    /// <summary>Another of the linked accounts counts for this person now.</summary>
    MainChanged,
}

/// <summary>
/// Something changed about the links of a person on Discord.
/// </summary>
/// <param name="Players">The accounts that were linked or unlinked, or the new main account.</param>
public sealed record ClerkLinkChange(ulong Discord, ClerkLinkChangeKind Kind, IReadOnlyList<NetUserId> Players)
{
    /// <summary>
    /// Every account that was ever linked to the person, if all their data was removed. Otherwise null.
    /// </summary>
    public IReadOnlyCollection<NetUserId>? Erased { get; init; }

    /// <summary>
    /// Sentences for somebody who has just linked themselves, finished for Discord. They stand at the end of the answer.
    /// </summary>
    public List<string> Notes { get; } = new();
}

/// <summary>
/// Links people on Discord with their game accounts: by a code from the lobby, or by staff.
/// </summary>
/// <remarks>
/// A link makes somebody a player to the bot, nothing more. Staff rights count on Discord only after the owner of the account has
/// typed "clerkconfirm" in the game, so neither a stolen code nor other staff can hand them over.
/// </remarks>
public sealed partial class ClerkLinkSystem : EntitySystem
{
    /// <summary>
    /// The key of the role "Linked", see <see cref="ClerkSystem.GetRole"/>.
    /// </summary>
    public const string LinkedRole = "linked";

    private static readonly TimeSpan CoinInterval = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan EraseInterval = TimeSpan.FromHours(1);

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private ClerkStaffMenuSystem _menu = default!;
    [Dependency] private ServerCurrencySystem _currencySystem = default!;
    [Dependency] private ICommonCurrencyManager _currency = default!;
    [Dependency] private IServerDbManager _db = default!;
    [Dependency] private IAdminManager _admins = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private LinkAccountManager _patrons = default!;
    [Dependency] private PlayTimeTrackingManager _playTime = default!;
    [Dependency] private UserDbDataManager _userData = default!;

    /// <summary>
    /// After a link was made or ended, or another account became the main one. The database has it already. The answer to whoever did
    /// it waits for this, so only start longer work here and do not wait for it.
    /// </summary>
    public event Func<ClerkLinkChange, Task>? LinksChanged;

    private DateTimeOffset _nextCoins;
    private DateTimeOffset _nextErase;

    /// <summary>
    /// Whether staff know that the role can't be handed out.
    /// </summary>
    private bool _roleFault;

    /// <summary>
    /// Set when somebody may have the wrong role because Discord did not answer.
    /// </summary>
    private ClerkRetry _roleRetry = default!;

    /// <summary>
    /// How many changes of roles wait in the outbox.
    /// </summary>
    private int _roleChanges;

    public override void Initialize()
    {
        base.Initialize();

        _roleRetry = new ClerkRetry(_clerk);

        InitializePlayers();
        InitializeStaff();
        _clerk.AddRole(LinkedRole, Loc.GetString("clerk-linked-role"));

        _clerk.BecameReady += OnReady;
        _clerk.RolesMade += CompareRoles;
        _clerk.MemberChanged += OnMemberChanged;
        _clerk.Heartbeat += OnHeartbeat;
        _players.PlayerStatusChanged += OnPlayerStatus;
        _admins.OnPermsChanged += OnPermsChanged;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _clerk.BecameReady -= OnReady;
        _clerk.RolesMade -= CompareRoles;
        _clerk.MemberChanged -= OnMemberChanged;
        _clerk.Heartbeat -= OnHeartbeat;
        _players.PlayerStatusChanged -= OnPlayerStatus;
        _admins.OnPermsChanged -= OnPermsChanged;
    }

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        var session = args.Session;
        if (args.NewStatus == SessionStatus.Disconnected)
        {
            _waiting.Remove(session.UserId);
            _asked.Remove(session.UserId);
            return;
        }

        if (args.NewStatus != SessionStatus.InGame || _clerk.State == ClerkState.Off)
            return;

        _clerk.Hand(async () =>
        {
            if (session.Status != SessionStatus.InGame)
                return;

            // The playtime comes with the other data of the player.
            await _userData.WaitLoadComplete(session);
            await Try(() => PayCoins(session.UserId));
            await Try(() => TellOwner(session.UserId));
            await AskToConfirm(session.UserId);
        });
    }

    private void OnPermsChanged(AdminPermsChangedEventArgs args)
    {
        if (args.IsAdmin && _clerk.State != ClerkState.Off)
            _clerk.Hand(() => AskToConfirm(args.Player.UserId));
    }

    private Task OnReady()
    {
        // Look at everything soon, whatever was planned before.
        _nextCoins = default;
        _nextErase = default;
        return CompareRoles();
    }

    private async Task OnHeartbeat()
    {
        var now = _clerk.Clock.GetUtcNow();
        if (now >= _nextCoins)
        {
            _nextCoins = now + CoinInterval;
            await PayWaiting();
        }

        // What still waits in the outbox would only be handed in twice.
        if (_roleRetry.IsTime && _roleChanges == 0 && _clerk.State == ClerkState.Ready)
            await CompareRoles();

        if (now >= _nextErase)
        {
            _nextErase = now + EraseInterval;
            await EraseWaiting();
        }
    }

    /// <summary>
    /// What has to happen after a new link, whoever made it. A fault in one step does not stop the others, since the link stands.
    /// </summary>
    /// <returns>What other features want the person to know.</returns>
    private async Task<IReadOnlyList<string>> AfterLink(ulong discord, NetUserId player, string name)
    {
        _asked.Remove(player);
        await Try(() => UpdateRole(discord));
        var notes = await RaiseLinksChanged(new ClerkLinkChange(discord, ClerkLinkChangeKind.Linked, [player]));
        await Try(() => ReloadWindow(player));
        await Try(async () =>
        {
            if (await _clerk.Rights.IsStaff(player))
                TellStaff("clerk-staff-linked", discord, ("name", name));
        });
        await Try(() => TellOwner(player));
        await Try(() => AskToConfirm(player));
        await Try(() => WarnOfBans(discord, player, name));
        return notes;
    }

    /// <summary>
    /// What has to happen after links have ended.
    /// </summary>
    /// <param name="erased">See <see cref="ClerkLinkChange.Erased"/>.</param>
    private async Task AfterUnlink(ulong discord, IEnumerable<NetUserId> ended, IReadOnlyCollection<NetUserId>? erased = null)
    {
        var players = ended.ToList();
        await Try(() => UpdateRole(discord));
        await RaiseLinksChanged(new ClerkLinkChange(discord, ClerkLinkChangeKind.Unlinked, players) { Erased = erased });
        foreach (var player in players)
        {
            _waiting.Remove(player);
            _asked.Remove(player);
            await Try(() => ReloadWindow(player));
        }
    }

    private async Task<IReadOnlyList<string>> RaiseLinksChanged(ClerkLinkChange change)
    {
        foreach (var handler in LinksChanged?.GetInvocationList().Cast<Func<ClerkLinkChange, Task>>() ?? [])
        {
            await Try(() => handler(change));
        }

        return change.Notes;
    }

    private async Task Try(Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (Exception e)
        {
            Log.Error($"Error after a change of a link with Discord:\n{e}");
        }
    }

    /// <summary>
    /// The window in the lobby says whether the account is linked.
    /// </summary>
    private async Task ReloadWindow(NetUserId player)
    {
        if (_players.TryGetSessionById(player, out var session) && session.Status == SessionStatus.InGame)
            await _patrons.ReloadPatron(session);
    }

    /// <summary>
    /// Tells the owner of a game account in the game who it was linked to, in case that was not them. If they are away, they hear it
    /// when they come in next.
    /// </summary>
    private async Task TellOwner(NetUserId player)
    {
        if (await _db.GetDiscordLinkAsync(player) is not { OwnerTold: false } link)
            return;

        var name = await DescribePerson(link.Discord);
        if (!_players.TryGetSessionById(player, out var session) || session.Status != SessionStatus.InGame)
            return;

        _chat.DispatchServerMessage(session, Loc.GetString("clerk-link-owner", ("discord", name)));
        await _db.SetDiscordLinkToldAsync(player, link.Discord);
    }

    /// <summary>
    /// Tells staff something about a link, in the staff log and in the game.
    /// </summary>
    private void TellStaff(string text, ulong discord, params (string, object)[] args)
    {
        _clerk.StaffLog.Notice(Loc.GetString(text, [("discord", ClerkText.Person(discord)), .. args]), discord);
        _chat.SendAdminAnnouncement(ClerkText.OneLine(Loc.GetString(text, [("discord", $"Discord {discord}"), .. args])));
    }

    #region The role

    private Task OnMemberChanged(ClerkMemberChange change)
    {
        return change.Kind == ClerkMemberChangeKind.Joined ? UpdateRole(change.User, joined: true) : Task.CompletedTask;
    }

    /// <summary>
    /// Gives or takes the role "Linked", as the database says now.
    /// </summary>
    /// <param name="joined">They have just joined, so they have no role that could be taken.</param>
    private async Task UpdateRole(ulong discord, bool joined = false)
    {
        // Without a connection, all roles are compared when it is back.
        if (_clerk.State != ClerkState.Ready)
            return;

        try
        {
            // A crowd of strangers must not fill the queue for roles.
            if (joined && await _db.GetMainDiscordLinkAsync(discord) == null)
                return;

            if (await _clerk.GetRole(LinkedRole) is not { } role || await _clerk.Discord.GetMember(discord) == null)
                return;

            var linked = await _db.GetMainDiscordLinkAsync(discord) != null;
            _ = SetRole(discord, role, linked);
        }
        catch
        {
            _roleRetry.Failed();
            throw;
        }
    }

    /// <summary>
    /// Compares the role of everybody with the database: links may have changed while the bot was away or had no role.
    /// </summary>
    private async Task CompareRoles()
    {
        try
        {
            await CompareRolesNow();
            _roleRetry.Worked();
        }
        catch (ClerkException e)
        {
            _roleRetry.Failed();
            Log.Warning($"The role for linked people could not be compared ({e.Kind}): {e.Message}");
        }
        catch
        {
            _roleRetry.Failed();
            throw;
        }
    }

    private async Task CompareRolesNow()
    {
        if (await _clerk.GetRole(LinkedRole) is not { } role)
            return;

        if ((await _clerk.Discord.GetRoles()).All(r => r.Id != role))
        {
            ReportRoleFault();
            return;
        }

        var members = new List<ClerkMember>();
        await foreach (var member in _clerk.Discord.GetMembers())
        {
            if (!member.IsBot)
                members.Add(member);
        }

        // Read after the members, so that a link made in the meantime counts.
        var linked = (await _db.GetLinkedDiscordsAsync()).ToHashSet();
        foreach (var member in members.Where(m => m.Roles.Contains(role) != linked.Contains(m.Id)))
        {
            _ = SetRole(member.Id, role, linked.Contains(member.Id));
        }
    }

    // Nobody waits for it, because the changes of all people together go through one slow queue.
    private async Task SetRole(ulong discord, ulong role, bool has)
    {
        _roleChanges++;
        try
        {
            await _clerk.Outbox.SetRole(discord, role, has, Loc.GetString(has ? "clerk-linked-role-given" : "clerk-linked-role-taken"));
            _roleFault = false;
        }
        catch (OperationCanceledException)
        {
            // The connection is gone. Everything is compared when it is back.
        }
        catch (ClerkException e)
        {
            // The outbox has written it into the log. The person may also have left, which is no fault.
            if (e.Kind == ClerkErrorKind.Forbidden)
                ReportRoleFault();
            else if (e.Kind != ClerkErrorKind.Gone)
                _roleRetry.Failed();
        }
        finally
        {
            _roleChanges--;
        }
    }

    private void ReportRoleFault()
    {
        if (_roleFault)
            return;

        _roleFault = true;
        _clerk.StaffLog.Notice(Loc.GetString("clerk-linked-role-fault", ("role", Loc.GetString("clerk-linked-role"))));
    }

    #endregion
}
