// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Content.Server._GraveShift.Discord;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// A message on the fake Discord.
/// </summary>
public sealed class FakeMessage
{
    public required ulong Id { get; init; }

    /// <summary>
    /// The channel or thread, or the number of the person for a private message.
    /// </summary>
    public required ulong Channel { get; init; }

    /// <summary>
    /// What it says now.
    /// </summary>
    public required ClerkPost Post { get; set; }

    /// <summary>
    /// Every version of it, the first one included.
    /// </summary>
    public List<ClerkPost> Versions { get; } = new();

    public string? Nonce { get; init; }

    public bool Private { get; init; }

    public bool Deleted { get; set; }
}

public sealed class FakeThread
{
    public required ulong Id { get; init; }
    public required ulong Parent { get; init; }
    public required string Name { get; init; }
    public bool Forum { get; init; }
    public bool Locked { get; set; }
    public bool Archived { get; set; }
    public bool Deleted { get; set; }
    public string? Tag { get; set; }
    public HashSet<ulong> Added { get; } = new();
}

public sealed class FakeRole
{
    public required ulong Id { get; init; }
    public required string Name { get; init; }
    public uint Color { get; init; }
    public bool Mentionable { get; init; }
    public int Position { get; set; }
    public bool Booster { get; init; }
}

/// <summary>
/// A Discord server that only exists in memory. It remembers all that the bot does and can refuse or delay it.
/// </summary>
/// <remarks>
/// The bot calls it from several threads, so everything goes through one lock. Tests read it while the bot is idle.
/// </remarks>
public sealed class FakeClerkDiscord : IClerkDiscord
{
    public const ulong Guild = 9000;

    /// <summary>
    /// The bot itself.
    /// </summary>
    public const ulong Bot = 9001;

    private readonly object _lock = new();
    // Shared by all tests: on Discord no number comes twice, and the bot ignores what it has seen before.
    private static ulong _lastId = 100_000;

    public ClerkState State { get; private set; } = ClerkState.Ready;

    public ulong GuildId => Guild;

    public event Action<ClerkState>? StateChanged;
    public event Action<ClerkMessage>? MessageReceived;
    public event Action<IClerkInteraction>? InteractionReceived;
    public event Action<ClerkMemberChange>? MemberChanged;

    /// <summary>
    /// All messages of the bot in the order in which they arrived, private ones and deleted ones too.
    /// </summary>
    public List<FakeMessage> Messages { get; } = new();

    public List<FakeThread> Threads { get; } = new();

    public List<FakeRole> Roles { get; } = new();

    /// <summary>
    /// The members of the server. Whoever is missing here is not on the Discord server.
    /// </summary>
    public Dictionary<ulong, ClerkMember> Members { get; } = new();

    /// <summary>
    /// Channels that exist. With <see cref="AnyChannel"/>, all others are text channels with all rights.
    /// </summary>
    public Dictionary<ulong, ClerkChannelCheck> Channels { get; } = new();

    public bool AnyChannel { get; set; } = true;

    /// <summary>
    /// What a role may do in a channel, for those roles that do not have all rights there.
    /// </summary>
    public Dictionary<(ulong Channel, ulong Role), ClerkPermissions> RoleRights { get; } = new();

    /// <summary>
    /// The tags of each forum.
    /// </summary>
    public Dictionary<ulong, HashSet<string>> Tags { get; } = new();

    /// <summary>
    /// The commands that were registered last.
    /// </summary>
    public IReadOnlyList<ClerkCommand> Commands { get; private set; } = [];

    /// <summary>
    /// People who accept no private messages.
    /// </summary>
    public HashSet<ulong> NoPrivate { get; } = new();

    /// <summary>
    /// What people wrote, for <see cref="IClerkDiscord.GetMessagesAfter"/>.
    /// </summary>
    public List<ClerkMessage> Written { get; } = new();

    public ClerkSelf Self { get; set; } = new(Bot, "Night Clerk", 100, (ClerkPermissions) ~0);

    /// <summary>
    /// Called before everything the bot does, with the name of the method. An exception that it returns is thrown.
    /// </summary>
    public Func<string, ClerkException?>? Fail { get; set; }

    /// <summary>
    /// The same, but called afterwards: it has worked, and only the answer gets lost.
    /// </summary>
    public Func<string, ClerkException?>? FailAfter { get; set; }

    /// <summary>
    /// Called before everything the bot does, with the name of the method. The bot has to wait for the task.
    /// </summary>
    public Func<string, Task>? Wait { get; set; }

    /// <summary>
    /// Every call of the bot by the name of the method, those that failed too.
    /// </summary>
    public List<string> Calls { get; } = new();

    #region What happens on Discord

    public void SetState(ClerkState state)
    {
        State = state;
        StateChanged?.Invoke(state);
    }

