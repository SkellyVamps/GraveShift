// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Content.Server.Discord.DiscordLink;
using NetCord;
using NetCord.Rest;

namespace Content.Server._GraveShift.Discord;

/// <summary>
/// The real connection, on top of <see cref="DiscordLink"/>. It is thin and decides nothing.
/// </summary>
public sealed partial class NetCordClerkDiscord : IClerkDiscord, IPostInjectInit
{
    [Dependency] private DiscordLink _link = default!;

    public ClerkState State => _link.State;

    public ulong GuildId => _link.GuildId;

    public event Action<ClerkState>? StateChanged;
    public event Action<ClerkMessage>? MessageReceived;
    public event Action<IClerkInteraction>? InteractionReceived;
    public event Action<ClerkMemberChange>? MemberChanged;

    void IPostInjectInit.PostInject()
    {
        _link.StateChanged += state => StateChanged?.Invoke(state);
        _link.MemberChanged += change => MemberChanged?.Invoke(change);
        _link.OnMessageReceived += message =>
        {
            if (NetCordMapping.IsFromPerson(message))
                MessageReceived?.Invoke(NetCordMapping.FromMessage(message, _link.Guild));
        };
        _link.InteractionReceived += interaction =>
        {
            if (NetCordClerkInteraction.Read(interaction) is { } read)
                InteractionReceived?.Invoke(read);
        };
    }

    #region Helpers

    /// <summary>
    /// Every request goes through here. It runs on another thread, so that the main thread neither writes JSON nor holds up a request
    /// that has several steps.
    /// </summary>
    private async Task<T> Do<T>(Func<RestClient, Task<T>> work)
    {
        var rest = Rest;
        try
        {
            return await Task.Run(() => work(rest));
        }
        catch (Exception e)
        {
            throw NetCordMapping.ToError(e);
        }
    }

    private Task Do(Func<RestClient, Task> work)
    {
        return Do<object?>(async rest =>
        {
            await work(rest);
            return null;
        });
    }

    private RestClient Rest => _link.Rest ?? throw new ClerkException(ClerkErrorKind.Unreachable, "There is no bot.");

    private static async Task<ForumGuildChannel> GetForum(RestClient rest, ulong forum)
    {
        return await rest.GetChannelAsync(forum) as ForumGuildChannel
               ?? throw new ClerkException(ClerkErrorKind.Rejected, $"The channel {forum} is no forum.");
    }

    private static ulong NeedTag(ForumGuildChannel forum, string tag)
    {
        return NetCordMapping.FindTag(forum.AvailableTags, tag)
               ?? throw new ClerkException(ClerkErrorKind.Rejected, $"The forum {forum.Id} has no tag \"{tag}\".");
    }

    #endregion

    public Task RegisterCommands(IReadOnlyList<ClerkCommand> commands)
    {
        return Do(async rest =>
        {
            var application = _link.ApplicationId;
            if (application == 0)
                throw new ClerkException(ClerkErrorKind.Unreachable, "The bot has not logged in yet.");

            await rest.BulkOverwriteGuildApplicationCommandsAsync(application, GuildId, NetCordMapping.ToCommands(commands));
        });
    }

    #region Messages

    public Task<ulong> Send(ulong channel, ClerkPost post, string? nonce = null)
    {
        return Do(async rest => (await rest.SendMessageAsync(channel, NetCordMapping.ToMessage(post, nonce))).Id);
    }

    public Task Edit(ulong channel, ulong message, ClerkPost post)
    {
        return Do(rest => rest.ModifyMessageAsync(channel, message, NetCordMapping.ToEdit(post)));
    }

    public Task Delete(ulong channel, ulong message)
    {
        return Do(rest => rest.DeleteMessageAsync(channel, message));
    }

    public async Task<bool> SendPrivate(ulong user, ClerkPost post, string? nonce = null)
    {
        return await Do(async rest =>
        {
            try
            {
                var channel = await rest.GetDMChannelAsync(user);
                await rest.SendMessageAsync(channel.Id, NetCordMapping.ToMessage(post, nonce));
                return true;
            }
            catch (RestException e) when (NetCordMapping.IsNoPrivateMessages(e))
            {
                return false;
            }
        });
    }

