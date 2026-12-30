// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.Standing;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server._GraveShift.Discord;
using Content.Server.Database;
using Robust.Shared.Network;

namespace Content.Goobstation.Server._GraveShift.Discord.Notices;

/// <summary>
/// Private messages to players who asked for them: what a round did to their standing, and that a ban has ended.
/// </summary>
/// <remarks>
/// Private messages must have no buttons: the bot only hears what happens on our Discord server.
/// </remarks>
public sealed partial class ClerkNoticesSystem : EntitySystem
{
    private const string Route = "notices";
    private const string StandingOption = "standing";
    private const string BansOption = "bans";

    private const string StandingOn = "standing-on";
    private const string StandingOff = "standing-off";
    private const string BansOn = "bans-on";
    private const string BansOff = "bans-off";
    private const string Decline = "no";

    /// <summary>
    /// How often the bot looks for bans that have ended.
    /// </summary>
    public static readonly TimeSpan BanInterval = TimeSpan.FromMinutes(5);

    [Dependency] private ClerkSystem _clerk = default!;
    [Dependency] private ClerkStandingSystem _standing = default!;
    [Dependency] private IServerDbManager _db = default!;

    /// <param name="Wanted">Whether the person still wants this kind of message.</param>
    private sealed record Letter(ulong Discord, Func<DiscordNotices, bool> Wanted, ClerkPost Post);

    /// <summary>
    /// What still has to be sent. Only one at a time goes to the outbox, and none without a connection, so that whoever switches
    /// messages off in the meantime gets none any more.
    /// </summary>
    private readonly Queue<Letter> _letters = new();

    private bool _delivering;
    private DateTimeOffset _nextBans;

    public override void Initialize()
    {
        base.Initialize();

        _clerk.AddCommand(new ClerkCommand("messages", Loc.GetString("clerk-command-messages"))
            {
                Options =
                [
                    new ClerkOption(StandingOption, Loc.GetString("clerk-command-messages-standing"), ClerkOptionKind.YesNo),
                    new ClerkOption(BansOption, Loc.GetString("clerk-command-messages-bans"), ClerkOptionKind.YesNo),
                ],
            },
            UseCommand,
            new ClerkRoute { NeedsLink = true });
        _clerk.AddButton(Route, Click, new ClerkRoute { NeedsLink = true, Acknowledge = ClerkAck.Update });

        _clerk.Handled += OnHandled;
        _clerk.BecameReady += OnReady;
        _clerk.Heartbeat += OnHeartbeat;
        _standing.RoundDone += OnRoundDone;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _clerk.Handled -= OnHandled;
        _clerk.BecameReady -= OnReady;
        _clerk.Heartbeat -= OnHeartbeat;
        _standing.RoundDone -= OnRoundDone;
        _letters.Clear();
    }

    #region Switching them on and off

    /// <summary>
    /// Offers the messages once, below the first private answer that somebody with a link gets.
    /// </summary>
    private async Task OnHandled(ClerkCall call)
    {
        // Who is about to unlink has other things in mind.
        if (call.Route.Acknowledge != ClerkAck.Private || call.Name == "unlink")
            return;

        // Reading first spares the database a write for every command.
        if ((await _db.GetDiscordNoticesAsync(call.User)).OfferedAt != null
            || !await _db.OfferDiscordNoticesAsync(call.User, _clerk.Clock.GetUtcNow()))
            return;

        var offer = new ClerkPost(Loc.GetString("clerk-notices-offer"))
        {
            Buttons =
            [
                new ClerkButton(ClerkId.Make(Route, StandingOn), Loc.GetString("clerk-notices-offer-standing"), ClerkButtonStyle.Green),
                new ClerkButton(ClerkId.Make(Route, BansOn), Loc.GetString("clerk-notices-offer-bans"), ClerkButtonStyle.Green),
                new ClerkButton(ClerkId.Make(Route, Decline), Loc.GetString("clerk-notices-offer-no")),
            ],
        };

        try
        {
            await call.Interaction.FollowUp(offer, true);
        }
        catch (ClerkException e)
        {
            // It is not repeated. There is still the command.
            Log.Warning($"The offer of private messages could not be shown ({e.Kind}): {e.Message}");
        }
    }

    private async Task UseCommand(ClerkCall call)
    {
        // Whoever knows the command needs no offer any more.
        await _db.OfferDiscordNoticesAsync(call.User, _clerk.Clock.GetUtcNow());
        await Change(call, call.YesNo(StandingOption), call.YesNo(BansOption));
    }

    private Task Click(ClerkCall call)
    {
        // Whatever the id says, it only changes the settings of the person who clicked.
        return call.Argument switch
        {
            StandingOn => Change(call, true, null),
            StandingOff => Change(call, false, null),
            BansOn => Change(call, null, true),
            BansOff => Change(call, null, false),
            Decline => call.Answer(Loc.GetString("clerk-notices-declined")),
            _ => call.Interaction.FollowUp(new ClerkPost(Loc.GetString("clerk-unknown")), true),
        };
    }

    /// <summary>
    /// Changes what is not null, and answers with what counts now.
    /// </summary>
    private async Task Change(ClerkCall call, bool? standing, bool? bans)
    {
        var notices = standing == null && bans == null
            ? await _db.GetDiscordNoticesAsync(call.User)
            : await _db.SetDiscordNoticesAsync(call.User, standing, bans, _clerk.Clock.GetUtcNow());

        // Null if the link has ended this very moment.
        await call.Answer(notices == null ? new ClerkPost(Loc.GetString("clerk-need-link")) : Describe(notices));
    }

