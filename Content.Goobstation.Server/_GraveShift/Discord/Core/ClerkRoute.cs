// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading.Tasks;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// Handles a command, click, choice or form on the main thread. After each await it is on the main thread again, so never use
/// ConfigureAwait(false). Look up sessions, the round and the run level again after an await.
/// </summary>
public delegate Task ClerkHandler(ClerkCall call);

/// <summary>
/// Makes suggestions while somebody types. It runs on the main thread and must answer at once, from memory.
/// </summary>
/// <param name="typed">What was typed so far, may be empty.</param>
public delegate IReadOnlyList<ClerkChoice> ClerkSuggester(ClerkCall call, string typed);

/// <summary>
/// What the core checks and does before it calls a handler.
/// </summary>
public sealed record ClerkRoute
{
    /// <summary>
    /// The rights in the game that the linked main account needs, all of them.
    /// </summary>
    public AdminFlags Need { get; init; } = AdminFlags.None;

    /// <summary>
    /// One of these rights is enough, instead of <see cref="Need"/>. For pages of the staff menu that show each person something else.
    /// </summary>
    public AdminFlags NeedOne { get; init; } = AdminFlags.None;

    /// <summary>
    /// Whether it is only for staff.
    /// </summary>
    public bool NeedsRight => Need != AdminFlags.None || NeedOne != AdminFlags.None;

    /// <summary>
    /// Discord administrators may do it too, without a link and without <see cref="Need"/>. Only for setting up the bot.
    /// </summary>
    public bool OrDiscordAdministrator { get; init; }

    /// <summary>
    /// Only for linked people. Whoever is not linked hears how to do it. <see cref="Need"/> includes this.
    /// </summary>
    public bool NeedsLink { get; init; }

    /// <summary>
    /// It only works in the channels for staff commands.
    /// </summary>
    public bool StaffChannelOnly { get; init; }

    /// <summary>
    /// It only works in the channel of this setting. For buttons on messages for staff that hang in a channel of their own.
    /// </summary>
    public CVarDef<string>? OnlyIn { get; init; }

    /// <summary>
    /// It changes something in the game or for a player in the name of staff. It is refused without a working staff log and while
    /// the stop switch is on.
    /// </summary>
    public bool StaffAction { get; init; }

    /// <summary>
    /// It goes on while the stop switch is on, although it needs a right. Everything else for staff stops then, looking things up too,
    /// because somebody else may be using a staff member's Discord account. A <see cref="StaffAction"/> always stops.
    /// </summary>
    public bool WhileStopped { get; init; }

    public ClerkAck Acknowledge { get; init; } = ClerkAck.Private;

    /// <summary>
    /// A step in a menu, where people click a lot. It counts for a higher limit of its own, see <see cref="ClerkFlood.Command"/>.
    /// </summary>
    public bool MenuStep { get; init; }

    /// <summary>
    /// A button, choice or form that hands its call to the handler of a slash command. It is written into the staff log and counted like the
    /// command. If a form is refused, the person gets back what they have typed.
    /// </summary>
    public bool LikeCommand { get; init; }

    /// <summary>
    /// The buttons that lead back to where the person came from. They stand below every answer that is only a text, also after the second
    /// click, so that a menu never ends in a message without a way on.
    /// </summary>
    public Func<ClerkCall, IReadOnlyList<ClerkButton>>? Back { get; init; }

    /// <summary>
    /// The route of the form that opens at once. There is no handler then, and the checks above only count when the form comes back,
    /// so the form needs them itself. The argument of the button becomes that of the form.
    /// </summary>
    public string? Form { get; init; }
}

/// <summary>
/// Custom ids of buttons, menus and forms: "nc:route:argument". They come back from Discord and must not be trusted: read the row
/// with the number from the database, and check whether it has to do with the person who clicked.
/// </summary>
public static class ClerkId
{
    public const int MaxLength = 100;
    private const string Prefix = "nc:";

    public static string Make(string route, string argument = "")
    {
        var id = argument == string.Empty ? $"{Prefix}{route}" : $"{Prefix}{route}:{argument}";
        if (!IsRoute(route) || id.Length > MaxLength)
            throw new ArgumentException($"This is no usable route, or it is too long with its argument: {route}");

        return id;
    }

