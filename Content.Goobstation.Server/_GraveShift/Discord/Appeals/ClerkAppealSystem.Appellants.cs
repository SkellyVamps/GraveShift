// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Linking;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;

namespace Content.Goobstation.Server._GraveShift.Discord.Appeals;

// The role "Appellant". Writing in the forum needs a role, and somebody with a code from the ban screen may not be linked. Discord can't limit
// a role to one post, so the bot takes away what such a person writes in somebody else's.
public sealed partial class ClerkAppealSystem
{
    /// <summary>
    /// The key of the role, see <see cref="ClerkSystem.GetRole"/>.
    /// </summary>
    public const string AppellantRole = "appellant";

    private static readonly TimeSpan AppellantHintPause = TimeSpan.FromDays(1);

    /// <summary>
    /// Who should have the role or not, as far as Discord knows it already.
    /// </summary>
    private readonly Dictionary<ulong, bool> _appellants = new();

    /// <summary>
    /// How many changes of the role still wait in the slow queue, for each person who has any.
    /// </summary>
    private readonly Dictionary<ulong, int> _appellantChanges = new();

    /// <summary>
    /// The public posts of open appeals, and who may write in each with this role.
    /// </summary>
    private readonly Dictionary<ulong, ulong?> _watchedPosts = new();

    private ClerkRetry _appellantRetry = default!;
    private bool _appellantFault;

    private void InitializeAppellants()
    {
        _appellantRetry = new ClerkRetry(_clerk);
        _clerk.AddRole(AppellantRole, Loc.GetString("clerk-appeal-role"), wanted: () => IsOn);
        _clerk.AddCheck(CheckAppealRights);

        _clerk.BecameReady += CompareAppellantsSoon;
        _clerk.RolesMade += CompareAppellantsSoon;
        _clerk.Heartbeat += CompareAppellantsAgain;
        _clerk.MemberChanged += OnAppellantMember;
        _clerk.MessageReceived += OnPostMessage;
        _links.LinksChanged += OnAppellantLink;
    }

    private void ShutdownAppellants()
    {
        _clerk.BecameReady -= CompareAppellantsSoon;
        _clerk.RolesMade -= CompareAppellantsSoon;
        _clerk.Heartbeat -= CompareAppellantsAgain;
        _clerk.MemberChanged -= OnAppellantMember;
        _clerk.MessageReceived -= OnPostMessage;
        _links.LinksChanged -= OnAppellantLink;
    }

    #region Giving and taking

    private Task KeepAppellant(BanAppealInfo appeal)
    {
        return appeal.Discord is { } user ? UpdateAppellant(user) : Task.CompletedTask;
    }

    /// <summary>
    /// Only people without a link need it, and only as long as they have an open appeal with a public post.
    /// </summary>
    private async Task<bool> NeedsAppellant(ulong user)
    {
        if (!IsOn || await _db.GetMainDiscordLinkAsync(user) != null)
            return false;

        var guild = _clerk.Discord.GuildId;
        return (await _db.GetBanAppealsOfAsync(user))
            .Any(appeal => appeal is { IsOpen: true, IsPublic: true, ForumThread: not null } && appeal.Guild == guild);
    }

    private async Task UpdateAppellant(ulong user)
    {
        if (_clerk.State != ClerkState.Ready)
            return;

        var needs = await NeedsAppellant(user);
        if (_appellants.TryGetValue(user, out var known) && known == needs || await _clerk.GetRole(AppellantRole) is not { } role)
            return;

        // Whoever is not here gets it when they join.
        var member = await _clerk.Discord.GetMember(user);
        var turned = _appellants.TryGetValue(user, out known) && known != needs;
        _appellants[user] = needs;

        // An older change may still be on its way, and then the roles of now say nothing. One change too many does no harm.
        if (member != null && (turned || _appellantChanges.ContainsKey(user) || member.Roles.Contains(role) != needs))
            _ = SetAppellant(user, role, needs);
    }

    // Nobody waits for it, because the changes of all people together go through one slow queue.
    private async Task SetAppellant(ulong user, ulong role, bool has)
    {
        _appellantChanges[user] = _appellantChanges.GetValueOrDefault(user) + 1;
        try
        {
            await _clerk.Outbox.SetRole(user, role, has, Loc.GetString(has ? "clerk-appeal-role-given" : "clerk-appeal-role-taken"));
            _appellantFault = false;
        }
        catch (OperationCanceledException)
        {
            // The connection is gone. Everything is compared when it is back.
            _appellants.Remove(user);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Forbidden)
        {
            if (_appellantFault)
                return;

            _appellantFault = true;
            _clerk.StaffLog.Notice(Loc.GetString("clerk-appeal-role-fault"));
        }
        catch (ClerkException e)
        {
            // The outbox has written it into the log.
            if (e.Kind != ClerkErrorKind.Gone)
            {
                _appellants.Remove(user);
                _appellantRetry.Failed();
            }
        }
        finally
        {
            if (--_appellantChanges[user] == 0)
                _appellantChanges.Remove(user);
        }
    }

    private Task CompareAppellantsSoon()
    {
        // The work on the open appeals gives the role to everybody who should have it.
        _appellants.Clear();
        _nextWork = default;
        _clerk.Hand(CompareAppellants);
        return Task.CompletedTask;
    }

    private Task CompareAppellantsAgain()
    {
        return _appellantRetry.IsTime && _clerk.State == ClerkState.Ready ? CompareAppellants() : Task.CompletedTask;
    }

