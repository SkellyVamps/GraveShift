// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using NetCord;
using NetCord.Gateway;
using NetCord.Rest;
using DiscordColor = NetCord.Color;

namespace Content.Server._GraveShift.Discord;

/// <summary>
/// Translates between our records and those of the Discord library. It needs no connection, and does nothing else.
/// </summary>
/// <remarks>
/// What is longer or more than Discord allows is refused here, with a message that names the limit. Discord would refuse it too, but
/// says less about the reason.
/// </remarks>
internal static partial class NetCordMapping
{
    public const int MaxText = 2000;
    public const int MaxNonce = 25;
    public const int MaxThreadName = 100;
    public const int MaxTagName = 20;
    public const int MaxTags = 20;
    private const int MaxId = 100;
    private const int MaxEmbeds = 10;
    private const int MaxAllEmbeds = 6000;
    private const int MaxRows = 5;
    private const int MaxInRow = 5;
    private const int MaxChoices = 25;
    private const int MaxReason = 512;

    // Error numbers of Discord.
    private const int UnknownWebhook = 10015;
    private const int UnknownMember = 10007;
    private const int UnknownUser = 10013;
    private const int UnknownInteraction = 10062;
    private const int NoPrivateMessages = 50007;
    private const int InvalidWebhookToken = 50027;
    private const int ArchivedThread = 50083;
    private const int NoCommonServer = 50278;

    private static readonly (Permissions Theirs, ClerkPermissions Ours)[] Rights =
    [
        (Permissions.ViewChannel, ClerkPermissions.ViewChannel),
        (Permissions.SendMessages, ClerkPermissions.SendMessages),
        (Permissions.SendMessagesInThreads, ClerkPermissions.SendInThreads),
        (Permissions.CreatePublicThreads, ClerkPermissions.CreateThreads),
        (Permissions.ManageThreads, ClerkPermissions.ManageThreads),
        (Permissions.ManageMessages, ClerkPermissions.ManageMessages),
        (Permissions.ManageRoles, ClerkPermissions.ManageRoles),
        (Permissions.ManageChannels, ClerkPermissions.ManageChannels),
        (Permissions.EmbedLinks, ClerkPermissions.EmbedLinks),
        (Permissions.ReadMessageHistory, ClerkPermissions.ReadHistory),
        (Permissions.MentionEveryone, ClerkPermissions.MentionEveryone),
    ];

    [GeneratedRegex("^[a-z0-9_-]{1,32}$")]
    private static partial Regex CommandWord();

    [GeneratedRegex("<#([0-9]{1,20})>")]
    private static partial Regex ChannelMention();

    #region Limits

    private static ClerkException Refuse(string message) => new(ClerkErrorKind.Rejected, message);

    /// <summary>
    /// Refuses a text that is empty or too long. The text itself is not repeated, since it can come from a player.
    /// </summary>
    public static string Need(string what, string text, int max)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw Refuse($"The {what} is empty.");