    /// <param name="argument">Empty if there is none.</param>
    public static bool TryParse(string id, [NotNullWhen(true)] out string? route, out string argument)
    {
        route = null;
        argument = string.Empty;
        if (id.Length > MaxLength || !id.StartsWith(Prefix, StringComparison.Ordinal))
            return false;

        var parts = id[Prefix.Length..].Split(':', 2);
        if (!IsRoute(parts[0]))
            return false;

        route = parts[0];
        argument = parts.Length == 2 ? parts[1] : string.Empty;
        return true;
    }

    /// <summary>
    /// Small letters, digits and hyphens.
    /// </summary>
    public static bool IsRoute(string route)
    {
        if (route == string.Empty)
            return false;

        foreach (var c in route)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
                return false;
        }

        return true;
    }
}

/// <summary>
/// One command, click, choice or form on its way through the bot.
/// </summary>
public sealed class ClerkCall(IClerkInteraction interaction, string name, string argument, ClerkRoute route)
{
    public IClerkInteraction Interaction { get; } = interaction;

    /// <summary>
    /// Name of the command, or route of the button, menu or form.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    /// What stands behind the route in the custom id. It must not be trusted.
    /// </summary>
    public string Argument { get; } = argument;

    public ClerkRoute Route { get; } = route;

    /// <summary>
    /// Discord number of the person.
    /// </summary>
    public ulong User => Interaction.User;

    /// <summary>
    /// The person's main account and rights, read just before the handler was called. Null if they are not linked, and also when
    /// the route needs neither a link nor a right.
    /// </summary>
    public ClerkActor? Actor { get; internal set; }

    /// <summary>
    /// The call that this second click confirms, or null if it is none.
    /// </summary>
    public ClerkCall? Asked { get; init; }

    /// <summary>
    /// What the bot has filled in itself, see <see cref="Give"/>.
    /// </summary>
    private readonly Dictionary<string, string?> _given = new();

    /// <summary>
    /// Fills in an option, as if the person had typed it. So a menu can use the handler of a slash command, with the same checks.
    /// </summary>
    /// <param name="text">Null if the option is left out.</param>
    public ClerkCall Give(string option, string? text)
    {
        _given[option] = text;
        return this;
    }

    /// <summary>
    /// An option or field without spaces around it, or null if it was left out or is empty.
    /// </summary>
    public string? Text(string value)
    {
        if (!_given.TryGetValue(value, out var text))
            Interaction.Values.TryGetValue(value, out text);

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// A whole number, or null if it was left out.
    /// </summary>
    public int? Number(string value)
    {
        return int.TryParse(Text(value), out var number) ? number : null;
    }

    /// <summary>
    /// Yes or no, or null if it was left out.
    /// </summary>
    public bool? YesNo(string value)
    {
        return bool.TryParse(Text(value), out var yes) ? yes : null;
    }

    /// <summary>
    /// The Discord number of a chosen person, or null if nobody was chosen.
    /// </summary>
    public ulong? Person(string value)
    {
        return ClerkText.ReadNumber(Text(value));
    }

    /// <inheritdoc cref="IClerkInteraction.Answer"/>
    public Task Answer(ClerkPost post) => Interaction.Answer(post);

    /// <summary>
    /// The same with only a text, below which stand the buttons of <see cref="ClerkRoute.Back"/>.
    /// </summary>
    public Task Answer(string text) => Interaction.Answer(new ClerkPost(text) { Buttons = BackButtons() });

    /// <summary>
    /// The same for something that did not happen. See <see cref="WithTyped"/>.
    /// </summary>
    public Task Refuse(string text) => Answer(WithTyped(text));

    public IReadOnlyList<ClerkButton> BackButtons() => Route.Back?.Invoke(this) ?? [];

    /// <summary>
    /// Whether it is, or confirms, a form that does what a slash command does.
    /// </summary>
    public bool IsFilledForm => Route.LikeCommand && (Asked ?? this).Interaction.Kind == ClerkInteractionKind.Form;

    /// <summary>
    /// Adds what the person has typed into the form, because it may have been long, and Discord keeps none of it. Other calls stay as
    /// they are.
    /// </summary>
    public string WithTyped(string text)
    {
        if (!IsFilledForm)
            return text;

        var typed = (Asked ?? this).Interaction.Values.Values.Select(ClerkText.OneLine).Where(t => t != string.Empty).ToList();
        return typed.Count == 0
            ? text
            : ClerkText.Cut(text + "\n" + Loc.GetString("clerk-typed", ("text", ClerkText.ToDiscord(string.Join('\n', typed)))));
    }
}
