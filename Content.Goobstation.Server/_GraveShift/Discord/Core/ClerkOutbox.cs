// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._GraveShift.Discord;

namespace Content.Goobstation.Server._GraveShift.Discord.Core;

/// <summary>
/// How long the outbox holds on to something that does not get through.
/// </summary>
public enum ClerkPatience : byte
{
    /// <summary>Three more tries after 2, 8 and 30 seconds. While the bot is not connected it waits.</summary>
    Normal,

    /// <summary>Like <see cref="Normal"/>, but it is dropped at once if the bot is not connected.</summary>
    DropWhileOffline,

    /// <summary>After those tries once a minute, until it works or somebody calls <see cref="ClerkOutbox.Drop"/>.</summary>
    UntilItWorks,
}

/// <summary>
/// Everything the bot sends by itself goes through here. Each channel or thread has a queue of its own, so what is sent there arrives
/// in the order in which it was handed in. Answers to a command don't need it.
/// </summary>
/// <remarks>
/// <para>Call it from the main thread, with finished posts. The queues are worked off on other threads and never touch the game.</para>
/// <para>Each task ends when Discord has confirmed the work. It fails with a <see cref="ClerkException"/> when the outbox gives up, and is
/// cancelled when the work was dropped. Whoever awaits it in a handler is back on the main thread afterwards. Whoever does not await it
/// needs to do nothing: failures are logged here.</para>
/// <para>Without a bot, or with one that Discord has turned away, there is nothing to wait for, so all work is cancelled at once.</para>
/// <para>Only <see cref="ClerkErrorKind.Unreachable"/> and <see cref="ClerkErrorKind.RateLimited"/> are tried again.
/// A post that is tried again appears only once.</para>
/// </remarks>
public sealed class ClerkOutbox(ClerkSystem clerk)
{
    private static readonly TimeSpan[] Pauses = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(30)];
    private static readonly TimeSpan LongPause = TimeSpan.FromMinutes(1);

    private readonly ClerkSystem _clerk = clerk;

    // Everything below is only used inside this lock.
    private readonly object _lock = new();
    private readonly Dictionary<ulong, Line> _channels = new();
    private readonly Line _roles = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Line _private = new() { Interval = TimeSpan.FromSeconds(2) };
    private ClerkState _state = ClerkState.Off;
    private bool _stopped;

    /// <summary>
    /// A piece of work.
    /// </summary>
    private abstract class Job(ClerkPatience patience)
    {
        public ClerkPatience Patience = patience;

        /// <summary>
        /// The message that it changes, if it is a change of a message.
        /// </summary>
        public ulong? Edits;

        /// <summary>
        /// Whether it posts something new that <see cref="ClerkOutbox.DropPosts"/> may drop.
        /// </summary>
        public bool Posts;

        public int Tries;

        public abstract Task Try(IClerkDiscord discord);
        public abstract void Fail(Exception error);
        public abstract void Cancel();
    }

    private sealed class Job<T>(ClerkPatience patience, Func<IClerkDiscord, Task<T>> work) : Job(patience)
    {
        public Func<IClerkDiscord, Task<T>> Work = work;

        // Whoever waits for it must not go on inside our lock.
        private readonly TaskCompletionSource<T> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<T> Done => _done.Task;

        public override async Task Try(IClerkDiscord discord) => _done.TrySetResult(await Work(discord));

        public override void Cancel() => _done.TrySetCanceled();

        public override void Fail(Exception error)
        {
            _done.TrySetException(error);

            // Reading it tells the runtime that somebody has seen the error, for those who don't wait for the task.
            _ = _done.Task.Exception;
        }
    }

    /// <summary>
    /// A queue, with one worker while there is something in it.
    /// </summary>
    private sealed class Line
    {
        /// <summary>
        /// Null for roles and for private messages.
        /// </summary>
        public ulong? Channel;

        /// <summary>
        /// The shortest time between two pieces of work.
        /// </summary>
        public TimeSpan Interval;

        public readonly LinkedList<Job> Jobs = new();
        public Job? UnderWay;

        /// <summary>
        /// Set when the line was emptied while something was under way, so that it is not tried again.
        /// </summary>
        public bool Dropped;

        public bool HasWorker;
        public DateTimeOffset NotBefore;

        /// <summary>
        /// Wakes the worker up early.
        /// </summary>
        public TaskCompletionSource? Bell;
    }

    /// <summary>
    /// How many pieces of work are waiting or under way in all queues. Any thread.
    /// </summary>
    public int Waiting
    {
        get
        {
            lock (_lock)
            {
                return Lines.Sum(l => l.Jobs.Count + (l.UnderWay == null ? 0 : 1));
            }
        }
    }

    /// <summary>
    /// Whether nothing happens until the clock moves on or the connection comes back. Any thread.
    /// </summary>
    public bool AtRest
    {
        get
        {
            lock (_lock)
            {
                var now = _clerk.Clock.GetUtcNow();
                return Lines.All(l => l.UnderWay == null
                    && (l.Jobs.Count == 0 || _state != ClerkState.Ready || l.NotBefore > now));
            }
        }
    }

    private IEnumerable<Line> Lines => _channels.Values.Append(_roles).Append(_private);

    /// <summary>
    /// Posts in a channel or thread. The result is the number of the message.
    /// </summary>
    /// <param name="keep">Whether <see cref="DropPosts"/> leaves it alone.</param>
    public Task<ulong> Send(ulong channel, ClerkPost post, ClerkPatience patience = ClerkPatience.Normal, bool keep = false)
    {
        var nonce = MakeNonce();
        return Add(channel, new Job<ulong>(patience, discord => discord.Send(channel, post, nonce)) { Posts = !keep });
    }

    /// <summary>
    /// Changes a message of the bot. If an older change of the same message is still waiting, only the newest is sent, and the
    /// tasks of both end with it.
    /// </summary>
    public Task Edit(ulong channel, ulong message, ClerkPost post, ClerkPatience patience = ClerkPatience.Normal)
    {
        Task<bool> Work(IClerkDiscord discord) => Always(discord.Edit(channel, message, post));

        lock (_lock)
        {
            if (_channels.TryGetValue(channel, out var line)
                && line.Jobs.LastOrDefault(j => j.Edits == message) is Job<bool> older)
            {
                older.Work = Work;
                if (older.Patience != ClerkPatience.UntilItWorks)
                    older.Patience = patience;
                return older.Done;
            }

            return Add(channel, new Job<bool>(patience, Work) { Edits = message });
        }
    }

    public Task Delete(ulong channel, ulong message)
    {
        return Run(channel, discord => discord.Delete(channel, message));
    }

    /// <summary>
    /// Any other work that must keep its place in the queue of a channel or thread, such as locking it.
    /// </summary>
    /// <param name="work">Runs on another thread and may run several times, so it must neither touch the game nor post anything.</param>
    public Task<T> Run<T>(ulong channel, Func<IClerkDiscord, Task<T>> work, ClerkPatience patience = ClerkPatience.Normal)
    {
        return Add(channel, new Job<T>(patience, work));
    }

    /// <inheritdoc cref="Run{T}"/>
    public Task Run(ulong channel, Func<IClerkDiscord, Task> work, ClerkPatience patience = ClerkPatience.Normal)
    {
        return Add(channel, new Job<bool>(patience, discord => Always(work(discord))));
    }

    /// <summary>
    /// Gives or takes a role. All of these share one queue, with at most one change per second. They are dropped while the bot is not
    /// connected, because roles are compared after it comes back.
    /// </summary>
    public Task SetRole(ulong user, ulong role, bool has, string reason)
    {
        return Add(_roles, new Job<bool>(ClerkPatience.DropWhileOffline,
            discord => Always(discord.SetMemberRole(user, role, has, reason))));
    }

    /// <summary>
    /// Sends a private message. All of these share one queue, with at most one message every two seconds.
    /// The result is false if the person does not accept messages.
    /// </summary>
    public Task<bool> SendPrivate(ulong user, ClerkPost post)
    {
        var nonce = MakeNonce();
        return Add(_private, new Job<bool>(ClerkPatience.Normal, discord => discord.SendPrivate(user, post, nonce)));
    }

    /// <summary>
    /// It stays the same for every try, so that Discord recognises a post which arrived although the answer got lost.
    /// </summary>
    private static string MakeNonce() => Guid.NewGuid().ToString("N")[..25];

    /// <summary>
    /// Drops everything that waits for a channel or thread. What is under way may still arrive.
    /// </summary>
    public void Drop(ulong channel)
    {
        lock (_lock)
        {
            if (!_channels.TryGetValue(channel, out var line))
                return;

            Empty(line);
            line.NotBefore = default;
        }
    }

    /// <summary>
    /// Like <see cref="Drop"/>, but only new posts. Changes, and taking away what somebody wrote, still go on.
    /// </summary>
    public void DropPosts(ulong channel)
    {
        lock (_lock)
        {
            if (!_channels.TryGetValue(channel, out var line))
                return;

            line.Dropped |= line.UnderWay is { Posts: true };

            // The pause belongs to the post that failed, so what comes next does not wait for it.
            if (line.Jobs.First?.Value.Posts == true)
                line.NotBefore = default;

            foreach (var job in line.Jobs.Where(j => j.Posts).ToList())
            {
                line.Jobs.Remove(job);
                job.Cancel();
            }

            line.Bell?.TrySetResult();
        }
    }

    /// <summary>
    /// Stops all queues at once, for the shutdown. Nothing can be handed in afterwards.
    /// </summary>
    public void Stop()
    {
        lock (_lock)
        {
            _stopped = true;
            foreach (var line in Lines)
            {
                Empty(line);
            }
        }
    }

    /// <summary>
    /// Tells the outbox how the connection is. Only the core calls it.
    /// </summary>
    internal void SetState(ClerkState state)
    {
        lock (_lock)
        {
            _state = state;
            foreach (var line in Lines)
            {
                if (state is ClerkState.Off or ClerkState.Refused)
                {
                    // The next bot starts afresh.
                    Empty(line);
                    line.NotBefore = default;
                    continue;
                }

                if (state == ClerkState.Ready)
                {
                    // Failures from before the gap say nothing about now.
                    foreach (var job in line.Jobs)
                    {
                        job.Tries = 0;
                    }

                    if (line.Interval == TimeSpan.Zero)
                        line.NotBefore = default;
                }
                else
                {
                    foreach (var job in line.Jobs.Where(j => j.Patience == ClerkPatience.DropWhileOffline).ToList())
                    {
                        line.Jobs.Remove(job);
                        job.Cancel();
                    }
                }

                line.Bell?.TrySetResult();
            }
        }
    }

    private static async Task<bool> Always(Task task)
    {
        await task;
        return true;
    }

    private static void Empty(Line line)
    {
        line.Dropped = line.UnderWay != null;
        foreach (var job in line.Jobs)
        {
            job.Cancel();
        }

        line.Jobs.Clear();
        line.Bell?.TrySetResult();
    }

    private Task<T> Add<T>(ulong channel, Job<T> job)
    {
        lock (_lock)
        {
            if (!_channels.TryGetValue(channel, out var line))
                _channels[channel] = line = new Line { Channel = channel };
            return Add(line, job);
        }
    }

    private Task<T> Add<T>(Line line, Job<T> job)
    {
        lock (_lock)
        {
            var hopeless = _stopped || _state is ClerkState.Off or ClerkState.Refused;
            if (hopeless || _state != ClerkState.Ready && job.Patience == ClerkPatience.DropWhileOffline)
            {
                job.Cancel();
                return job.Done;
            }

            line.Jobs.AddLast(job);
            if (!line.HasWorker)
            {
                line.HasWorker = true;
                Task.Run(() => WorkOff(line));
            }

            return job.Done;
        }
    }

    private async Task WorkOff(Line line)
    {
        while (true)
        {
            Job? job = null;
            Task? bell = null;
            DateTimeOffset? until = null;
            lock (_lock)
            {
                if (line.Jobs.First == null)
                {
                    line.HasWorker = false;
                    if (line.Channel is { } channel)
                        _channels.Remove(channel);
                    return;
                }

                if (_state != ClerkState.Ready || line.NotBefore > _clerk.Clock.GetUtcNow())
                {
                    line.Bell = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    bell = line.Bell.Task;
                    if (_state == ClerkState.Ready)
                        until = line.NotBefore;
                }
                else
                {
                    job = line.Jobs.First.Value;
                    line.Jobs.RemoveFirst();
                    line.UnderWay = job;
                    line.Dropped = false;
                }
            }

            if (job == null)
                await Rest(bell!, until);
            else
                await Try(line, job);
        }
    }

    private async Task Rest(Task bell, DateTimeOffset? until)
    {
        if (until is not { } end)
        {
            await bell;
            return;
        }

        // A timer counts whole milliseconds, and one that ends too early would only start the next.
        var time = TimeSpan.FromMilliseconds(Math.Max(Math.Ceiling((end - _clerk.Clock.GetUtcNow()).TotalMilliseconds), 0));
        using var stop = new CancellationTokenSource();
        var timer = Task.Delay(time, _clerk.Clock, stop.Token);

        // If the clock was moved while the timer was made, it would ring too late.
        if (_clerk.Clock.GetUtcNow() < end)
            await Task.WhenAny(bell, timer);
        stop.Cancel();
    }

    private async Task Try(Line line, Job job)
    {
        Exception? error = null;
        try
        {
            await job.Try(_clerk.Discord);
        }
        catch (Exception e)
        {
            error = e;
        }

        TimeSpan? again = null;
        lock (_lock)
        {
            line.UnderWay = null;
            line.NotBefore = _clerk.Clock.GetUtcNow() + line.Interval;
            if (error is ClerkException { Kind: ClerkErrorKind.Unreachable or ClerkErrorKind.RateLimited })
            {
                // The connection can be gone by now.
                if (line.Dropped || _stopped || _state is ClerkState.Off or ClerkState.Refused
                    || _state != ClerkState.Ready && job.Patience == ClerkPatience.DropWhileOffline)
                {
                    job.Cancel();
                    return;
                }

                if (job.Tries < Pauses.Length)
                    again = Pauses[job.Tries];
                else if (job.Patience == ClerkPatience.UntilItWorks)
                    again = LongPause;

                if (again is { } pause)
                {
                    job.Tries++;
                    line.NotBefore = _clerk.Clock.GetUtcNow() + pause;
                    line.Jobs.AddFirst(job);
                    return;
                }
            }

            if (error == null)
                return;

            job.Fail(error);
        }

        if (error is ClerkException known)
            _clerk.OnSendFailed(line.Channel, known);
        else
            _clerk.Log.Error($"Error in the outbox of the Discord bot:\n{error}");
    }
}
