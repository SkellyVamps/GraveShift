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

namespace Content.Goobstation.Server._GraveShift.Discord.Ahelp;

// From the game to the thread: lines, the ping, opening and closing.
public sealed partial class ClerkAhelpSystem
{
    /// <summary>
    /// A line of the game together with its beginning. It leaves room in a post for the time and a ping.
    /// </summary>
    private const int MaxLine = 1900;

    /// <summary>
    /// What comes after this in one line of the game is cut off, so that nobody can fill the channel with one line.
    /// </summary>
    private const int MaxText = 6000;

    /// <summary>
    /// If more lines wait for a thread, several go into one post.
    /// </summary>
    private const int ManyLines = 100;

    /// <summary>
    /// If so many characters wait for a thread, more from the player is left out. Discord takes about one post in a second, so this is one
    /// or two minutes.
    /// </summary>
    private const int MaxWaiting = 100 * MaxLine;

    /// <summary>
    /// If more posts from the player wait, they are left out when staff close the conversation or the player is banned.
    /// </summary>
    private const int FloodLines = 10;

    /// <summary>
    /// A line that is older than this shows when it was written.
    /// </summary>
    private static readonly TimeSpan ShowTimeAfter = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The conversation whose lines from Discord are being passed on right now.
    /// </summary>
    private Conversation? _passing;

    private void OnGameMessage(AHelpMessageEvent args)
    {
        if (!IsOn)
            return;

        var line = args.Line;
        // What came from Discord is posted anew in the thread where it was written, also if that round is over.
        var talk = line.FromBot && _passing != null ? _passing : GetTalk(args.Player, _ticker.RoundId);
        if (!args.FromStaff)
            talk.Name = line.SenderName;
        if (args.Received)
            talk.ToldAbsent = false;

        if (line.FromBot || !IsWithWebhook(talk, args.ByWebhook))
        {
            // Staff who ask for help themselves can't be the ones who answer.
            var others = args.ActiveStaff - (line.SenderAdmin?.HasFlag(AdminFlags.Adminhelp) == true ? 1 : 0);
            var unanswered = !args.FromStaff && !line.FromWebhook && others <= 0;
            var texts = Describe(args);
            if (args.FromStaff || !IsFull(talk))
            {
                foreach (var text in texts)
                {
                    Add(talk, new Line(text, Now) { Stored = !line.FromBot, Unanswered = unanswered, FromPlayer = !args.FromStaff });
                }
            }
            else
            {
                talk.LeftOut += texts.Count;
            }
        }

        if (args.FromStaff && !line.Message.AdminOnly && !args.Received)
            KeepForLater(talk, args);
    }

    private void OnGameNotice(AHelpNoticeEvent args)
    {
        // It is no reason to open a conversation.
        if (!IsOn || !_talks.TryGetValue(MakeKey(args.Player, _ticker.RoundId), out var talk))
            return;

        if (args.Kind == PlayerStatusType.Connected)
            talk.ToldAbsent = false;
        else if (args.Kind == PlayerStatusType.Banned)
            DropFlood(talk);

        if (IsWithWebhook(talk, args.ByWebhook) || talk.Info is { State: DiscordMessageState.Closed })
            return;

        // The reason of a ban can be long.
        var text = ClerkText.Cut(ClerkText.ToDiscord(ClerkText.OneLine(args.Text)), MaxLine / 2);
        Add(talk, new Line(Loc.GetString("clerk-ahelp-notice", ("name", Clean(args.Name)), ("text", text)), Now) { Stored = true });
    }

    /// <summary>
    /// Whether the webhook is in use now, so that the bot must not take this line.
    /// </summary>
    private bool IsWithWebhook(Conversation talk, bool taken)
    {
        if (taken)
            NoteWebhook(talk, Now);
        return taken || _bwoink.WebhookAllowed;
    }

    private void NoteWebhook(Conversation talk, DateTimeOffset from)
    {
        talk.Elsewhere = (talk.Elsewhere?.From ?? from, Now);
    }