    /// <summary>
    /// Sends an interaction to the bot. Twice the same one is what Discord sometimes does.
    /// </summary>
    public void Interact(FakeInteraction interaction)
    {
        InteractionReceived?.Invoke(interaction);
    }

    public ClerkMessage Write(ulong user, ulong channel, string text, bool attachments = false, Dictionary<ulong, string>? names = null, bool heard = true)
    {
        var message = new ClerkMessage(NextId(), channel, user, text, attachments, DateTimeOffset.UtcNow, names ?? new());
        lock (_lock)
        {
            Written.Add(message);
        }

        // A line that was written while the bot was away is only found by asking for it.
        if (heard)
            MessageReceived?.Invoke(message);
        return message;
    }

    public void Join(ulong user, string name)
    {
        var member = new ClerkMember(user, name, false, new HashSet<ulong>());
        lock (_lock)
        {
            Members[user] = member;
        }

        MemberChanged?.Invoke(new ClerkMemberChange(user, ClerkMemberChangeKind.Joined, member.Roles));
    }

    public void Leave(ulong user)
    {
        lock (_lock)
        {
            Members.Remove(user);
        }

        MemberChanged?.Invoke(new ClerkMemberChange(user, ClerkMemberChangeKind.Left, new HashSet<ulong>()));
    }

    /// <summary>
    /// Somebody else than the bot changes the roles of a member.
    /// </summary>
    public void ChangeRoles(ulong user, params ulong[] roles)
    {
        var set = roles.ToHashSet();
        lock (_lock)
        {
            Members[user] = Members[user] with { Roles = set };
        }

        MemberChanged?.Invoke(new ClerkMemberChange(user, ClerkMemberChangeKind.Changed, set));
    }

    public ulong NextId() => Interlocked.Increment(ref _lastId);

    #endregion

    #region What the bot does

    /// <summary>
    /// Every call of the bot goes through here.
    /// </summary>
    internal async Task<T> Do<T>(string method, Func<T> work)
    {
        lock (_lock)
        {
            Calls.Add(method);
        }

        if (Wait is { } wait)
            await wait(method);
        if (Fail?.Invoke(method) is { } error)
            throw error;

        T result;
        lock (_lock)
        {
            result = work();
        }

        return FailAfter?.Invoke(method) is { } lost ? throw lost : result;
    }

    private static ClerkException Gone(string what) => new(ClerkErrorKind.Gone, $"There is no such {what}.");

    public Task RegisterCommands(IReadOnlyList<ClerkCommand> commands)
    {
        return Do(nameof(RegisterCommands), () => Commands = commands);
    }

    public Task<ulong> Send(ulong channel, ClerkPost post, string? nonce = null)
    {
        return Do(nameof(Send), () =>
        {
            // The same nonce again is the same message.
            if (nonce != null && Messages.Find(m => m.Nonce == nonce && m.Channel == channel) is { } old)
                return old.Id;

            Unarchive(channel);
            return Add(NextId(), channel, post, nonce);
        });
    }

    /// <summary>
    /// As on Discord, a new message wakes up a sleeping thread. A locked one has to be opened first.
    /// </summary>
    private void Unarchive(ulong channel)
    {
        if (Threads.Find(t => t.Id == channel) is not { } thread)
            return;

        if (thread.Deleted)
            throw Gone("thread");
        if (thread is { Archived: true, Locked: true })
            throw new ClerkException(ClerkErrorKind.Rejected, "The thread is archived.");
        thread.Archived = false;
    }

    private ulong Add(ulong id, ulong channel, ClerkPost post, string? nonce = null, bool isPrivate = false)
    {
        var message = new FakeMessage { Id = id, Channel = channel, Post = post, Nonce = nonce, Private = isPrivate };
        message.Versions.Add(post);
        Messages.Add(message);
        return id;
    }

    private FakeMessage Find(ulong channel, ulong message)
    {
        return Messages.Find(m => m.Channel == channel && m.Id == message && !m.Deleted) ?? throw Gone("message");
    }

    public Task Edit(ulong channel, ulong message, ClerkPost post)
    {
        return Do(nameof(Edit), () =>
        {
            var found = Find(channel, message);
            found.Post = post;
            found.Versions.Add(post);
            return true;
        });
    }

    public Task Delete(ulong channel, ulong message)
    {
        return Do(nameof(Delete), () =>
        {
            if (Written.RemoveAll(m => m.Channel == channel && m.Id == message) == 0)
                Find(channel, message).Deleted = true;
            return true;
        });
    }

