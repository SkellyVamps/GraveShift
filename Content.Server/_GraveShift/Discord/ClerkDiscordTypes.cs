// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._GraveShift.Discord;

/// <summary>
/// How the bot stands with Discord.
/// </summary>
public enum ClerkState : byte
{
    /// <summary>There is no token, so there is no bot.</summary>
    Off,

    /// <summary>Not connected, but it keeps trying.</summary>
    Connecting,

    Ready,

    /// <summary>Discord turned the bot away: a wrong token, or an intent that is not switched on. It has given up.</summary>
    Refused,
}

#region Posts

/// <summary>
/// A message of the bot. All texts are sent as they are, so text of players must have gone through <c>ClerkText.ToDiscord</c> before.
/// </summary>
public sealed record ClerkPost
{
    /// <summary>
    /// Up to 2000 characters.
    /// </summary>
    public string Text { get; init; } = string.Empty;

    public IReadOnlyList<ClerkEmbed> Embeds { get; init; } = [];

    /// <summary>
    /// Up to 25 buttons, and five less for each menu. They are laid out in rows of five, see also <see cref="ClerkButton.StartsRow"/>.
    /// </summary>
    public IReadOnlyList<ClerkButton> Buttons { get; init; } = [];

    /// <summary>
    /// Drop-down lists, each in a row of its own above the buttons. A message has up to 5 rows.
    /// </summary>
    public IReadOnlyList<ClerkMenu> Menus { get; init; } = [];

    /// <summary>
    /// The one role that is pinged. The bot writes the mention in front of the text. Nothing else in a post can ever ping anybody.
    /// </summary>
    public ulong? PingRole { get; init; }

    public ClerkPost()
    {
    }

    public ClerkPost(string text)
    {
        Text = text;
    }
}

/// <summary>
/// A framed card in a post.
/// </summary>
public sealed record ClerkEmbed
{
    public string? Title { get; init; }

    public string? Text { get; init; }

    /// <summary>
    /// 0xRRGGBB.
    /// </summary>
    public uint? Color { get; init; }

    /// <summary>
    /// Up to 25 fields.
    /// </summary>
    public IReadOnlyList<ClerkField> Fields { get; init; } = [];

    public string? Footer { get; init; }

    public DateTimeOffset? Time { get; init; }
}

public sealed record ClerkField(string Name, string Value, bool Inline = false);

public enum ClerkButtonStyle : byte
{
    Grey,
    Blue,
    Green,
    Red,
}

/// <param name="Id">The custom id, made with <c>ClerkId.Make</c>.</param>
public sealed record ClerkButton(string Id, string Label, ClerkButtonStyle Style = ClerkButtonStyle.Grey)
{
    public bool Disabled { get; init; }

    /// <summary>
    /// It stands at the start of a new row, even if there is room in the one before. There are at most 5 rows, and each menu takes one.
    /// </summary>
    public bool StartsRow { get; init; }

    /// <summary>
    /// If set, the button only opens this address, and id and style don't count.
    /// </summary>
    public string? Url { get; init; }
}

/// <param name="Id">The custom id, made with <c>ClerkId.Make</c>.</param>
/// <param name="Options">Up to 25.</param>
public sealed record ClerkMenu(string Id, string Placeholder, IReadOnlyList<ClerkMenuOption> Options)
{
    public int Min { get; init; } = 1;

    public int Max { get; init; } = 1;
}

public sealed record ClerkMenuOption(string Label, string Value, string? Description = null, bool Chosen = false);

#endregion

#region Forms

/// <param name="Id">The custom id. The core fills it in when it opens a form.</param>
/// <param name="Title">Up to 45 characters.</param>
/// <param name="Fields">One to five.</param>
public sealed record ClerkForm(string Id, string Title, IReadOnlyList<ClerkFormField> Fields);

/// <param name="Id">The key of the text in <see cref="IClerkInteraction.Values"/>.</param>
/// <param name="Label">Up to 45 characters.</param>
public sealed record ClerkFormField(string Id, string Label)
{
    /// <summary>
    /// A box with several lines instead of one line.
    /// </summary>
    public bool Long { get; init; }

    public bool Required { get; init; } = true;

    public int? MinLength { get; init; }

    /// <summary>
    /// Up to 4000.
    /// </summary>
    public int? MaxLength { get; init; }

    /// <summary>
    /// Up to 100 characters.
    /// </summary>
    public string? Placeholder { get; init; }

    /// <summary>
    /// What already stands in the field.
    /// </summary>
    public string? Text { get; init; }
}

#endregion

#region Commands

/// <summary>
/// Who sees a command on Discord. This is comfort, not protection.
/// </summary>
public enum ClerkCommandAccess : byte
{
    Everyone,

    /// <summary>Members with the Discord right "Time out members".</summary>
    Staff,

    /// <summary>Discord administrators.</summary>
    Administrators,
}

/// <param name="Name">
/// Small letters, "link" or "links show". Commands with the same first word become one command with subcommands, and must have the
/// same <see cref="Access"/>, because Discord knows only one for all of them.
/// </param>
/// <param name="Description">Up to 100 characters.</param>
public sealed record ClerkCommand(string Name, string Description)
{
    public ClerkCommandAccess Access { get; init; }

    /// <summary>
    /// Up to 25, the required ones first.
    /// </summary>
    public IReadOnlyList<ClerkOption> Options { get; init; } = [];
}

public enum ClerkOptionKind : byte
{
    Text,

