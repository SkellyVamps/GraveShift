// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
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
    /// An option or field without spaces around it, or null if it was left out or is empty.
    /// </summary>
    public string? Text(string value)
    {
        return Interaction.Values.TryGetValue(value, out var text) && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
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

    /// <inheritdoc cref="IClerkInteraction.Answer"/>
    public Task Answer(string text) => Interaction.Answer(new ClerkPost(text));
}
