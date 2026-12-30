// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading.Tasks;

namespace Content.Server._GraveShift.Discord;

/// <summary>
/// Everything the Night Clerk can do on Discord. No type of the Discord library appears here, and no game logic lives behind it.
/// Tests put a fake in its place.
/// </summary>
/// <remarks>
/// <para>Events can come on any thread. Whoever listens must return quickly.</para>
/// <para>Every method can be called from any thread, and reports each failure as a <see cref="ClerkException"/>.
/// Nothing is tried again here: that is the work of the outbox in the core.</para>
/// </remarks>
public interface IClerkDiscord
{
    ClerkState State { get; }

    /// <summary>
    /// The Discord server from the settings, 0 if none is set.
    /// </summary>
    ulong GuildId { get; }

    /// <summary>
    /// The state after a change. <see cref="ClerkState.Ready"/> comes after every new login and also after a resumed connection.
    /// </summary>
    event Action<ClerkState>? StateChanged;

    /// <summary>
    /// A new message on our Discord server, written by a person. Never one of a bot, of a webhook or of Discord itself.
    /// </summary>
    event Action<ClerkMessage>? MessageReceived;

    /// <summary>
    /// A command, click, choice or form on our Discord server.
    /// </summary>
    event Action<IClerkInteraction>? InteractionReceived;

    /// <summary>
    /// Somebody joined or left our Discord server, or has other roles now.
    /// </summary>
    event Action<ClerkMemberChange>? MemberChanged;

    /// <summary>
    /// Replaces all commands of the bot on our Discord server.
    /// </summary>
    Task RegisterCommands(IReadOnlyList<ClerkCommand> commands);

    /// <summary>
    /// Posts in a channel or thread and returns the number of the new message.
    /// </summary>
    /// <param name="nonce">Up to 25 characters. When the same post is tried again with the same nonce, it appears only once.</param>
    Task<ulong> Send(ulong channel, ClerkPost post, string? nonce = null);

    /// <summary>
    /// Replaces a message of the bot completely: what the new post does not have is gone afterwards.
    /// </summary>
    Task Edit(ulong channel, ulong message, ClerkPost post);

    Task Delete(ulong channel, ulong message);

    /// <summary>
    /// Opens a public thread and returns its number.
    /// </summary>
    /// <param name="fromMessage">The message that the thread hangs on, or null for a thread of its own.</param>
    Task<ulong> OpenThread(ulong channel, string name, ulong? fromMessage = null);

    /// <summary>
    /// Opens a post in a forum and returns its number. That is the number of its thread and also of its first message.
    /// </summary>
    /// <param name="tag">The name of a tag that the forum has, see <see cref="EnsureTags"/>.</param>
    Task<ulong> OpenForumPost(ulong forum, string title, ClerkPost first, string? tag);

    /// <summary>
    /// Looks for a post that the bot has opened in a forum, for when the answer to <see cref="OpenForumPost"/> got lost. Only posts that are
    /// not archived are found.
    /// </summary>
    /// <param name="titleStart">How its title begins.</param>
    /// <param name="since">Older posts do not count.</param>
    /// <returns>Its number, or null if there is none.</returns>
    Task<ulong?> FindForumPost(ulong forum, string titleStart, DateTimeOffset since);

    /// <summary>
    /// Makes the tags that the forum does not have yet. The others stay.
    /// </summary>
    Task EnsureTags(ulong forum, IReadOnlyList<string> tags);

    /// <summary>
    /// Changes a thread or forum post in one step. What is null stays as it is.
    /// </summary>
    Task SetThread(ulong thread, bool? locked, bool? archived, string? tag = null);

    /// <summary>
    /// Deletes a thread or forum post with everything in it.
    /// </summary>
    Task DeleteThread(ulong thread);

    /// <summary>
    /// Shows somebody a thread, without a ping in the text.
    /// </summary>
    Task AddToThread(ulong thread, ulong user);

    /// <summary>
    /// What people wrote in a thread after a certain message, oldest first. For catching up after a gap.
    /// </summary>
    Task<IReadOnlyList<ClerkMessage>> GetMessagesAfter(ulong thread, ulong message);