    /// <summary>A whole number.</summary>
    Number,

    YesNo,

    /// <summary>A person on Discord. The value is their number.</summary>
    User,
}

/// <param name="Name">Small letters, one word. The key in <see cref="IClerkInteraction.Values"/>.</param>
/// <param name="Description">Up to 100 characters.</param>
public sealed record ClerkOption(string Name, string Description, ClerkOptionKind Kind = ClerkOptionKind.Text)
{
    public bool Required { get; init; }

    /// <summary>
    /// If there are any, only these can be chosen. Up to 25, and only for text.
    /// </summary>
    public IReadOnlyList<ClerkChoice> Choices { get; init; } = [];

    /// <summary>
    /// Whether the bot offers suggestions while somebody types. They can still send something else. Only for text without choices.
    /// </summary>
    public bool Suggests { get; init; }

    /// <summary>
    /// Shortest text or smallest number.
    /// </summary>
    public int? Min { get; init; }

    /// <summary>
    /// Longest text or biggest number.
    /// </summary>
    public int? Max { get; init; }
}

/// <param name="Name">What people see.</param>
/// <param name="Value">What the bot gets.</param>
public sealed record ClerkChoice(string Name, string Value);

#endregion

#region What comes in

public enum ClerkInteractionKind : byte
{
    Command,
    Button,
    Menu,
    Form,
    Suggest,
}

/// <summary>
/// How the bot tells Discord that it is working on something.
/// </summary>
public enum ClerkAck : byte
{
    /// <summary>The answer will only be seen by the person who asked.</summary>
    Private,

    /// <summary>The answer will be seen by everyone in the channel.</summary>
    Public,

    /// <summary>The answer will replace the message with the button. Not for commands.</summary>
    Update,
}

/// <param name="Channel">The channel or thread.</param>
/// <param name="Text">As it was written, with its line breaks. Mentions still look like <c>&lt;@123&gt;</c>.</param>
/// <param name="HasAttachments">Whether there is a picture, a file or a sticker with it.</param>
/// <param name="Names">Names of the people, roles and channels that are mentioned, by their number.</param>
public sealed record ClerkMessage(
    ulong Id,
    ulong Channel,
    ulong User,
    string Text,
    bool HasAttachments,
    DateTimeOffset Time,
    IReadOnlyDictionary<ulong, string> Names);

/// <param name="Name">The name shown on our Discord server. It is text of a player, and is never stored.</param>
public sealed record ClerkMember(ulong Id, string Name, bool IsBot, IReadOnlySet<ulong> Roles);

public enum ClerkMemberChangeKind : byte
{
    Joined,
    Changed,
    Left,
}

/// <param name="Roles">The roles now. Empty for somebody who left.</param>
public sealed record ClerkMemberChange(ulong User, ClerkMemberChangeKind Kind, IReadOnlySet<ulong> Roles);

#endregion

#region Roles and channels

/// <param name="Position">Higher numbers stand above lower ones.</param>
/// <param name="IsBooster">Whether this is the role that Discord gives to boosters.</param>
public sealed record ClerkRole(ulong Id, string Name, int Position, bool IsBooster);

/// <param name="HighestRole">The position of the highest role of the bot. It can only hand out roles below it.</param>
/// <param name="Rights">What the bot may do on the whole server. Channels can differ.</param>
public sealed record ClerkSelf(ulong Id, string Name, int HighestRole, ClerkPermissions Rights);

/// <summary>
/// Rights on Discord that the bot needs somewhere. Not to be mixed up with the rights of staff in the game.
/// </summary>
[Flags]
public enum ClerkPermissions
{
    None = 0,
    ViewChannel = 1 << 0,
    SendMessages = 1 << 1,
    SendInThreads = 1 << 2,
    CreateThreads = 1 << 3,
    ManageThreads = 1 << 4,
    ManageMessages = 1 << 5,
    ManageRoles = 1 << 6,
    ManageChannels = 1 << 7,
    EmbedLinks = 1 << 8,
    ReadHistory = 1 << 9,
    MentionEveryone = 1 << 10,
}

public enum ClerkChannelKind : byte
{
    /// <summary>A kind that the bot has no use for.</summary>
    Other,
    Text,
    Forum,
    Thread,
}

/// <param name="Exists">False if there is no such channel on our Discord server, or the bot cannot see it. The rest is empty then.</param>
public sealed record ClerkChannelCheck(bool Exists, ClerkChannelKind Kind, string Name, ClerkPermissions Rights)
{
    public static readonly ClerkChannelCheck Missing = new(false, ClerkChannelKind.Other, string.Empty, ClerkPermissions.None);
}

#endregion

#region Errors

public enum ClerkErrorKind : byte
{
    /// <summary>The message, channel, role or person is gone (404), or the time for an answer is over.</summary>
    Gone,

    /// <summary>The bot may not do that (403).</summary>
    Forbidden,

    RateLimited,

    /// <summary>The network, a time out or a fault at Discord (5xx). Trying again can help.</summary>
    Unreachable,

    /// <summary>Discord did not accept what was sent. Trying again cannot help.</summary>
    Rejected,
}

/// <summary>
/// The only exception that comes out of <see cref="IClerkDiscord"/> and <see cref="IClerkInteraction"/>.
/// Its message must not contain a token, code or address.
/// </summary>
public sealed class ClerkException(ClerkErrorKind kind, string message, Exception? inner = null) : Exception(message, inner)
{
    public ClerkErrorKind Kind { get; } = kind;
}

#endregion
