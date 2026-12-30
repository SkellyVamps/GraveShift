// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Content.Server._GraveShift.Discord;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// Something that waits for a second click.
/// </summary>
/// <param name="Card">What will happen, and to whom. The two buttons are added to it, and below them the way back in a menu.</param>
/// <param name="Action">
/// Does it. It gets the click, with the rights at that moment. What else was checked before the first answer must be checked again.
/// Name accounts by their number here, never by their name.
/// </param>
public sealed record ClerkConfirmation(ClerkPost Card, ClerkHandler Action)
{
    /// <summary>
    /// The round it is meant for. In any other round the click does nothing. Null if it has nothing to do with the round.
    /// </summary>
    public int? Round { get; init; }

    /// <summary>
    /// A red button, for what cannot be taken back.
    /// </summary>
    public bool Dangerous { get; init; }
}

/// <summary>
/// Asks for a second click before something happens. Main thread only.
/// </summary>
/// <remarks>
/// The click counts once, for 60 seconds, for the same person in the same channel, and not after a restart. Before the action runs, the
/// route of the first call is checked again completely: rights, channel, staff log and stop switch. Everybody else and every late click
/// gets a polite refusal.
/// </remarks>
public sealed class ClerkConfirm(ClerkSystem clerk)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    /// <summary>
    /// So long an old card is remembered, to take its buttons away when somebody clicks it after all.
    /// </summary>
    private static readonly TimeSpan Memory = TimeSpan.FromMinutes(15);

    internal const string YesRoute = "confirm";
    private const string NoRoute = "cancel";

    private readonly ClerkSystem _clerk = clerk;
    private readonly Dictionary<string, Pending> _pending = new();

    private sealed record Pending(ClerkCall Call, ClerkConfirmation Confirmation, DateTimeOffset AskedAt);

    /// <summary>
    /// Registers the two buttons. Only the core calls it.
    /// </summary>
    internal void Initialize()
    {
        var route = new ClerkRoute { Acknowledge = ClerkAck.Update };
        _clerk.AddButton(YesRoute, Confirm, route);
        _clerk.AddButton(NoRoute, Cancel, route);
    }

    /// <summary>
    /// Answers the call with a card and the buttons to confirm and to cancel. The task ends when the card is shown, not when it is clicked.
    /// </summary>
    public Task Ask(ClerkCall call, ClerkConfirmation confirmation)
    {
        var now = _clerk.Clock.GetUtcNow();
        foreach (var old in _pending.Where(p => now - p.Value.AskedAt > Memory).Select(p => p.Key).ToList())
        {
            _pending.Remove(old);
        }

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _pending.Add(token, new Pending(call, confirmation, now));

        var yes = new ClerkButton(ClerkId.Make(YesRoute, token),
            Loc.GetString("clerk-confirm-yes"),
            confirmation.Dangerous ? ClerkButtonStyle.Red : ClerkButtonStyle.Green);
        var no = new ClerkButton(ClerkId.Make(NoRoute, token), Loc.GetString("clerk-confirm-no"));

        // The way back works without this card, so nobody is stuck if its two buttons are dead after a restart or an error.
        var back = call.BackButtons().Select((button, i) => button with { StartsRow = i == 0 });
        return call.Answer(confirmation.Card with { Buttons = [.. confirmation.Card.Buttons, yes, no, .. back] });
    }

    private async Task Cancel(ClerkCall click)
    {
        if (await Take(click) is { } pending)
            await Tell(click, pending, "clerk-confirm-cancelled");
    }

    private async Task Confirm(ClerkCall click)
    {
        if (await Take(click) is not { } pending)
            return;

        // The action answers in the place of the card, with the rights that this person has now.
        var call = new ClerkCall(click.Interaction, pending.Call.Name, pending.Call.Argument, pending.Call.Route) { Asked = pending.Call };
        if (await _clerk.Check(call) is { } refusal)
        {
            await call.Refuse(refusal);
            return;
        }

        // Nothing may be awaited between this and the action, or the next round could begin in between.
        if (pending.Confirmation.Round is { } round && round != _clerk.Round)
        {
            await Tell(click, pending, "clerk-confirm-round");
            return;
        }

        await pending.Confirmation.Action(call);
    }

    /// <summary>
    /// Finds what a click belongs to and takes it away, so that it counts only once. If the click doesn't count, the person is told why.
    /// </summary>
    private async Task<Pending?> Take(ClerkCall click)
    {
        // The card stays as it is in both cases, since it may be somebody else's.
        if (!_pending.TryGetValue(click.Argument, out var pending))
        {
            await click.Interaction.FollowUp(new ClerkPost(Loc.GetString("clerk-confirm-gone")), true);
            return null;
        }

        if (pending.Call.User != click.User || pending.Call.Interaction.Channel != click.Interaction.Channel)
        {
            await click.Interaction.FollowUp(new ClerkPost(Loc.GetString("clerk-confirm-foreign")), true);
            return null;
        }

        _pending.Remove(click.Argument);
        if (_clerk.Clock.GetUtcNow() - pending.AskedAt < Lifetime)
            return pending;

        await Tell(click, pending, "clerk-confirm-gone");
        return null;
    }

    /// <summary>
    /// Puts a text in the place of the card, with the way back to where it was asked for. Whoever has filled in a form gets their words back,
    /// and a button that opens it again.
    /// </summary>
    private static Task Tell(ClerkCall click, Pending pending, string text)
    {
        var call = pending.Call;
        var buttons = call.BackButtons();

        // The button that has opened a form is called like the form.
        if (call.IsFilledForm)
            buttons = [new ClerkButton(ClerkId.Make(call.Name, call.Argument), Loc.GetString("clerk-typed-again"), ClerkButtonStyle.Blue), .. buttons];
        return click.Answer(new ClerkPost(call.WithTyped(Loc.GetString(text))) { Buttons = buttons });
    }
}
