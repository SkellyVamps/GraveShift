// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Server._GraveShift.Discord;
using Content.Shared.Administration;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

// Commands, buttons, menus and forms: who handles what, and the way of each click through the bot.
public sealed partial class ClerkSystem
{
    /// <summary>
    /// So many interactions are remembered, because Discord can send one twice.
    /// </summary>
    private const int RememberedInteractions = 500;

    private sealed record CommandEntry(ClerkCommand Command, ClerkHandler Handler, ClerkRoute Route);

    private sealed record ClickEntry(ClerkHandler? Handler, ClerkRoute Route);

    private sealed record FormEntry(ClerkForm Form, ClerkHandler Handler, ClerkRoute Route);

    // They are replaced as a whole and never changed, so the network thread can read them without a lock.
    private volatile ImmutableDictionary<string, CommandEntry> _commands = ImmutableDictionary<string, CommandEntry>.Empty;
    private volatile ImmutableDictionary<string, ClickEntry> _buttons = ImmutableDictionary<string, ClickEntry>.Empty;
    private volatile ImmutableDictionary<string, ClickEntry> _menus = ImmutableDictionary<string, ClickEntry>.Empty;
    private volatile ImmutableDictionary<string, FormEntry> _forms = ImmutableDictionary<string, FormEntry>.Empty;
    private volatile ImmutableDictionary<(string Command, string Option), ClerkSuggester> _suggesters =
        ImmutableDictionary<(string, string), ClerkSuggester>.Empty;

    // Made in advance, since the texts of the game belong to the main thread.
    private ClerkPost _unknown = new();

    private readonly object _seenLock = new();
    private readonly HashSet<ulong> _seen = new();
    private readonly Queue<ulong> _seenOrder = new();

    /// <summary>
    /// Registers a slash command. Call it in Initialize: Discord is told about the commands when the bot connects.
    /// </summary>
    public void AddCommand(ClerkCommand command, ClerkHandler handler, ClerkRoute? route = null)
    {
        route ??= new ClerkRoute();
        if (route.Form != null || route.Acknowledge == ClerkAck.Update)
            throw new ArgumentException($"The command {command.Name} can neither open a form nor replace a message.");

        // Discord only knows one access for all subcommands of a command, and a command with subcommands can't be used by itself.
        var words = command.Name.Split(' ');
        foreach (var other in _commands.Values.Select(c => c.Command))
        {
            var otherWords = other.Name.Split(' ');
            if (otherWords[0] != words[0])
                continue;

            if (otherWords.Length != words.Length || other.Access != command.Access)
                throw new ArgumentException($"The commands {command.Name} and {other.Name} don't fit together.");
        }

        _commands = _commands.Add(command.Name, new CommandEntry(command, handler, route));
    }

    /// <summary>
    /// Registers what a button does. Its id is made with <see cref="ClerkId.Make"/>.
    /// </summary>
    /// <param name="handler">Null if the button only opens <see cref="ClerkRoute.Form"/>.</param>
    public void AddButton(string name, ClerkHandler? handler, ClerkRoute? route = null)
    {
        _buttons = _buttons.Add(name, MakeClick(name, handler, route));
    }

    /// <summary>
    /// Registers what a menu does. The choice is in <see cref="IClerkInteraction.Selected"/>.
    /// </summary>
    /// <param name="handler">Null if the menu only opens <see cref="ClerkRoute.Form"/>.</param>
    public void AddMenu(string name, ClerkHandler? handler, ClerkRoute? route = null)
    {
        _menus = _menus.Add(name, MakeClick(name, handler, route));
    }

    /// <summary>
    /// Registers a form, which buttons and menus open by its name.
    /// </summary>
    /// <param name="form">The finished form. Its id is filled in here.</param>
    /// <param name="handler">Gets the form when it was sent. The argument is that of the button that opened it.</param>
    public void AddForm(string name, ClerkForm form, ClerkHandler handler, ClerkRoute? route = null)
    {
        route ??= new ClerkRoute();
        if (route.Form != null)
            throw new ArgumentException($"A form can't open a form: {name}");

        _forms = _forms.Add(name, new FormEntry(form with { Id = ClerkId.Make(name) }, handler, route));
    }

    /// <summary>
    /// Registers who makes suggestions for an option with <see cref="ClerkOption.Suggests"/>.
    /// </summary>
    public void AddSuggestions(string command, string option, ClerkSuggester suggester)
    {
        _suggesters = _suggesters.Add((command, option), suggester);
    }