    /// <summary>
    /// A member of our Discord server, or null if that person is not there.
    /// </summary>
    Task<ClerkMember?> GetMember(ulong user);

    /// <summary>
    /// All members. It throws if the list cannot be read to its end, so whoever gets through has seen everybody.
    /// </summary>
    IAsyncEnumerable<ClerkMember> GetMembers();

    /// <summary>
    /// The bot itself.
    /// </summary>
    Task<ClerkSelf> GetSelf();

    Task<IReadOnlyList<ClerkRole>> GetRoles();

    /// <summary>
    /// Makes a role without any rights and returns its number.
    /// </summary>
    /// <param name="color">0xRRGGBB, or 0 for no colour.</param>
    Task<ulong> CreateRole(string name, uint color, bool mentionable);

    /// <summary>
    /// Gives or takes one role and leaves the others alone.
    /// </summary>
    /// <param name="reason">Shown in the audit log of the Discord server.</param>
    Task SetMemberRole(ulong user, ulong role, bool has, string reason);

    /// <summary>
    /// Sends a private message. False if the person does not accept messages.
    /// </summary>
    /// <param name="nonce">As in <see cref="Send"/>.</param>
    Task<bool> SendPrivate(ulong user, ClerkPost post, string? nonce = null);

    /// <summary>
    /// What kind of channel it is and what may be done there. A channel that is gone or out of sight is an answer, not an error.
    /// </summary>
    /// <param name="role">Null for the rights of the bot, else those that this role gives its members in the channel.</param>
    Task<ClerkChannelCheck> CheckChannel(ulong channel, ulong? role = null);
}

/// <summary>
/// A command, click, choice or form that waits for an answer.
/// </summary>
/// <remarks>
/// Discord allows 3 seconds for the first step, which is exactly one of <see cref="Acknowledge"/>, <see cref="ShowForm"/> and
/// <see cref="Suggest"/>. After <see cref="Acknowledge"/> there are 15 minutes for <see cref="Answer"/> and <see cref="FollowUp"/>.
/// </remarks>
public interface IClerkInteraction
{
    ulong Id { get; }

    ulong User { get; }

    /// <summary>
    /// The channel or thread it happened in.
    /// </summary>
    ulong Channel { get; }

    /// <summary>
    /// The message with the button or menu, also for a form that was opened by one. Null for commands.
    /// </summary>
    ulong? Message { get; }

    /// <summary>
    /// Whether the person has the Discord right "Administrator".
    /// </summary>
    bool DiscordAdministrator { get; }

    IReadOnlySet<ulong> Roles { get; }

    ClerkInteractionKind Kind { get; }

    /// <summary>
    /// For commands and suggestions the name, "ban" or "round restart". For everything else the custom id, which must not be trusted.
    /// </summary>
    string Route { get; }

    /// <summary>
    /// Options of a command or fields of a form, by name. Numbers, yes or no ("true", "false") and people (their Discord number)
    /// are text too. What was left out is missing.
    /// </summary>
    IReadOnlyDictionary<string, string> Values { get; }

    /// <summary>
    /// What was chosen in a menu, else empty.
    /// </summary>
    IReadOnlyList<string> Selected { get; }

    /// <summary>
    /// The option somebody is typing in, only for <see cref="ClerkInteractionKind.Suggest"/>.
    /// </summary>
    string? Focused { get; }

    Task Acknowledge(ClerkAck ack);

    Task ShowForm(ClerkForm form);

    /// <summary>
    /// Up to 25 suggestions.
    /// </summary>
    Task Suggest(IReadOnlyList<ClerkChoice> choices);

    /// <summary>
    /// Fills the acknowledged answer. After <see cref="ClerkAck.Update"/> it replaces the message with the button.
    /// Calling it again replaces the answer.
    /// </summary>
    Task Answer(ClerkPost post);

    /// <summary>
    /// One more answer below the first.
    /// </summary>
    Task FollowUp(ClerkPost post, bool isPrivate);
}