    public Task<ulong> OpenThread(ulong channel, string name, ulong? fromMessage = null)
    {
        return Do(nameof(OpenThread), () =>
        {
            // On Discord too, a thread has the number of its message, and a message has only one.
            if (fromMessage is { } message)
            {
                Find(channel, message);
                if (Threads.Any(t => t.Id == message))
                    throw new ClerkException(ClerkErrorKind.Rejected, "The message has a thread already.");
            }

            var thread = new FakeThread { Id = fromMessage ?? NextId(), Parent = channel, Name = name };
            Threads.Add(thread);
            return thread.Id;
        });
    }

    public Task<ulong> OpenForumPost(ulong forum, string title, ClerkPost first, string? tag)
    {
        return Do(nameof(OpenForumPost), () =>
        {
            CheckTag(forum, tag);
            var thread = new FakeThread { Id = NextId(), Parent = forum, Name = title, Forum = true, Tag = tag };
            Threads.Add(thread);
            return Add(thread.Id, thread.Id, first);
        });
    }

    // The clock of a test has nothing to do with the time here, so the age of a post does not count.
    public Task<ulong?> FindForumPost(ulong forum, string titleStart, DateTimeOffset since)
    {
        return Do(nameof(FindForumPost), () => Threads
            .Find(t => t is { Forum: true, Deleted: false, Archived: false }
                       && t.Parent == forum
                       && t.Name.StartsWith(titleStart, StringComparison.Ordinal))
            ?.Id);
    }

    private void CheckTag(ulong forum, string? tag)
    {
        if (tag != null && Tags.GetValueOrDefault(forum)?.Contains(tag) != true)
            throw new ClerkException(ClerkErrorKind.Rejected, $"The forum has no tag {tag}.");
    }

    public Task EnsureTags(ulong forum, IReadOnlyList<string> tags)
    {
        return Do(nameof(EnsureTags), () =>
        {
            if (!Tags.TryGetValue(forum, out var known))
                Tags[forum] = known = new();
            known.UnionWith(tags);
            return true;
        });
    }

    private FakeThread FindThread(ulong thread) => Threads.Find(t => t.Id == thread && !t.Deleted) ?? throw Gone("thread");

    public Task SetThread(ulong thread, bool? locked, bool? archived, string? tag = null)
    {
        return Do(nameof(SetThread), () =>
        {
            var found = FindThread(thread);
            CheckTag(found.Parent, tag);
            found.Locked = locked ?? found.Locked;
            found.Archived = archived ?? found.Archived;
            found.Tag = tag ?? found.Tag;
            return true;
        });
    }

    public Task DeleteThread(ulong thread)
    {
        return Do(nameof(DeleteThread), () =>
        {
            FindThread(thread).Deleted = true;
            foreach (var message in Messages.Where(m => m.Channel == thread))
            {
                message.Deleted = true;
            }

            return true;
        });
    }

    public Task AddToThread(ulong thread, ulong user)
    {
        return Do(nameof(AddToThread), () => FindThread(thread).Added.Add(user));
    }

    public Task<IReadOnlyList<ClerkMessage>> GetMessagesAfter(ulong thread, ulong message)
    {
        return Do<IReadOnlyList<ClerkMessage>>(nameof(GetMessagesAfter),
            () => Written.Where(m => m.Channel == thread && m.Id > message).OrderBy(m => m.Id).ToList());
    }

    public Task<ClerkMember?> GetMember(ulong user)
    {
        return Do(nameof(GetMember), () => Members.GetValueOrDefault(user));
    }

    public async IAsyncEnumerable<ClerkMember> GetMembers()
    {
        foreach (var member in await Do(nameof(GetMembers), () => Members.Values.ToList()))
        {
            yield return member;
        }
    }

    public Task<ClerkSelf> GetSelf() => Do(nameof(GetSelf), () => Self);

    public Task<IReadOnlyList<ClerkRole>> GetRoles()
    {
        return Do<IReadOnlyList<ClerkRole>>(nameof(GetRoles),
            () => Roles.Select(r => new ClerkRole(r.Id, r.Name, r.Position, r.Booster)).ToList());
    }

    public Task<ulong> CreateRole(string name, uint color, bool mentionable)
    {
        return Do(nameof(CreateRole), () =>
        {
            var role = new FakeRole { Id = NextId(), Name = name, Color = color, Mentionable = mentionable, Position = 1 };
            Roles.Add(role);
            return role.Id;
        });
    }

    public Task SetMemberRole(ulong user, ulong role, bool has, string reason)
    {
        return Do(nameof(SetMemberRole), () =>
        {
            if (Roles.Find(r => r.Id == role) is not { } found)
                throw Gone("role");
            if (found.Position >= Self.HighestRole)
                throw new ClerkException(ClerkErrorKind.Forbidden, "The role stands above the bot.");
            if (!Members.TryGetValue(user, out var member))
                throw Gone("member");

            var roles = member.Roles.ToHashSet();
            if (has)
                roles.Add(role);
            else
                roles.Remove(role);
            Members[user] = member with { Roles = roles };
            return true;
        });
    }