    private ClerkPost Describe(DiscordNotices notices)
    {
        return new ClerkPost(Loc.GetString("clerk-notices-state", ("standing", notices.Standing), ("bans", notices.BanEnd)))
        {
            Buttons =
            [
                Switch(notices.Standing, "clerk-notices-switch-standing", StandingOn, StandingOff),
                Switch(notices.BanEnd, "clerk-notices-switch-bans", BansOn, BansOff),
            ],
        };
    }

    private ClerkButton Switch(bool isOn, string label, string on, string off)
    {
        return new ClerkButton(ClerkId.Make(Route, isOn ? off : on),
            Loc.GetString(label, ("on", isOn)),
            isOn ? ClerkButtonStyle.Grey : ClerkButtonStyle.Green);
    }

    #endregion

    #region Sending

    /// <summary>
    /// Sends a private message. If the person does not accept any, all of them are switched off.
    /// </summary>
    /// <returns>False if it did not arrive.</returns>
    public async Task<bool> Tell(ulong discord, ClerkPost post)
    {
        try
        {
            if (await _clerk.Outbox.SendPrivate(discord, post))
                return true;
        }
        catch (OperationCanceledException)
        {
            // There is no bot any more, which says nothing about the person.
            return false;
        }
        catch (ClerkException)
        {
            // The outbox has written it into the log.
            return false;
        }

        await _db.SetDiscordNoticesAsync(discord, false, false, _clerk.Clock.GetUtcNow());
        Log.Info($"Discord account {discord} accepts no private messages, so they are switched off.");
        return false;
    }

    /// <summary>
    /// Starts to send what waits, unless that is under way already.
    /// </summary>
    private async Task Deliver()
    {
        if (_delivering)
            return;

        _delivering = true;
        await DeliverNext();
    }

    private async Task DeliverNext()
    {
        while (_clerk.State == ClerkState.Ready && _letters.TryDequeue(out var letter))
        {
            if (!await IsWanted(letter))
                continue;

            // Nobody waits for it, because the messages of all people together go through one slow queue.
            _ = Send(letter);
            return;
        }

        _delivering = false;
    }

    private async Task<bool> IsWanted(Letter letter)
    {
        try
        {
            return letter.Wanted(await _db.GetDiscordNoticesAsync(letter.Discord));
        }
        catch (Exception e)
        {
            // Rather one message less than one that nobody wants.
            Log.Error($"Could not read whether somebody wants a private message:\n{e}");
            return false;
        }
    }

    private async Task Send(Letter letter)
    {
        try
        {
            await Tell(letter.Discord, letter.Post);
        }
        catch (Exception e)
        {
            Log.Error($"Error after a private message:\n{e}");
        }

        _clerk.Hand(DeliverNext);
    }

    #endregion

    #region News

    private Task OnReady()
    {
        // Look soon for what has happened while the bot was away, and go on with what waited.
        _nextBans = default;
        return Deliver();
    }

    private async Task OnHeartbeat()
    {
        // The database gives each ban only once, so ask only when the news can be sent.
        var now = _clerk.Clock.GetUtcNow();
        if (_clerk.State != ClerkState.Ready || now < _nextBans)
            return;

        _nextBans = now + BanInterval;
        foreach (var discord in await _db.FindEndedDiscordBansAsync(now))
        {
            var bans = await _db.TakeEndedDiscordBansAsync(discord, now);
            if (bans.Count == 0)
                continue;

            var lines = bans.Select(b => Loc.GetString(b.Lifted ? "clerk-notices-ban-lifted" : "clerk-notices-ban-over",
                ("name", ClerkText.ToDiscord(b.PlayerName)),
                ("time", ClerkText.Time(b.EndedAt))));
            var text = string.Join('\n', lines.Append(Loc.GetString("clerk-notices-ban-door")));
            _letters.Enqueue(new Letter(discord, n => n.BanEnd, new ClerkPost(ClerkText.Cut(text))));
        }

        await Deliver();
    }

    private async Task OnRoundDone(int round, IReadOnlyDictionary<NetUserId, Dictionary<string, int>> sums)
    {
        if (sums.Count == 0)
            return;

        foreach (var links in (await _db.GetDiscordStandingListenersAsync()).GroupBy(l => l.Discord))
        {
            if (DescribeRound(round, links.ToList(), sums) is { } text)
                _letters.Enqueue(new Letter(links.Key, n => n.Standing, new ClerkPost(text)));
        }

        await Deliver();
    }

    /// <summary>
    /// What a round moved for the accounts of one person, or null if that is nothing.
    /// </summary>
    private string? DescribeRound(
        int round,
        IReadOnlyCollection<DiscordLinkInfo> links,
        IReadOnlyDictionary<NetUserId, Dictionary<string, int>> sums)
    {
        if (!ProtoMan.TryIndex(MeritMath.Rules, out var rules))
            return null;

        var lines = new List<string>();
        foreach (var link in links)
        {
            if (!sums.TryGetValue(link.Player, out var changes))
                continue;

            var moved = new List<string>();
            foreach (var id in rules.Departments)
            {
                if (!changes.TryGetValue(id.Id, out var change) || change == 0)
                    continue;

                var department = ProtoMan.TryIndex(id, out var proto) ? Loc.GetString(proto.Name) : id.Id;
                moved.Add(Loc.GetString("clerk-notices-round-line",
                    ("department", department),
                    ("change", change > 0 ? $"+{change}" : change.ToString())));
            }

            if (moved.Count == 0)
                continue;

            // With one account everybody knows which one is meant.
            if (links.Count > 1)
                lines.Add(Loc.GetString("clerk-notices-round-account", ("name", ClerkText.ToDiscord(link.PlayerName))));
            lines.AddRange(moved);
        }

        return lines.Count == 0
            ? null
            : ClerkText.Cut(string.Join('\n', lines.Prepend(Loc.GetString("clerk-notices-round", ("round", round.ToString())))));
    }

    #endregion
}