    /// <summary>
    /// How a line of admin help stands on Discord. A very long one becomes several, each with the name in front, so that nobody can make
    /// the second half look like a line of somebody else.
    /// </summary>
    private List<string> Describe(AHelpMessageEvent args)
    {
        var line = args.Line;
        var place = Loc.GetString(line.FromWebhook ? "clerk-ahelp-from-discord" : "clerk-ahelp-from-game");
        var name = Clean(line.SenderName);
        var title = line.SenderAdmin?.Title is { Length: > 0 } own ? Clean(own) : Loc.GetString("clerk-ahelp-no-title");
        var kind = line.Message.AdminOnly ? "clerk-ahelp-line-secret"
            : args.FromStaff ? "clerk-ahelp-line-staff"
            : "clerk-ahelp-line";

        string Make(string piece) => Loc.GetString(kind, ("place", place), ("title", title), ("name", name), ("text", piece));

        // First of all, because the game has no limit for the length.
        var text = ClerkText.OneLine(ClerkText.Cut(line.Message.Text, MaxText));
        text = ClerkText.Cut(ClerkText.ToDiscord(text), MaxText);
        return ClerkText.Split(text, MaxLine - Make(string.Empty).Length).Select(Make).ToList();
    }

    /// <summary>
    /// Puts a line at the end of what waits for Discord.
    /// </summary>
    private void Add(Conversation talk, Line line)
    {
        talk.Waiting.Add(line);
        _clerk.Hand(async () =>
        {
            if (line.Stored)
                await Store(() => Keep(talk, line));
            Send(talk);
        });
    }

    private async Task Keep(Conversation talk, Line line)
    {
        line.Id = await _db.AddAhelpOutboxAsync(new AhelpOutboxLine(talk.Player, Kind, line.Text, line.Unanswered, talk.Round, line.Time));
        if (!_loaded && !talk.Forgotten)
            _own.Add(line.Id.Value);
    }

    /// <summary>
    /// Forgets lines that Discord or the webhook has.
    /// </summary>
    private void Done(IReadOnlyCollection<Line> lines)
    {
        if (!lines.Any(line => line.Stored))
            return;

        // After they were stored, so each has its number by then.
        _clerk.Hand(() => Store(() => _db.DeleteAhelpOutboxAsync(lines.Select(line => line.Id).OfType<int>().ToList())));
    }

    /// <summary>
    /// Whether so much waits that more from the player is left out. Once that has begun it goes on until Discord has caught up, so that
    /// staff read about it only once.
    /// </summary>
    private static bool IsFull(Conversation talk) => talk.LeftOut > 0 || talk.Waiting.Sum(line => line.Text.Length) >= MaxWaiting;

    /// <summary>
    /// Leaves out what the player wrote and nobody has read yet, if it is a lot. Staff have made up their minds and need not wait for it.
    /// </summary>
    private void DropFlood(Conversation talk)
    {
        var lines = talk.Waiting.Where(line => line.FromPlayer && !talk.Posting.Contains(line)).ToHashSet();
        if (lines.Count <= FloodLines)
            return;

        talk.Waiting.RemoveAll(lines.Contains);
        talk.LeftOut += lines.Count;
        Done(lines);
    }

    /// <summary>
    /// Puts at the end of what waits how much was left out.
    /// </summary>
    private void TellLeftOut(Conversation talk)
    {
        if (talk.LeftOut == 0)
            return;

        talk.Waiting.Add(new Line(Loc.GetString("clerk-ahelp-left-out", ("count", talk.LeftOut)), Now) { Stored = true });
        talk.LeftOut = 0;
    }

    /// <summary>
    /// Hands the lines that wait to the webhook, because the bot is away.
    /// </summary>
    private void PassToWebhook()
    {
        foreach (var talk in _talks.Values.Where(t => t.Waiting.Count > 0).ToList())
        {
            if (talk.WithWebhook || talk.WebhookRetry.IsPause || _bwoink.IsRelaying(talk.Player))
                continue;

            if (talk.Info?.Thread is { } thread)
                _clerk.Outbox.Drop(thread);
            _ = PassToWebhook(talk);
        }
    }