    public Task<IReadOnlyList<ClerkMessage>> GetMessagesAfter(ulong thread, ulong message)
    {
        return Do<IReadOnlyList<ClerkMessage>>(async rest =>
        {
            // In this direction the library reads page after page and gives the oldest first.
            var after = new PaginationProperties<ulong> { From = message, Direction = PaginationDirection.After };
            var guild = _link.Guild;
            var found = new List<ClerkMessage>();
            await foreach (var one in rest.GetMessagesAsync(thread, after))
            {
                if (NetCordMapping.IsFromPerson(one))
                    found.Add(NetCordMapping.FromMessage(one, guild));
            }

            return found;
        });
    }

    #endregion

    #region Threads and forums

    public Task<ulong> OpenThread(ulong channel, string name, ulong? fromMessage = null)
    {
        return Do(async rest =>
        {
            NetCordMapping.Need("name of the thread", name, NetCordMapping.MaxThreadName);
            if (fromMessage is { } message)
            {
                var onMessage = new GuildThreadFromMessageProperties(name) { AutoArchiveDuration = ThreadArchiveDuration.OneWeek };
                return (await rest.CreateGuildThreadAsync(channel, message, onMessage)).Id;
            }

            // Without the kind Discord would make a private one.
            var alone = new GuildThreadProperties(name)
            {
                ChannelType = ChannelType.PublicGuildThread,
                AutoArchiveDuration = ThreadArchiveDuration.OneWeek,
            };
            return (await rest.CreateGuildThreadAsync(channel, alone)).Id;
        });
    }

    public Task<ulong> OpenForumPost(ulong forum, string title, ClerkPost first, string? tag)
    {
        return Do(async rest =>
        {
            NetCordMapping.Need("title of the forum post", title, NetCordMapping.MaxThreadName);
            var post = new ForumGuildThreadProperties(title, NetCordMapping.ToForumMessage(first))
            {
                AutoArchiveDuration = ThreadArchiveDuration.OneWeek,
            };
            if (tag != null)
                post.AppliedTags = [NeedTag(await GetForum(rest, forum), tag)];

            return (await rest.CreateForumGuildThreadAsync(forum, post)).Id;
        });
    }

    public Task<ulong?> FindForumPost(ulong forum, string titleStart, DateTimeOffset since)
    {
        return Do<ulong?>(async rest => (await rest.GetActiveGuildThreadsAsync(GuildId))
            .Where(t => t.ParentId == forum
                        && t.OwnerId == _link.BotId
                        && t.CreatedAt >= since
                        && t.Name.StartsWith(titleStart, StringComparison.Ordinal))
            .Select(t => (ulong?) t.Id)
            .FirstOrDefault());
    }

    public Task EnsureTags(ulong forum, IReadOnlyList<string> tags)
    {
        return Do(async rest =>
        {
            var found = await GetForum(rest, forum);
            if (NetCordMapping.AddTags(found.AvailableTags, tags) is { } all)
                await rest.ModifyGuildChannelAsync(forum, options => options.AvailableTags = all);
        });
    }

    public Task SetThread(ulong thread, bool? locked, bool? archived, string? tag = null)
    {
        return Do(async rest =>
        {
            ulong[]? tags = null;
            if (tag != null)
            {
                if (await rest.GetChannelAsync(thread) is not GuildThread { ParentId: { } parent })
                    throw new ClerkException(ClerkErrorKind.Rejected, $"The channel {thread} is no forum post.");
                tags = [NeedTag(await GetForum(rest, parent), tag)];
            }

            try
            {
                await rest.ModifyGuildChannelAsync(thread, options => Fill(options, archived));
            }
            catch (RestException e) when (NetCordMapping.IsArchivedThread(e))
            {
                // Nothing can be changed in an archived thread, so it is opened for a moment.
                await rest.ModifyGuildChannelAsync(thread, options => Fill(options, false));
                if (archived != false)
                    await rest.ModifyGuildChannelAsync(thread, options => options.Archived = true);
            }

            void Fill(GuildChannelOptions options, bool? archive)
            {
                options.Locked = locked;
                options.Archived = archive;
                options.AppliedTags = tags;
            }
        });
    }

    public Task DeleteThread(ulong thread)
    {
        return Do(async rest =>
        {
            // The same request deletes whole channels, so a wrong number must not get through.
            if (await rest.GetChannelAsync(thread) is not GuildThread)
                throw new ClerkException(ClerkErrorKind.Rejected, $"The channel {thread} is no thread, so it is not deleted.");

            await rest.DeleteChannelAsync(thread);
        });
    }

    public Task AddToThread(ulong thread, ulong user)
    {
        return Do(rest => rest.AddGuildThreadUserAsync(thread, user));
    }