        return Most(what, text, max);
    }

    private static string Most(string what, string text, int max)
    {
        if (text.Length > max)
            throw Refuse($"The {what} has {text.Length} characters, but Discord allows only {max}.");

        return text;
    }

    private static string? MostOrNull(string what, string? text, int max)
    {
        return string.IsNullOrEmpty(text) ? null : Most(what, text, max);
    }

    private static void Between(string what, int count, int min, int max)
    {
        if (count < min || count > max)
            throw Refuse($"There are {count} {what}, but Discord allows only {min} to {max}.");
    }

    private static void Unique(string what, IEnumerable<string> names)
    {
        if (names.GroupBy(n => n).FirstOrDefault(g => g.Count() > 1) is { } twice)
            throw Refuse($"There is more than one {what} \"{twice.Key}\".");
    }

    #endregion

    #region Posts

    public static MessageProperties ToMessage(ClerkPost post, string? nonce = null)
    {
        var message = Fill(new MessageProperties(), post);
        if (nonce != null)
            message.Nonce = new NonceProperties(Need("nonce", nonce, MaxNonce)) { Unique = true };
        return message;
    }

    public static ForumGuildThreadMessageProperties ToForumMessage(ClerkPost post)
    {
        return Fill(new ForumGuildThreadMessageProperties(), post);
    }

    public static InteractionMessageProperties ToFollowUp(ClerkPost post, bool isPrivate)
    {
        var message = Fill(new InteractionMessageProperties(), post);
        message.Flags = isPrivate ? MessageFlags.Ephemeral : null;
        return message;
    }

    /// <summary>
    /// Replaces a message completely. Discord keeps what is not mentioned, so what is gone is sent as empty.
    /// </summary>
    public static Action<MessageOptions> ToEdit(ClerkPost post)
    {
        // Made here, so that an error does not come out of the library.
        var content = ToContent(post);
        var embeds = ToEmbeds(post);
        var components = ToComponents(post);
        return options =>
        {
            options.Content = content;
            options.Embeds = embeds;
            options.Components = components;
            options.AllowedMentions = ToMentions(post);
        };
    }

    private static T Fill<T>(T message, ClerkPost post) where T : IMessageProperties
    {
        message.Content = ToContent(post);
        message.Embeds = ToEmbeds(post);
        message.Components = ToComponents(post);
        message.AllowedMentions = ToMentions(post);
        return message;
    }

    /// <summary>
    /// Both lists are always there: the library takes a missing one for "everybody in the text".
    /// </summary>
    public static AllowedMentionsProperties ToMentions(ClerkPost post)
    {
        return new AllowedMentionsProperties
        {
            Everyone = false,
            ReplyMention = false,
            AllowedUsers = [],
            AllowedRoles = post.PingRole is { } role ? [role] : [],
        };
    }

    private static string ToContent(ClerkPost post)
    {
        var text = post.PingRole is { } role ? $"<@&{role}> {post.Text}" : post.Text;
        if (string.IsNullOrWhiteSpace(text) && post.Embeds.Count == 0)
            throw Refuse("The post has neither a text nor an embed.");

        return Most("text of the post", text, MaxText);
    }

    private static EmbedProperties[] ToEmbeds(ClerkPost post)
    {
        Between("embeds in the post", post.Embeds.Count, 0, MaxEmbeds);
        var length = post.Embeds.Sum(e => (e.Title?.Length ?? 0)
                                          + (e.Text?.Length ?? 0)
                                          + (e.Footer?.Length ?? 0)
                                          + e.Fields.Sum(f => f.Name.Length + f.Value.Length));
        if (length > MaxAllEmbeds)
            throw Refuse($"The embeds of the post have {length} characters together, but Discord allows only {MaxAllEmbeds}.");

        return post.Embeds.Select(ToEmbed).ToArray();
    }

    private static EmbedProperties ToEmbed(ClerkEmbed embed)
    {
        Between("fields in the embed", embed.Fields.Count, 0, 25);
        var result = new EmbedProperties
        {
            Title = MostOrNull("title of the embed", embed.Title, 256),
            Description = MostOrNull("text of the embed", embed.Text, 4096),
            Timestamp = embed.Time,
            Fields = embed.Fields.Select(f => new EmbedFieldProperties
                {
                    Name = Need("name of the field", f.Name, 256),
                    Value = Need("value of the field", f.Value, 1024),
                    Inline = f.Inline,
                })
                .ToArray(),
        };
        if (embed.Color is { } color)
            result.Color = ToColor(color);
        if (MostOrNull("footer of the embed", embed.Footer, 2048) is { } footer)
            result.Footer = new EmbedFooterProperties { Text = footer };

        return result;
    }

    public static DiscordColor ToColor(uint color) => new((int) (color & 0xFFFFFF));

    private static IComponentProperties[] ToComponents(ClerkPost post)
    {
        Between("menus in the post", post.Menus.Count, 0, MaxRows);
        var rows = new List<IComponentProperties>(post.Menus.Select(ToMenu));
        Between("buttons in the post", post.Buttons.Count, 0, (MaxRows - rows.Count) * MaxInRow);
        Unique("button or menu", post.Buttons.Where(b => b.Url == null).Select(b => b.Id).Concat(post.Menus.Select(m => m.Id)));
        rows.AddRange(ToRows(post.Buttons).Select(row => new ActionRowProperties(row.Select(ToButton).ToArray())));
        Between("rows with buttons and menus in the post", rows.Count, 0, MaxRows);
        return rows.ToArray();
    }

    private static List<List<ClerkButton>> ToRows(IReadOnlyList<ClerkButton> buttons)
    {
        var rows = new List<List<ClerkButton>>();
        foreach (var button in buttons)
        {
            if (rows.Count == 0 || button.StartsRow || rows[^1].Count == MaxInRow)
                rows.Add([]);
            rows[^1].Add(button);
        }

        return rows;
    }

    private static IButtonProperties ToButton(ClerkButton button)
    {
        var label = Need("label of the button", button.Label, 80);
        if (button.Url is { } url)
            return new LinkButtonProperties(Need("address of the button", url, 512), label) { Disabled = button.Disabled };

        var style = button.Style switch
        {
            ClerkButtonStyle.Grey => ButtonStyle.Secondary,
            ClerkButtonStyle.Blue => ButtonStyle.Primary,
            ClerkButtonStyle.Green => ButtonStyle.Success,
            ClerkButtonStyle.Red => ButtonStyle.Danger,
            _ => throw Refuse($"There is no style {button.Style}."),
        };
        return new ButtonProperties(Need("id of the button", button.Id, MaxId), label, style) { Disabled = button.Disabled };
    }

    private static StringMenuProperties ToMenu(ClerkMenu menu)
    {
        Between("options in the menu", menu.Options.Count, 1, MaxChoices);
        Unique("value in the menu", menu.Options.Select(o => o.Value));
        if (menu.Min < 0 || menu.Max < 1 || menu.Min > menu.Max || menu.Max > menu.Options.Count)
            throw Refuse($"{menu.Min} to {menu.Max} of {menu.Options.Count} options can't be chosen in a menu.");

        return new StringMenuProperties(Need("id of the menu", menu.Id, MaxId))
        {
            Placeholder = MostOrNull("placeholder of the menu", menu.Placeholder, 150),
            MinValues = menu.Min,
            MaxValues = menu.Max,
            Options = menu.Options.Select(o => new StringMenuSelectOptionProperties(
                    Need("label of the option", o.Label, 100),
                    Need("value of the option", o.Value, 100))
                {
                    Description = MostOrNull("description of the option", o.Description, 100),
                    Default = o.Chosen,
                })
                .ToArray(),
        };
    }

    #endregion

    #region Forms

    public static ModalProperties ToForm(ClerkForm form)
    {
        Between("fields in the form", form.Fields.Count, 1, 5);
        Unique("field", form.Fields.Select(f => f.Id));
        return new ModalProperties(Need("id of the form", form.Id, MaxId), Need("title of the form", form.Title, 45))
        {
            Components = form.Fields.Select(ToField).ToArray(),
        };
    }

    private static TextInputProperties ToField(ClerkFormField field)
    {
        Range("length of the field", field.MinLength, field.MaxLength, 0, 4000);
        return new TextInputProperties(
            Need("id of the field", field.Id, MaxId),
            field.Long ? TextInputStyle.Paragraph : TextInputStyle.Short,
            Need("label of the field", field.Label, 45))
        {
            Required = field.Required,
            MinLength = field.MinLength,
            MaxLength = field.MaxLength,
            Placeholder = MostOrNull("placeholder of the field", field.Placeholder, 100),
            Value = MostOrNull("text in the field", field.Text, field.MaxLength ?? 4000),
        };
    }

    /// <param name="lowest">The smallest value of <paramref name="min"/>. The biggest must be at least 1 in any case.</param>
    private static void Range(string what, int? min, int? max, int lowest, int highest)
    {
        if (min < lowest || min > highest || max < Math.Max(lowest, 1) || max > highest || min > max)
            throw Refuse($"The {what} can't go from {min} to {max}.");
    }

    #endregion

    #region Commands

    /// <summary>
    /// Commands with the same first word become one command with subcommands.
    /// </summary>
    public static IReadOnlyList<SlashCommandProperties> ToCommands(IReadOnlyList<ClerkCommand> commands)
    {
        Unique("command", commands.Select(c => c.Name));

        // In a fixed order, whatever the order in which the features came.
        var groups = commands.OrderBy(c => c.Name, StringComparer.Ordinal).GroupBy(c => c.Name.Split(' ')[0]).ToList();
        Between("commands", groups.Count, 0, 100);
        return groups.Select(g => ToCommand(g.Key, g.ToList())).ToList();
    }

    private static SlashCommandProperties ToCommand(string name, List<ClerkCommand> parts)
    {
        foreach (var part in parts)
        {
            var words = part.Name.Split(' ');
            if (words.Length > 2 || !words.All(w => CommandWord().IsMatch(w)))
                throw Refuse($"\"{part.Name}\" can't be the name of a command.");
            if (words.Length == 1 && parts.Count > 1)
                throw Refuse($"The command {name} can't be used by itself, since it has subcommands.");
            if (part.Access != parts[0].Access)
                throw Refuse($"All subcommands of {name} must have the same access.");
        }

        // People see the descriptions of the subcommands, but Discord wants one for the whole, too.
        var command = new SlashCommandProperties(name, ToDescription(parts[0].Name, parts[0].Description))
        {
            DefaultGuildUserPermissions = parts[0].Access switch
            {
                ClerkCommandAccess.Everyone => null,
                ClerkCommandAccess.Staff => Permissions.ModerateUsers,
                // No right at all stands for "only administrators".
                _ => default(Permissions),
            },
        };

        if (!parts[0].Name.Contains(' '))
        {
            command.Options = ToOptions(parts[0]);
            return command;
        }

        Between($"subcommands of {name}", parts.Count, 1, 25);
        command.Options = parts.Select(p => new ApplicationCommandOptionProperties(
                ApplicationCommandOptionType.SubCommand,
                p.Name.Split(' ')[1],
                ToDescription(p.Name, p.Description))
            {
                Options = ToOptions(p),
            })
            .ToArray();
        return command;
    }

    private static string ToDescription(string of, string text) => Need($"description of {of}", text, 100);

    private static ApplicationCommandOptionProperties[] ToOptions(ClerkCommand command)
    {
        var options = command.Options;
        Between($"options of {command.Name}", options.Count, 0, 25);
        Unique($"option of {command.Name}", options.Select(o => o.Name));
        if (options.SkipWhile(o => o.Required).Any(o => o.Required))
            throw Refuse($"The required options of {command.Name} must come first.");

        return options.Select(o => ToOption(command.Name, o)).ToArray();
    }

    private static ApplicationCommandOptionProperties ToOption(string command, ClerkOption option)
    {
        var name = $"{option.Name} of {command}";
        if (!CommandWord().IsMatch(option.Name))
            throw Refuse($"\"{option.Name}\" can't be the name of an option of {command}.");
        if (option.Kind != ClerkOptionKind.Text && (option.Choices.Count > 0 || option.Suggests))
            throw Refuse($"The option {name} is no text, so it can have neither choices nor suggestions.");
        if (option.Choices.Count > 0 && option.Suggests)
            throw Refuse($"The option {name} can't have choices and suggestions.");

        var result = new ApplicationCommandOptionProperties(
            option.Kind switch
            {
                ClerkOptionKind.Text => ApplicationCommandOptionType.String,
                ClerkOptionKind.Number => ApplicationCommandOptionType.Integer,
                ClerkOptionKind.YesNo => ApplicationCommandOptionType.Boolean,
                ClerkOptionKind.User => ApplicationCommandOptionType.User,
                _ => throw Refuse($"There is no kind {option.Kind}."),
            },
            option.Name,
            ToDescription(name, option.Description))
        {
            Required = option.Required,
        };

        if (option.Choices.Count > 0)
            result.Choices = ToChoices(option.Choices);
        if (option.Suggests)
            result.Autocomplete = true;

        switch (option.Kind)
        {
            case ClerkOptionKind.Text:
                Range($"length of {name}", option.Min, option.Max, 0, 6000);
                result.MinLength = option.Min;
                result.MaxLength = option.Max;
                break;
            case ClerkOptionKind.Number:
                if (option.Min > option.Max)
                    throw Refuse($"The number {name} can't go from {option.Min} to {option.Max}.");
                result.MinValue = option.Min;
                result.MaxValue = option.Max;
                break;
        }

        return result;
    }

    public static ApplicationCommandOptionChoiceProperties[] ToChoices(IReadOnlyList<ClerkChoice> choices)
    {
        Between("choices", choices.Count, 0, MaxChoices);
        return choices.Select(c => new ApplicationCommandOptionChoiceProperties(
                Need("name of the choice", c.Name, 100),
                Need("value of the choice", c.Value, 100)))
            .ToArray();
    }

    #endregion

    #region What comes in

    /// <summary>
    /// Whether a person wrote it, and not a bot, a webhook or Discord itself.
    /// </summary>
    public static bool IsFromPerson(RestMessage message)
    {
        return !message.Author.IsBot
               && message.Author.IsSystemUser != true
               && message.WebhookId == null
               && message.Type is MessageType.Default or MessageType.Reply;
    }

    /// <param name="guild">Our Discord server, as far as it is known. The names of roles and channels come from it.</param>
    public static ClerkMessage FromMessage(RestMessage message, Guild? guild)
    {
        var names = new Dictionary<ulong, string>();
        foreach (var user in message.MentionedUsers)
        {
            names[user.Id] = NameOf(user);
        }

        if (guild != null)
        {
            foreach (var id in message.MentionedRoleIds)
            {
                if (guild.Roles.TryGetValue(id, out var role))
                    names[id] = role.Name;
            }

            foreach (Match match in ChannelMention().Matches(message.Content))
            {
                if (!ulong.TryParse(match.Groups[1].Value, out var id))
                    continue;

                if (guild.Channels.TryGetValue(id, out var channel))
                    names[id] = channel.Name;
                else if (guild.ActiveThreads.TryGetValue(id, out var thread))
                    names[id] = thread.Name;
            }
        }

        return new ClerkMessage(
            message.Id,
            message.ChannelId,
            message.Author.Id,
            message.Content,
            message.Attachments.Count > 0 || message.Stickers.Count > 0,
            message.CreatedAt,
            names);
    }

    public static ClerkMember FromMember(GuildUser user) => new(user.Id, NameOf(user), user.IsBot, ToSet(user.RoleIds));

    public static string NameOf(User user) => (user as PartialGuildUser)?.Nickname ?? user.GlobalName ?? user.Username;

    public static IReadOnlySet<ulong> ToSet(IEnumerable<ulong> roles) => roles.ToHashSet();

    public static ClerkRole FromRole(Role role) => new(role.Id, role.Name, role.Position, role.Tags?.IsPremiumSubscriber == true);

    /// <summary>
    /// The name of a command with that of its subcommand, and the options that belong to it.
    /// </summary>
    public static (string Name, IReadOnlyList<ApplicationCommandInteractionDataOption> Options) FromCommand(SlashCommandInteractionData data)
    {
        var name = data.Name;
        var options = data.Options;
        while (options is [{ Type: ApplicationCommandOptionType.SubCommand or ApplicationCommandOptionType.SubCommandGroup } sub])
        {
            name += $" {sub.Name}";
            options = sub.Options ?? [];
        }

        return (name, options);
    }

    public static IReadOnlyDictionary<string, string> FromOptions(IReadOnlyList<ApplicationCommandInteractionDataOption> options)
    {
        var values = new Dictionary<string, string>();
        foreach (var option in options)
        {
            if (option.Value is { } value)
                values[option.Name] = option.Type == ApplicationCommandOptionType.String ? Unescape(value) : value;
        }

        return values;
    }

    /// <summary>
    /// The library hands on the text of an option as it stands in the JSON, so a quotation mark still has a backslash in front of it,
    /// and other letters can be written as numbers. "ClerkMappingTest" notices when the library does this itself.
    /// </summary>
    private static string Unescape(string raw)
    {
        if (!raw.Contains('\\'))
            return raw;

        try
        {
            return JsonSerializer.Deserialize<string>($"\"{raw}\"") ?? raw;
        }
        catch (JsonException)
        {
            return raw;
        }
    }

    public static IReadOnlyDictionary<string, string> FromForm(ModalInteractionData data)
    {
        var values = new Dictionary<string, string>();
        foreach (var field in data.Components.OfType<TextInput>())
        {
            // A field that was left empty is missing, just like an option.
            if (!string.IsNullOrEmpty(field.Value))
                values[field.CustomId] = field.Value;
        }

        return values;
    }

    #endregion

    #region Rights and channels

    public static ClerkPermissions FromRights(Permissions rights)
    {
        // An administrator may do everything, whatever else is set.
        var all = rights.HasFlag(Permissions.Administrator);
        var result = ClerkPermissions.None;
        foreach (var (theirs, ours) in Rights)
        {
            if (all || rights.HasFlag(theirs))
                result |= ours;
        }

        return result;
    }

    /// <summary>
    /// The rights on the whole Discord server.
    /// </summary>
    /// <param name="roles">Without the role that everybody has, whose number is that of the server.</param>
    public static Permissions ServerRights(ulong guild, IReadOnlyCollection<ulong> roles, IEnumerable<Role> all)
    {
        return all.Where(r => r.Id == guild || roles.Contains(r.Id)).Aggregate(default(Permissions), (rights, r) => rights | r.Permissions);
    }

    /// <summary>
    /// The rights in a channel: those on the server, changed first by the exceptions for everybody, then by those of all roles
    /// together, and last by those for the person.
    /// </summary>
    /// <param name="user">Null for somebody who only has the roles.</param>
    public static Permissions ChannelRights(
        ulong guild,
        ulong? user,
        IReadOnlyCollection<ulong> roles,
        Permissions server,
        IReadOnlyDictionary<ulong, PermissionOverwrite> exceptions)
    {
        if (server.HasFlag(Permissions.Administrator))
            return server;

        var rights = server;
        Apply(exceptions.Values.Where(e => e.Id == guild));
        Apply(exceptions.Values.Where(e => e.Type == PermissionOverwriteType.Role && e.Id != guild && roles.Contains(e.Id)));
        Apply(exceptions.Values.Where(e => e.Type == PermissionOverwriteType.User && e.Id == user));

        // Whoever can't see a channel can do nothing there.
        return rights.HasFlag(Permissions.ViewChannel) ? rights : default;

        void Apply(IEnumerable<PermissionOverwrite> some)
        {
            var allowed = default(Permissions);
            var denied = default(Permissions);
            foreach (var one in some)
            {
                allowed |= one.Allowed;
                denied |= one.Denied;
            }

            rights = (rights & ~denied) | allowed;
        }
    }

    public static ClerkChannelKind FromChannel(IGuildChannel channel)
    {
        return channel switch
        {
            GuildThread => ClerkChannelKind.Thread,
            ForumGuildChannel => ClerkChannelKind.Forum,
            IVoiceGuildChannel => ClerkChannelKind.Other,
            TextGuildChannel => ClerkChannelKind.Text,
            _ => ClerkChannelKind.Other,
        };
    }

    /// <summary>
    /// The tags of a forum with the new ones added, or null if there is nothing to add. The list replaces the old one on Discord, so
    /// the old tags are in it with all they have.
    /// </summary>
    public static IReadOnlyList<ForumTagProperties>? AddTags(IReadOnlyList<ForumTag> old, IReadOnlyList<string> tags)
    {
        var missing = tags.Where(t => FindTag(old, t) == null).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count == 0)
            return null;

        Between("tags in the forum", old.Count + missing.Count, 0, MaxTags);
        return
        [
            ..old.Select(t => new ForumTagProperties(t.Name)
            {
                Id = t.Id,
                Moderated = t.Moderated,
                EmojiId = t.EmojiId,
                EmojiName = t.EmojiName,
            }),
            // Only the bot and moderators can put them on a post.
            ..missing.Select(t => new ForumTagProperties(Need("name of the tag", t, MaxTagName)) { Moderated = true }),
        ];
    }

    public static ulong? FindTag(IReadOnlyList<ForumTag> tags, string name)
    {
        return tags.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))?.Id;
    }

    public static RestRequestProperties ToReason(string reason)
    {
        return new RestRequestProperties { AuditLogReason = reason.Length > MaxReason ? reason[..MaxReason] : reason };
    }

    #endregion

    #region Errors

    public static bool IsNoMember(RestException e) => e.Error?.Code is UnknownMember or UnknownUser;

    public static bool IsNoPrivateMessages(RestException e) => e.Error?.Code is NoPrivateMessages or NoCommonServer;

    public static bool IsArchivedThread(RestException e) => e.Error?.Code == ArchivedThread;

    /// <summary>
    /// Makes the one exception that others see out of anything that the library throws.
    /// </summary>
    public static ClerkException ToError(Exception e)
    {
        switch (e)
        {
            case ClerkException clerk:
                return clerk;
            case RestException rest:
                return new ClerkException(ToKind(rest.StatusCode, rest.Error?.Code), rest.Message, rest);
            case RestRateLimitedException limit:
                // Its text names the address of the request, which can hold the key for an answer. So it is not handed on.
                return new ClerkException(ClerkErrorKind.RateLimited, $"Discord wants a pause of {limit.ResetAfter} ms.");
            case HttpRequestException or IOException or OperationCanceledException or TimeoutException or ObjectDisposedException or JsonException:
                return new ClerkException(ClerkErrorKind.Unreachable, $"Discord can't be reached: {e.Message}", e);
            default:
                return new ClerkException(ClerkErrorKind.Rejected, $"The Discord library could not do it: {e.Message}", e);
        }
    }

    public static ClerkErrorKind ToKind(HttpStatusCode status, int? code)
    {
        // The key for an answer is only good for a while. Discord says so in several ways, not only with 404.
        if (code is UnknownInteraction or UnknownWebhook or InvalidWebhookToken)
            return ClerkErrorKind.Gone;

        return status switch
        {
            HttpStatusCode.NotFound => ClerkErrorKind.Gone,
            HttpStatusCode.Forbidden => ClerkErrorKind.Forbidden,
            HttpStatusCode.TooManyRequests => ClerkErrorKind.RateLimited,
            HttpStatusCode.RequestTimeout => ClerkErrorKind.Unreachable,
            >= HttpStatusCode.InternalServerError => ClerkErrorKind.Unreachable,
            _ => ClerkErrorKind.Rejected,
        };
    }

    #endregion
}