    /// <summary>
    /// Hands over the lines of one conversation. Those that the webhook did not take stay here.
    /// </summary>
    private async Task PassToWebhook(Conversation talk)
    {
        talk.WithWebhook = true;
        try
        {
            TellLeftOut(talk);
            var all = talk.Waiting.ToHashSet();

            // The others are on Discord already, only not under the name in the game.
            var lines = talk.Waiting.Where(line => line.Stored).ToList();

            // Who was pinged by the bot is not pinged again.
            var pinged = talk.Info is { Pinged: true } && !talk.Pinging;
            var unanswered = !pinged && lines.Any(line => line.Unanswered);
            var count = await _bwoink.PassToWebhook(talk.Player, lines.Select(Show).ToList(), unanswered);
            if (count > 0)
            {
                var taken = lines.Take(count).ToHashSet();
                NoteWebhook(talk, lines[0].Time);
                talk.Waiting.RemoveAll(taken.Contains);
                Done(taken);

                // The webhook has rung for all of them.
                foreach (var line in lines.Skip(count))
                {
                    line.Unanswered = false;
                }
            }

            if (count == lines.Count)
            {
                talk.Waiting.RemoveAll(line => !line.Stored && all.Contains(line));
                talk.WebhookRetry.Worked();
            }
            else if (_bwoink.WebhookAllowed)
            {
                talk.WebhookRetry.Failed();
            }
        }
        catch (Exception e)
        {
            talk.WebhookRetry.Failed();
            Log.Error($"Error while handing admin help to the webhook:\n{e}");
        }
        finally
        {
            talk.WithWebhook = false;
        }

        // The bot can be back by now.
        Send(talk);
    }

    private string Show(Line line)
    {
        var age = Now - line.Time;
        if (age < ShowTimeAfter)
            return line.Text;

        return $"{ClerkText.Time(line.Time, age < TimeSpan.FromHours(12) ? 't' : 'f')} {line.Text}";
    }

    /// <summary>
    /// Starts to bring what waits to Discord, unless somebody does already. Nobody waits for the end, which can take as long as Discord is
    /// away.
    /// </summary>
    private void Send(Conversation talk)
    {
        if (talk.Busy || talk.WithWebhook || talk.Retry.IsPause)
            return;

        talk.Busy = true;
        _ = Run();
        return;

        async Task Run()
        {
            try
            {
                await SendAll(talk);
                talk.Retry.Worked();
            }
            catch (OperationCanceledException)
            {
                // The connection is gone, or the webhook has taken over.
            }
            catch (ClerkException e)
            {
                // The outbox has written it into the log.
                talk.Repaired = false;
                talk.Retry.Failed();
                if (e.Kind == ClerkErrorKind.Forbidden && _clerk.Number(ClerkCVars.AhelpChannel) is { } channel)
                {
                    // The core only checks a channel again if something failed in the channel itself, and not in its threads.
                    _ = _clerk.Outbox.Run(channel, _ => Task.FromException(e));
                }
            }
            catch (Exception e)
            {
                talk.Retry.Failed();
                Log.Error($"Error in admin help on Discord:\n{e}");
            }
            finally
            {
                talk.Busy = false;
            }
        }
    }

    private async Task SendAll(Conversation talk)
    {
        while (!talk.Forgotten && !talk.WithWebhook && _clerk.ChannelWorks(ClerkCVars.AhelpChannel))
        {
            if (talk.Elsewhere is var (from, to)
                && (talk.Waiting.Count > 0 || talk.Info is { Thread: not null, State: DiscordMessageState.Open }))
            {
                talk.Elsewhere = null;
                talk.Waiting.Insert(0, new Line(
                    Loc.GetString("clerk-ahelp-elsewhere", ("from", ClerkText.Time(from, 't')), ("to", ClerkText.Time(to, 't'))),
                    Now));
            }

            if (talk.Waiting.Count > 0)
            {
                var thread = await OpenThread(talk);

                // The webhook may have taken them in the meantime, or is about to.
                if (talk.Waiting.Count > 0 && !talk.WithWebhook)
                    await SendNext(talk, thread);
            }
            else if (talk.LeftOut > 0)
            {
                TellLeftOut(talk);
            }
            else if (talk.Closing != null)
            {
                await Close(talk);
            }
            else
            {
                return;
            }
        }
    }

