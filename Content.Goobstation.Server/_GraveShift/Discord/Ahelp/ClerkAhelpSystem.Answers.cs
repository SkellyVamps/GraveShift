// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Discord;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Server._GraveShift.Discord;
using Content.Server.Administration.Systems;
using Content.Server.Database;
using Content.Shared.Administration;
using Content.Shared.CCVar;
using Robust.Shared.Enums;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Goobstation.Server._GraveShift.Discord.Ahelp;

// From the thread to the game: what staff write there, and answers for players who are not in the game.
public sealed partial class ClerkAhelpSystem
{
    private static readonly TimeSpan HintPause = TimeSpan.FromMinutes(10);

    /// <summary>
    /// False once Discord has refused to delete a message of staff. "/clerk check" names the missing right.
    /// </summary>
    private bool _mayDelete = true;

    private async Task OnDiscordMessage(ClerkMessage message)
    {
        // The channel itself is no conversation, staff may talk there.
        if (!IsOn || message.Channel == _clerk.Number(ClerkCVars.AhelpChannel))
            return;

        if (await FindTalk(message.Channel) is { } talk)
            await Queue(talk, () => Receive(talk, message));
    }

    /// <summary>
    /// Does work for the messages of a conversation after all that was handed in before.
    /// </summary>
    private static Task Queue(Conversation talk, Func<Task> work)
    {
        var task = Run(talk.Inbox);
        talk.Inbox = task;
        return task;

        async Task Run(Task before)
        {
            try
            {
                await before;
            }
            catch (Exception)
            {
                // Whoever handed it in has reported it.
            }

            await work();
        }
    }

    private async Task Receive(Conversation talk, ClerkMessage message)
    {
        // If the bot can't catch up now, this message comes again with those before it.
        if (talk.Behind && !await CatchUp(talk))
            return;

        await Handle(talk, message, late: false);
    }

    /// <summary>
    /// Reads what staff wrote while the bot was away. The rights that they have now count.
    /// </summary>
    /// <returns>False if Discord did not answer. The heartbeat tries again.</returns>
    private async Task<bool> CatchUp(Conversation talk)
    {
        if (!talk.Behind)
            return true;

        // First, since the bot can lose the connection once more while it reads.
        talk.Behind = false;
        IReadOnlyList<ClerkMessage> missed = [];
        if (talk.Info is { Thread: { } thread, State: DiscordMessageState.Open } info)
        {
            try
            {
                missed = await _clerk.Discord.GetMessagesAfter(thread, info.LastHandled ?? thread);
            }
            catch (ClerkException e)
            {
                Log.Warning($"Could not read what was written in a conversation of admin help on Discord ({e.Kind}): {e.Message}");
                if (e.Kind is ClerkErrorKind.Unreachable or ClerkErrorKind.RateLimited)
                {
                    talk.Behind = true;
                    talk.BehindRetry.Failed();
                    return false;
                }
            }
        }

        talk.BehindRetry.Worked();
        foreach (var message in missed)
        {
            await Handle(talk, message, late: true);
        }

        return true;
    }

    /// <param name="late">Whether it was written while the bot was away. Then it does not count as too fast.</param>
    private async Task Handle(Conversation talk, ClerkMessage message, bool late)
    {
        if (talk.Forgotten || talk.Info is not { } info || message.Id <= info.LastHandled)
            return;

        ClerkActor? actor;
        try
        {
            actor = await _clerk.Rights.Get(message.User);
        }
        catch
        {
            // It is read again with the next message or by the heartbeat.
            talk.Behind = true;
            talk.BehindRetry.Failed();
            throw;
        }

        // Before it is passed on, so that no restart can bring it a second time.
        await Change(talk, now => now with { LastHandled = message.Id });

        if (actor == null)
        {
            HintOnce(message, "clerk-ahelp-need-link");
            return;
        }

        if (!actor.Has(AdminFlags.Adminhelp))
        {
            HintOnce(message, actor.Unconfirmed ? "clerk-ahelp-need-confirm" : actor.Banned ? "clerk-banned" : "clerk-ahelp-denied");
            return;
        }

        if (string.IsNullOrWhiteSpace(message.Text))
        {
            if (message.HasAttachments)
                HintOnce(message, "clerk-ahelp-only-attachment");
            return;
        }

        if (!late && !_clerk.Flood.Chat(message.User))
        {
            HintOnce(message, "clerk-ahelp-too-fast");
            return;
        }

        if (AhelpLines.Split(message.Text) is not { } parts)
        {
            Hint(message, "clerk-ahelp-mixed-mark");
            return;
        }

        // The game's own limit for a line. A longer answer arrives in several.
        var max = Math.Max(100, _cfg.GetCVar(CCVars.ChatMaxMessageLength));
        var lines = parts
            .SelectMany(part => ClerkText.Split(ClerkText.ToGame(part.Text, message.Names, int.MaxValue), max)
                .Select(piece => part with { Text = piece.Trim() }))
            .Where(part => part.Text != string.Empty)
            .ToList();
        if (lines.Count == 0)
            return;

        var color = await _bwoink.GetStaffColor(actor.Account);
        PassOn(talk, actor, color, lines, message.HasAttachments ? null : message.Id);
        if (message.HasAttachments)
            Hint(message, "clerk-ahelp-attachment");
    }