    /// <summary>
    /// Looks at everybody who has the role: their appeal may have been closed while the bot was away.
    /// </summary>
    private Task CompareAppellants()
    {
        return TryAppellants(async () =>
        {
            if (await _clerk.GetRole(AppellantRole) is not { } role)
                return;

            var have = new List<ulong>();
            await foreach (var member in _clerk.Discord.GetMembers())
            {
                if (!member.IsBot && member.Roles.Contains(role))
                    have.Add(member.Id);
            }

            foreach (var user in have)
            {
                await UpdateAppellant(user);
            }

            _appellantRetry.Worked();
        });
    }

    private async Task TryAppellants(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (ClerkException e)
        {
            _appellantRetry.Failed();
            Log.Warning($"The role for people with an appeal could not be compared ({e.Kind}): {e.Message}");
        }
    }

    private Task OnAppellantMember(ClerkMemberChange change)
    {
        if (change.Kind == ClerkMemberChangeKind.Changed)
            return Task.CompletedTask;

        // Whoever leaves loses all roles.
        _appellants.Remove(change.User);
        return change.Kind == ClerkMemberChangeKind.Joined
            ? TryAppellants(async () =>
            {
                // Discord must not be asked about every stranger.
                if (await NeedsAppellant(change.User))
                    await UpdateAppellant(change.User);
            })
            : Task.CompletedTask;
    }

    private Task OnAppellantLink(ClerkLinkChange change)
    {
        // Data may have been removed, so public posts have to go. The next heartbeat looks for them.
        if (change.Kind == ClerkLinkChangeKind.Unlinked)
            _nextWork = default;

        return TryAppellants(() => UpdateAppellant(change.Discord));
    }

    #endregion

    #region Writing in somebody else's post

    private void WatchPost(BanAppealInfo appeal, ulong thread)
    {
        if (appeal.IsOpen)
            _watchedPosts[thread] = appeal.Discord;
        else
            StopWatchingPost(thread);
    }

    private void StopWatchingPost(ulong thread) => _watchedPosts.Remove(thread);

    private async Task OnPostMessage(ClerkMessage message)
    {
        if (!IsOn || !_watchedPosts.TryGetValue(message.Channel, out var owner) || owner == message.User)
            return;

        try
        {
            // Linked players may write everywhere, and staff who are not linked do not have this role.
            if (await _db.GetMainDiscordLinkAsync(message.User) != null
                || await _clerk.GetRole(AppellantRole) is not { } role
                || (await _clerk.Discord.GetMember(message.User))?.Roles.Contains(role) != true)
            {
                return;
            }

            await _clerk.Outbox.Delete(message.Channel, message.Id);
        }
        catch (ClerkException e)
        {
            Log.Warning($"A message in the public post of somebody else could not be taken away ({e.Kind}): {e.Message}");
            return;
        }

        if (!_clerk.Flood.FirstIn(AppellantHintPause, message.User, AppellantRole))
            return;

        _ = _clerk.Outbox.Send(message.Channel,
            new ClerkPost(Loc.GetString("clerk-appeal-not-yours", ("person", ClerkText.Person(message.User)))),
            ClerkPatience.DropWhileOffline);
    }

    #endregion

    /// <summary>
    /// What the rights of the bot itself do not say: whether players may write in the forum, and whether the channel for staff is hidden.
    /// </summary>
    private async Task<IReadOnlyList<ClerkCheckLine>> CheckAppealRights()
    {
        var set = new[] { ClerkCVars.AppealChannel, ClerkCVars.AppealForum, ClerkCVars.AppealStaffChannel }.Count(s => _clerk.Number(s) != null);
        if (set == 0)
            return [];

        if (_clerk.Number(ClerkCVars.AppealForum) is not { } forum || _clerk.Number(ClerkCVars.AppealStaffChannel) is not { } staff || !IsOn)
            return [new ClerkCheckLine(false, Loc.GetString("clerk-appeal-check-partly"))];

        const ClerkPermissions write = ClerkPermissions.ViewChannel | ClerkPermissions.ReadHistory | ClerkPermissions.SendInThreads;
        var lines = new List<ClerkCheckLine>();
        var looked = 0;
        foreach (var (key, name) in new[] { (ClerkLinkSystem.LinkedRole, "clerk-linked-role"), (AppellantRole, "clerk-appeal-role") })
        {
            // The core says itself that a role or a channel is missing.
            if (await _clerk.GetRole(key) is not { } role)
                continue;

            void Fault(string text) => lines.Add(new ClerkCheckLine(false, Loc.GetString(text, ("role", Loc.GetString(name)))));
            try
            {
                var inForum = await _clerk.Discord.CheckChannel(forum, role);
                var inStaff = await _clerk.Discord.CheckChannel(staff, role);
                if (!inForum.Exists || !inStaff.Exists)
                    continue;

                looked++;
                if ((write & ~inForum.Rights) != ClerkPermissions.None)
                    Fault("clerk-appeal-check-write");
                if ((inForum.Rights & ClerkPermissions.SendMessages) != ClerkPermissions.None)
                    Fault("clerk-appeal-check-own-posts");
                if ((inStaff.Rights & ClerkPermissions.ViewChannel) != ClerkPermissions.None)
                    Fault("clerk-appeal-check-seen");
            }
            catch (ClerkException e) when (e.Kind != ClerkErrorKind.Gone)
            {
                Fault("clerk-appeal-check-unknown");
            }
            catch (ClerkException)
            {
                // The role was deleted on Discord. The core says that too.
            }
        }

        if (lines.Count == 0 && looked == 2)
            lines.Add(new ClerkCheckLine(true, Loc.GetString("clerk-appeal-check-fine")));
        return lines;
    }
}