    /// <summary>
    /// Posts the next line, or several if very many wait.
    /// </summary>
    private async Task SendNext(Conversation talk, ulong thread)
    {
        var lines = new List<Line> { talk.Waiting[0] };
        var text = Show(lines[0]);
        if (talk.Waiting.Count > ManyLines)
        {
            foreach (var line in talk.Waiting.Skip(1))
            {
                var next = Show(line);
                if (text.Length + 1 + next.Length > MaxLine)
                    break;

                text += $"\n{next}";
                lines.Add(line);
            }
        }

        talk.Posting = lines;
        ulong? ping = null;
        if (talk.Info is { Pinged: false } && lines.Any(line => line.Unanswered))
            ping = _clerk.Number(CCVars.DiscordAhelpMention);

        // Before the post, so that a restart can't ping twice.
        if (ping != null)
        {
            talk.Pinging = true;
            await Change(talk, info => info with { Pinged = true });
        }

        var arrived = false;
        try
        {
            if (talk.WithWebhook)
                throw new OperationCanceledException();

            await _clerk.Outbox.Send(thread, new ClerkPost(text) { PingRole = ping }, ClerkPatience.UntilItWorks);
            arrived = true;
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone && !talk.Repaired)
        {
            // Somebody has deleted the thread. The next round of the loop makes a new one.
            talk.Repaired = true;
            Unregister(talk);
            await Change(talk, info => info with { Message = null, Thread = null, LastHandled = null });
            return;
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Rejected)
        {
            if (talk.Repaired)
            {
                // It would hold up all others for ever.
                Log.Error($"Discord does not accept a line of admin help, so it is left out (conversation {talk.Key}).");
                talk.Waiting.RemoveAll(lines.Contains);
                Done(lines);
                return;
            }

            // Somebody may have locked the thread and put it away.
            talk.Repaired = true;
            await _clerk.Outbox.Run(thread, discord => discord.SetThread(thread, false, false));
            return;
        }
        finally
        {
            // Nobody has heard it, whatever the reason was. The next try or the webhook does it.
            if (ping != null && !arrived)
                await Change(talk, info => info with { Pinged = false });
            talk.Pinging = false;
        }

        talk.Repaired = false;
        talk.Waiting.RemoveAll(lines.Contains);
        Done(lines);
        foreach (var original in lines.Select(line => line.Original).OfType<ulong>())
        {
            _ = DeleteOriginal(thread, original);
        }
    }