    #endregion

    #region Members and roles

    public Task<ClerkMember?> GetMember(ulong user)
    {
        return Do<ClerkMember?>(async rest =>
        {
            try
            {
                return NetCordMapping.FromMember(await rest.GetGuildUserAsync(GuildId, user));
            }
            catch (RestException e) when (NetCordMapping.IsNoMember(e))
            {
                return null;
            }
        });
    }

    public async IAsyncEnumerable<ClerkMember> GetMembers()
    {
        // Page after page, 1000 members each. The list that the library keeps is never complete.
        await using var members = Rest.GetGuildUsersAsync(GuildId).GetAsyncEnumerator();
        while (await Next())
        {
            yield return NetCordMapping.FromMember(members.Current);
        }

        async Task<bool> Next()
        {
            try
            {
                return await members.MoveNextAsync();
            }
            catch (Exception e)
            {
                throw NetCordMapping.ToError(e);
            }
        }
    }

    public Task<ClerkSelf> GetSelf()
    {
        return Do(async rest =>
        {
            var self = await rest.GetGuildUserAsync(GuildId, _link.BotId);
            var roles = await rest.GetGuildRolesAsync(GuildId);
            var highest = roles.Where(r => self.RoleIds.Contains(r.Id)).Select(r => r.Position).DefaultIfEmpty(0).Max();
            var rights = NetCordMapping.ServerRights(GuildId, self.RoleIds, roles);
            return new ClerkSelf(self.Id, NetCordMapping.NameOf(self), highest, NetCordMapping.FromRights(rights));
        });
    }

    public Task<IReadOnlyList<ClerkRole>> GetRoles()
    {
        return Do<IReadOnlyList<ClerkRole>>(async rest => (await rest.GetGuildRolesAsync(GuildId)).Select(NetCordMapping.FromRole).ToList());
    }

    public Task<ulong> CreateRole(string name, uint color, bool mentionable)
    {
        return Do(async rest =>
        {
            var role = new RoleProperties
            {
                Name = NetCordMapping.Need("name of the role", name, 100),
                Color = NetCordMapping.ToColor(color),
                // Without this it would get the rights that everybody has.
                Permissions = default(Permissions),
                Mentionable = mentionable,
            };
            return (await rest.CreateGuildRoleAsync(GuildId, role)).Id;
        });
    }

    public Task SetMemberRole(ulong user, ulong role, bool has, string reason)
    {
        return Do(rest => has
            ? rest.AddGuildUserRoleAsync(GuildId, user, role, NetCordMapping.ToReason(reason))
            : rest.RemoveGuildUserRoleAsync(GuildId, user, role, NetCordMapping.ToReason(reason)));
    }

    #endregion

    public Task<ClerkChannelCheck> CheckChannel(ulong channel, ulong? role = null)
    {
        return Do(async rest =>
        {
            if (await FindChannel(rest, channel) is not { } found)
                return ClerkChannelCheck.Missing;

            // A thread has no exceptions of its own, those of its channel count.
            var place = found is GuildThread { ParentId: { } parent } ? await FindChannel(rest, parent) : found;
            if (place == null)
                return ClerkChannelCheck.Missing;

            ulong? user = null;
            IReadOnlyList<ulong> has;
            var roles = await rest.GetGuildRolesAsync(GuildId);
            if (role is { } one)
            {
                if (roles.All(r => r.Id != one))
                    throw new ClerkException(ClerkErrorKind.Gone, $"There is no role {one}.");
                has = [one];
            }
            else
            {
                user = _link.BotId;
                has = (await rest.GetGuildUserAsync(GuildId, _link.BotId)).RoleIds;
            }

            var server = NetCordMapping.ServerRights(GuildId, has, roles);
            var rights = NetCordMapping.ChannelRights(GuildId, user, has, server, place.PermissionOverwrites);
            return new ClerkChannelCheck(true, NetCordMapping.FromChannel(found), found.Name, NetCordMapping.FromRights(rights));
        });
    }

    /// <summary>
    /// A channel of our Discord server, or null if it is gone, out of sight or somewhere else.
    /// </summary>
    private async Task<IGuildChannel?> FindChannel(RestClient rest, ulong channel)
    {
        try
        {
            return await rest.GetChannelAsync(channel) is IGuildChannel found && found.GuildId == GuildId ? found : null;
        }
        catch (RestException e) when (e.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
        {
            return null;
        }
    }
}