    /// <summary>
    /// Hands an answer to the game, which raises an event for each line. That event brings it back to the thread with the name in the game.
    /// </summary>
    /// <param name="original">The message to delete afterwards, or null if it has to stay.</param>
    private void PassOn(Conversation talk, ClerkActor actor, string color, List<AhelpPart> lines, ulong? original)
    {
        var before = talk.Waiting.Count;
        _passing = talk;
        try
        {
            foreach (var (adminOnly, text) in lines)
            {
                _bwoink.SendFromDiscord(talk.Player, text, actor.Account, actor.Name, actor.Admin!, color, adminOnly);
            }
        }
        finally
        {
            _passing = null;
        }

        // First post, then delete, so that nothing is lost.
        if (talk.Waiting.Count > before)
            talk.Waiting.Last(line => !line.Stored).Original = original;
    }

    private async Task DeleteOriginal(ulong thread, ulong message)
    {
        if (!_mayDelete)
            return;

        try
        {
            await _clerk.Outbox.Delete(thread, message);
        }
        catch (OperationCanceledException)
        {
            // It just stays.
        }
        catch (ClerkException e)
        {
            // The outbox has written it into the log. Without the right it need not do so for each message.
            if (e.Kind == ClerkErrorKind.Forbidden)
                _mayDelete = false;
        }
    }

    /// <summary>
    /// The same hint comes once in 10 minutes for each person.
    /// </summary>
    private void HintOnce(ClerkMessage message, string hint)
    {
        if (_clerk.Flood.FirstIn(HintPause, message.User, hint))
            Hint(message, hint);
    }

    /// <summary>
    /// Tells somebody in the thread why their message was not passed on, or not all of it.
    /// </summary>
    private void Hint(ClerkMessage message, string hint)
    {
        var text = Loc.GetString("clerk-ahelp-hint", ("person", ClerkText.Person(message.User)), ("text", Loc.GetString(hint)));
        _clerk.Outbox.Send(message.Channel, new ClerkPost(text), ClerkPatience.DropWhileOffline);
    }

    #region Players who are not there

    private bool IsInGame(NetUserId player)
    {
        return _players.TryGetSessionById(player, out var session) && session.Status == SessionStatus.InGame;
    }

    /// <summary>
    /// Keeps an answer from staff, in the game or on Discord, until the player is back.
    /// </summary>
    private void KeepForLater(Conversation talk, AHelpMessageEvent args)
    {
        var line = args.Line;

        // By the owner's decision only answers from Discord show a title. The database takes 256 characters.
        var title = line.FromBot ? line.SenderAdmin?.Title : null;
        if (title is { Length: > 256 })
            title = title[..256];

        var answer = new LateAhelpAnswer(line.SenderId, line.SenderName, title, args.Color, line.FromWebhook, line.Message.Text, Now, _ticker.RoundId);
        _clerk.Hand(async () =>
        {
            var kept = false;
            await Store(async () => kept = await _db.AddLateAhelpAnswerAsync(args.Player, answer, line.Message.AdminOnly));
            if (!kept)
                return;

            // They can have come back at that very moment.
            if (IsInGame(args.Player))
            {
                await Deliver(args.Player);
                return;
            }

            if (talk.ToldAbsent)
                return;

            talk.ToldAbsent = true;

            // They can also be on the way in: loading, or waiting for a free place.
            var there = _players.TryGetSessionById(args.Player, out var session) && session.Status is SessionStatus.Connecting or SessionStatus.Connected;
            Add(talk, new Line(Loc.GetString(there ? "clerk-ahelp-on-the-way" : "clerk-ahelp-left", ("name", Clean(await GetName(talk)))), Now) { Stored = true });
        });
    }

    private void OnPlayerStatus(object? sender, SessionStatusEventArgs args)
    {
        if (args.NewStatus != SessionStatus.InGame || !_clerk.IsUsed)
            return;

        var player = args.Session.UserId;
        _clerk.Hand(() => Deliver(player));
    }

    /// <summary>
    /// Gives a player the answers that were written while they were away, each only once.
    /// </summary>
    private Task Deliver(NetUserId player)
    {
        return Store(async () =>
        {
            var answers = await _db.GetLateAhelpAnswersAsync(player);
            foreach (var answer in answers.Where(a => !_delivered.Contains(a.Id)))
            {
                if (!_bwoink.DeliverLater(player, answer, Now))
                    break;

                _delivered.Add(answer.Id);
            }

            var done = answers.Select(a => a.Id).Where(_delivered.Contains).ToList();
            if (done.Count == 0)
                return;

            await _db.DeleteLateAhelpAnswersAsync(done);
            _delivered.ExceptWith(done);
        });
    }

    #endregion
}