    private static ClickEntry MakeClick(string name, ClerkHandler? handler, ClerkRoute? route)
    {
        route ??= new ClerkRoute();
        if (!ClerkId.IsRoute(name))
            throw new ArgumentException($"This is no usable route: {name}");
        if (handler == null == (route.Form == null))
            throw new ArgumentException($"There must be either a handler or a form for {name}.");

        return new ClickEntry(handler, route);
    }

    // On the thread of the network, which must not wait for anything.
    private void OnInteraction(IClerkInteraction interaction)
    {
        if (!IsNew(interaction.Id))
            return;

        Interlocked.Increment(ref _busy);
        Task.Run(async () =>
        {
            await Guard(() => Receive(interaction));
            Interlocked.Decrement(ref _busy);
        });
    }

    private bool IsNew(ulong id)
    {
        lock (_seenLock)
        {
            if (!_seen.Add(id))
                return false;

            _seenOrder.Enqueue(id);
            if (_seenOrder.Count > RememberedInteractions)
                _seen.Remove(_seenOrder.Dequeue());
            return true;
        }
    }

    /// <summary>
    /// The first step, on another thread, so that Discord gets its answer in time even if the main thread is busy.
    /// </summary>
    private async Task Receive(IClerkInteraction interaction)
    {
        if (interaction.Kind == ClerkInteractionKind.Suggest)
        {
            Hand(() => Suggest(interaction));
            return;
        }

        if (Find(interaction) is not var (handler, call))
        {
            await interaction.Acknowledge(ClerkAck.Private);
            await interaction.Answer(_unknown);
            return;
        }

        if (call.Route.Form is { } name)
        {
            // The form that comes back is checked like a fresh command.
            if (!_forms.TryGetValue(name, out var form))
                throw new InvalidOperationException($"There is no form {name}.");

            await interaction.ShowForm(form.Form with { Id = ClerkId.Make(name, call.Argument) });
            return;
        }

        await interaction.Acknowledge(call.Route.Acknowledge);
        Hand(() => Handle(handler!, call));
    }

    private (ClerkHandler? Handler, ClerkCall Call)? Find(IClerkInteraction interaction)
    {
        if (interaction.Kind == ClerkInteractionKind.Command)
        {
            return _commands.TryGetValue(interaction.Route, out var command)
                ? (command.Handler, new ClerkCall(interaction, interaction.Route, string.Empty, command.Route))
                : null;
        }

        if (!ClerkId.TryParse(interaction.Route, out var name, out var argument))
            return null;

        if (interaction.Kind == ClerkInteractionKind.Form)
        {
            return _forms.TryGetValue(name, out var form)
                ? (form.Handler, new ClerkCall(interaction, name, argument, form.Route))
                : null;
        }

        var clicks = interaction.Kind == ClerkInteractionKind.Menu ? _menus : _buttons;
        return clicks.TryGetValue(name, out var click)
            ? (click.Handler, new ClerkCall(interaction, name, argument, click.Route))
            : null;
    }

    /// <summary>
    /// The second step, on the main thread.
    /// </summary>
    private async Task Handle(ClerkHandler handler, ClerkCall call)
    {
        try
        {
            if (!Flood.Command(call.User, call.Interaction.Kind, call.Route.MenuStep))
            {
                await Refuse(call, AddListHint(call, Loc.GetString("clerk-too-fast")));
                return;
            }

            if (await Check(call) is { } refusal)
            {
                await Refuse(call, refusal);
                return;
            }

            if ((call.Interaction.Kind == ClerkInteractionKind.Command || call.Route.LikeCommand) && IsForStaff(call.Route))
                StaffLog.Used(call);
            await handler(call);
            await Raise(Handled, call);
        }
        catch (Exception e)
        {
            // Only the name goes into the log: options and fields can contain codes.
            var number = Random.Shared.Next(0x10000).ToString("X4");
            Log.Error($"Error {number} in the Discord bot at \"{call.Name}\":\n{e}");

            // After the second click nobody knows how far it came, and the card can't be used again.
            var text = call.Name == ClerkConfirm.YesRoute ? "clerk-confirm-error" : "clerk-error";
            await Refuse(call, AddListHint(call, Loc.GetString(text, ("number", number))));
        }
    }

    /// <summary>
    /// The list keeps showing the choice when nothing came of it, and Discord does not report the same choice twice.
    /// </summary>
    private string AddListHint(ClerkCall call, string text)
    {
        return call.Interaction.Kind == ClerkInteractionKind.Menu && call.Route.Acknowledge == ClerkAck.Update
            ? $"{text}\n{Loc.GetString("clerk-same-choice")}"
            : text;
    }