    /// <summary>
    /// The thread of a conversation. It is made if there is none, and counts as open again if it was closed.
    /// </summary>
    private async Task<ulong> OpenThread(Conversation talk)
    {
        await Look(talk);
        var name = await GetName(talk);
        if (talk.Info is { Thread: { } present } known)
        {
            if (known.State == DiscordMessageState.Closed)
            {
                // Discord itself brings back a thread that was put away as soon as something is posted there.
                talk.Opened = Now;
                await Change(talk, info => info with { State = DiscordMessageState.Open });
                if (known.Message is { } start)
                    _ = _clerk.Outbox.Edit(known.Channel, start, MakeStart(talk, name, closed: false));
            }

            return present;
        }

        if (_clerk.Number(ClerkCVars.AhelpChannel) is not { } channel)
            throw new OperationCanceledException();

        var guild = _clerk.Discord.GuildId;
        var last = await _db.GetLatestDiscordMessageAsync(guild, Kind, MakeKeyStart(talk.Player), except: talk.Key);

        // The message can be there already if the thread did not work out.
        if (talk.Info is not { Message: { } message } started || started.Channel != channel)
        {
            message = await _clerk.Outbox.Send(channel, MakeStart(talk, name, closed: false), ClerkPatience.DropWhileOffline);
            talk.Opened = Now;
            talk.Info = new DiscordMessageInfo(guild, Kind, talk.Key)
            {
                Channel = channel,
                Message = message,
                Round = talk.Round,
                Pinged = talk.Info?.Pinged ?? false,
            };
            await Change(talk, info => info);
            Register(talk);
        }

        var title = ClerkText.Cut(ClerkText.OneLine(Loc.GetString("clerk-ahelp-thread", ("name", name), ("round", talk.Round.ToString()))), 100);
        ulong thread;
        try
        {
            thread = await _clerk.Outbox.Run(channel,
                discord => discord.OpenThread(channel, title, message),
                ClerkPatience.DropWhileOffline);
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Rejected)
        {
            // It has one, only the answer to an earlier try got lost. A thread always has the number of its message.
            thread = message;
        }
        catch (ClerkException e) when (e.Kind == ClerkErrorKind.Gone)
        {
            await Change(talk, info => info with { Message = null });
            throw;
        }

        await Change(talk, info => info with { Thread = thread });
        Register(talk);
        if (last is { Thread: { } before })
            talk.Waiting.Insert(0, new Line(Loc.GetString("clerk-ahelp-previous", ("thread", ClerkText.Channel(before))), Now));
        return thread;
    }

    /// <summary>
    /// The message in the channel that the thread hangs on.
    /// </summary>
    private ClerkPost MakeStart(Conversation talk, string name, bool closed)
    {
        var text = Loc.GetString(closed ? "clerk-ahelp-start-closed" : "clerk-ahelp-start", ("name", Clean(name)), ("round", talk.Round.ToString()));
        return new ClerkPost(text)
        {
            Buttons = closed ? [] : [new ClerkButton(ClerkId.Make(CloseButton, talk.Key), Loc.GetString("clerk-ahelp-close"))],
        };
    }

    private async Task Close(Conversation talk)
    {
        await Look(talk);
        if (talk is { Info: { Thread: { } thread, State: DiscordMessageState.Open } info, Closing: { } words })
        {
            try
            {
                await _clerk.Outbox.Send(thread, new ClerkPost(words), ClerkPatience.DropWhileOffline);
                await _clerk.Outbox.Run(thread, discord => discord.SetThread(thread, null, true), ClerkPatience.DropWhileOffline);
            }
            catch (ClerkException e) when (e.Kind is ClerkErrorKind.Gone or ClerkErrorKind.Forbidden or ClerkErrorKind.Rejected)
            {
                // Trying again would not help, and to the bot it is closed.
            }

            if (info.Message is { } start)
                _ = _clerk.Outbox.Edit(info.Channel, start, MakeStart(talk, await GetName(talk), closed: true));
            await Change(talk, now => now with { State = DiscordMessageState.Closed });
        }
        else if (talk.Info is { State: DiscordMessageState.Open })
        {
            // Its thread was never made.
            await Change(talk, now => now with { State = DiscordMessageState.Closed });
        }

        talk.Closing = null;
    }

    private async Task OnCloseClick(ClerkCall call)
    {
        // The key comes from Discord, so only a conversation that the database knows counts.
        var talk = _talks.GetValueOrDefault(call.Argument);
        if (talk?.Info == null
            && await _db.GetDiscordMessageAsync(_clerk.Discord.GuildId, Kind, call.Argument) is { } known)
        {
            talk = GetTalk(known);
        }

        if (talk?.Info is not { } info)
        {
            await call.Answer(Loc.GetString("clerk-ahelp-close-unknown"));
            return;
        }

        if (info.State == DiscordMessageState.Closed)
        {
            await call.Answer(Loc.GetString("clerk-ahelp-close-already"));
            return;
        }

        DropFlood(talk);
        talk.Closing = Loc.GetString("clerk-ahelp-closed", ("name", Clean(call.Actor!.Name)));
        Send(talk);
        await call.Answer(Loc.GetString("clerk-ahelp-closing"));
    }
}