    public Task<bool> SendPrivate(ulong user, ClerkPost post, string? nonce = null)
    {
        return Do(nameof(SendPrivate), () =>
        {
            if (NoPrivate.Contains(user))
                return false;

            if (nonce == null || !Messages.Exists(m => m.Private && m.Nonce == nonce && m.Channel == user))
                Add(NextId(), user, post, nonce, isPrivate: true);
            return true;
        });
    }

    public Task<ClerkChannelCheck> CheckChannel(ulong channel, ulong? role = null)
    {
        return Do(nameof(CheckChannel), () =>
        {
            // A thread is there until somebody deletes it.
            if (Threads.Find(t => t.Id == channel) is { } thread)
            {
                return thread.Deleted
                    ? ClerkChannelCheck.Missing
                    : new ClerkChannelCheck(true, ClerkChannelKind.Thread, thread.Name, (ClerkPermissions) ~0);
            }

            var found = Look();
            return role is { } one && RoleRights.TryGetValue((channel, one), out var rights) ? found with { Rights = rights } : found;
        });

        ClerkChannelCheck Look()
        {
            if (Channels.TryGetValue(channel, out var check))
                return check;

            return AnyChannel
                ? new ClerkChannelCheck(true, ClerkChannelKind.Text, $"channel-{channel}", (ClerkPermissions) ~0)
                : ClerkChannelCheck.Missing;
        }
    }

    #endregion
}

/// <summary>
/// Somebody uses a command, button, menu or form of the bot. It insists on the order of answers that Discord wants.
/// </summary>
public sealed class FakeInteraction(FakeClerkDiscord discord) : IClerkInteraction
{
    private readonly object _lock = new();
    private bool _started;

    public ulong Id { get; init; } = discord.NextId();
    public required ulong User { get; init; }
    public required ulong Channel { get; init; }
    public ulong? Message { get; init; }
    public bool DiscordAdministrator { get; init; }
    public IReadOnlySet<ulong> Roles { get; init; } = new HashSet<ulong>();
    public required ClerkInteractionKind Kind { get; init; }
    public required string Route { get; init; }
    public IReadOnlyDictionary<string, string> Values { get; init; } = new Dictionary<string, string>();
    public IReadOnlyList<string> Selected { get; init; } = [];
    public string? Focused { get; init; }

    /// <summary>
    /// How the bot acknowledged it, or null if it did not.
    /// </summary>
    public ClerkAck? Acknowledged { get; private set; }

    /// <summary>
    /// The form that the bot opened.
    /// </summary>
    public ClerkForm? Form { get; private set; }

    public IReadOnlyList<ClerkChoice>? Suggestions { get; private set; }

    /// <summary>
    /// The answers of the bot. Each one replaced the one before it.
    /// </summary>
    public List<ClerkPost> Answers { get; } = new();

    public List<(ClerkPost Post, bool Private)> FollowUps { get; } = new();

    /// <summary>
    /// The text of the answer that can be seen now, or null if there is none.
    /// </summary>
    public string? Text => Answers.LastOrDefault()?.Text;

    private void Start()
    {
        if (_started)
            throw new InvalidOperationException("Discord allows only one first answer.");
        _started = true;
    }

    private void NeedAcknowledged()
    {
        if (Acknowledged == null)
            throw new InvalidOperationException("Discord wants to be told first that the bot is working on it.");
    }

    private async Task Do(string method, Action work)
    {
        await discord.Do(method, () =>
        {
            lock (_lock)
            {
                work();
            }

            return true;
        });
    }

    public Task Acknowledge(ClerkAck ack)
    {
        return Do(nameof(Acknowledge), () =>
        {
            Start();
            if (ack == ClerkAck.Update && Kind == ClerkInteractionKind.Command)
                throw new InvalidOperationException("A command has no message that could be changed.");
            Acknowledged = ack;
        });
    }

    public Task ShowForm(ClerkForm form)
    {
        return Do(nameof(ShowForm), () =>
        {
            Start();
            if (Kind == ClerkInteractionKind.Form)
                throw new InvalidOperationException("A form can't open a form.");
            Form = form;
        });
    }

    public Task Suggest(IReadOnlyList<ClerkChoice> choices)
    {
        return Do(nameof(Suggest), () =>
        {
            Start();
            Suggestions = choices;
        });
    }

    public Task Answer(ClerkPost post)
    {
        return Do(nameof(Answer), () =>
        {
            NeedAcknowledged();
            Answers.Add(post);
        });
    }

    public Task FollowUp(ClerkPost post, bool isPrivate)
    {
        return Do(nameof(FollowUp), () =>
        {
            NeedAcknowledged();
            FollowUps.Add((post, isPrivate));
        });
    }
}