    /// <summary>
    /// Tells only this person something. A message with buttons stays as it is, because others may need it.
    /// </summary>
    private static Task Refuse(ClerkCall call, string text)
    {
        return call.Route.Acknowledge == ClerkAck.Update
            ? call.Interaction.FollowUp(new ClerkPost(call.WithTyped(text)), true)
            : call.Refuse(text);
    }

    private static bool IsForStaff(ClerkRoute route) => route.StaffAction || route.NeedsRight;

    /// <summary>
    /// Checks whether a call may go on, as its route asks, and fills in <see cref="ClerkCall.Actor"/>. Nothing is kept: every call reads
    /// everything anew, and <see cref="Confirm"/> asks again at the second click.
    /// </summary>
    /// <returns>Null if it may, else what the person is told.</returns>
    public async Task<string?> Check(ClerkCall call)
    {
        var refusal = await CheckPerson(call);
        if (refusal == null && StopsWithSwitch(call.Route))
            refusal = await CheckSwitchAndLog(call.Route);
        if (refusal != null && IsForStaff(call.Route))
            StaffLog.Refused(call, refusal);
        return refusal;
    }

    private static bool StopsWithSwitch(ClerkRoute route) => route.StaffAction || route.NeedsRight && !route.WhileStopped;

    /// <summary>
    /// The stop switch for everything that staff do, and for actions also a staff log that works.
    /// </summary>
    private async Task<string?> CheckSwitchAndLog(ClerkRoute route)
    {
        // Directly after the start, or if Discord didn't answer then, nobody knows yet whether the log works.
        if (route.StaffAction && Number(ClerkCVars.StaffLogChannel) is { } log && !_checks.ContainsKey(log))
            await CheckChannels();

        // This comes last, so that it counts at the very moment of the action.
        if (!StaffActionsAllowed)
            return Loc.GetString("clerk-stopped");

        return !route.StaffAction || StaffLog.Works ? null : Loc.GetString("clerk-no-log");
    }

    private async Task<string?> CheckPerson(ClerkCall call)
    {
        // First, so that the staff log can name them, whatever the reason for a refusal is.
        var route = call.Route;
        if (route.NeedsRight || route.NeedsLink)
            call.Actor = await Rights.Get(call.User);

        if (IsWrongChannel(route, call.Interaction))
            return Loc.GetString("clerk-wrong-channel");

        if (!route.NeedsRight && !route.NeedsLink)
            return null;

        if (route.OrDiscordAdministrator && call.Interaction.DiscordAdministrator)
            return null;

        if (call.Actor is not { } actor)
            return Loc.GetString("clerk-need-link");

        if (actor.Has(route.Need) && actor.HasOne(route.NeedOne))
            return null;

        if (actor.Banned)
            return Loc.GetString("clerk-banned");

        if (actor.Unconfirmed)
            return Loc.GetString("clerk-need-confirm");

        return actor.Has(route.Need)
            ? Loc.GetString("clerk-denied-any", ("rights", route.NeedOne.ToString()))
            : Loc.GetString("clerk-denied", ("right", route.Need.ToString()));
    }

    private bool IsWrongChannel(ClerkRoute route, IClerkInteraction interaction)
    {
        if (route.OnlyIn is { } setting && Number(setting) != interaction.Channel)
            return true;

        return route.StaffChannelOnly && !ClerkText.ReadNumbers(_cfg.GetCVar(ClerkCVars.StaffCommandChannels)).Contains(interaction.Channel);
    }

    private Task Suggest(IClerkInteraction interaction)
    {
        IReadOnlyList<ClerkChoice> choices = [];
        if (interaction.Focused is { } option
            && _commands.TryGetValue(interaction.Route, out var command)
            && !IsWrongChannel(command.Route, interaction)
            && (StaffActionsAllowed || !StopsWithSwitch(command.Route))
            && _suggesters.TryGetValue((interaction.Route, option), out var suggester))
        {
            var call = new ClerkCall(interaction, interaction.Route, string.Empty, command.Route);
            var needsActor = command.Route.NeedsRight || command.Route.NeedsLink;
            if (needsActor)
                call.Actor = Rights.GetRecent(interaction.User);

            // Names must not leak to somebody who can't use the command.
            if (!needsActor || call.Actor is { } actor && actor.Has(command.Route.Need) && actor.HasOne(command.Route.NeedOne))
                choices = suggester(call, call.Text(option) ?? string.Empty);
        }

        return interaction.Suggest(choices);
    }
}
