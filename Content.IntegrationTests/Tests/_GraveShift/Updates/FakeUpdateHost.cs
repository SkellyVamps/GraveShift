// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Content.Goobstation.Server._GraveShift.Updates;
using Content.Server._GraveShift.Database;
using Content.Server.ServerUpdates;
using Moq;
using Robust.Server;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._GraveShift.Updates;

/// <summary>
/// The folder of the server and the scripts, without any program. What <see cref="UpdateMarks"/> knows are real files in a temporary folder,
/// everything else is only in memory. <see cref="RunScript"/> does what start.sh does between two starts of the game.
/// </summary>
public sealed class FakeUpdateHost : IUpdateHost, IDisposable
{
    private readonly object _lock = new();
    private readonly HashSet<UpdateVersion> _installed = new();

    public UpdateFolder Folder { get; } = new();

    public UpdateMarks Marks => Folder.Marks;

    /// <summary>
    /// What the running version says about itself. Null: it is no release of ours.
    /// </summary>
    public ReleaseInfo? Running { get; set; } = ReleaseMaker.Info(41);

    public string? Approvals { get; set; }

    public string? Cards { get; set; }

    public UpdateOrder? Order { get; private set; }

    /// <summary>
    /// What was written into update/db. Null if it is not there.
    /// </summary>
    public (PostgresSettings Settings, int Major)? Database { get; private set; }

    public WebhookAddress? Webhook { get; private set; }

    public (ulong? PingRole, int CopyDays)? Settings { get; private set; }

    public UpdateResult? Result { get; set; }

    public List<BlockedVersion> Blocked { get; } = new();

    /// <summary>
    /// Everything that was changed or started, in order: "approvals", "cards", "order graveshift-42", "delete order", "fetch graveshift-42", "try-copy",
    /// "cancel graveshift-42", "db", "delete db", "webhook", "settings".
    /// </summary>
    public List<string> Done { get; } = new();

    /// <summary>
    /// Called before each entry of <see cref="Done"/>, which is then left out if this returns an error. The error is thrown.
    /// </summary>
    public Func<string, Exception?>? Fail { get; set; }

    /// <summary>
    /// What the next downloads say, one after another. When it is empty they are ready.
    /// </summary>
    public Queue<FetchResult> Fetches { get; } = new();

    public List<FetchRequest> Requests { get; } = new();

    /// <summary>
    /// Every download and every trial copy waits for this.
    /// </summary>
    public Task Wait { get; set; } = Task.CompletedTask;

    public FetchProgress Progress { get; set; }

    public CopySize? Copy { get; set; } = new CopySize(50_000_000, 20);

    public DiskSpace? Space { get; set; } = new DiskSpace(3000, 100_000);

    public string? ConfigSum { get; set; } = new('c', 64);

    /// <summary>
    /// Somebody has pressed Stop, which also ends the programs.
    /// </summary>
    public bool Stopped { get; set; }

    public List<string> NewSettings { get; } = new();

    /// <summary>
    /// The versions that lie there completely unpacked, without the running one.
    /// </summary>
    public IReadOnlyCollection<UpdateVersion> Installed => _installed;

    private void Do(string what)
    {
        lock (_lock)
        {
            if (Fail?.Invoke(what) is { } error)
                throw error;
            Done.Add(what);
        }
    }

    private void EndIfStopped()
    {
        if (Stopped)
            throw new OperationCanceledException();
    }

    public ReleaseInfo? ReadRunning() => Running;

    public ScriptState ReadState()
    {
        return new ScriptState(
            UpdateVersion.Read(Marks.Current),
            Order?.Version,
            Result,
            UpdateVersion.Read(Marks.TrialVersion),
            UpdateVersion.Read(Marks.Previous),
            Marks.OnTrial,
            Blocked.ToList());
    }

    public string? ReadApprovals() => Approvals;

    public void WriteApprovals(string text)
    {
        Do("approvals");
        Approvals = text;
    }

    public string? ReadCards() => Cards;

    public void WriteCards(string text)
    {
        Do("cards");
        Cards = text;
    }

    public void WriteOrder(UpdateOrder order)
    {
        Do($"order {order.Version}");
        Assert.That(order.LimitMb, Is.Not.Negative, "The script takes no such order.");
        Assert.That(order.Copy == null || Database != null, "The script needs update/db for the copy.");
        Assert.That(_installed, Does.Contain(order.Version), "The version of the order is not there.");
        Order = order;
    }

    public void DeleteOrder()
    {
        Do("delete order");
        Order = null;
    }

    public void WriteDatabase(PostgresSettings settings, int postgresMajor)
    {
        Do("db");
        Database = (settings, postgresMajor);
    }

    public void DeleteDatabase()
    {
        Do("delete db");
        Database = null;
    }

    public void WriteWebhook(WebhookAddress? address)
    {
        Do("webhook");
        Webhook = address;
    }

    public void WriteSettings(ulong? pingRole, int copyDays)
    {
        Do("settings");
        Settings = (pingRole, copyDays);
    }

    public async Task<string?> GetConfigSum(CancellationToken cancel = default)
    {
        await Task.Yield();
        EndIfStopped();
        return ConfigSum;
    }

    public async Task<FetchResult> Fetch(FetchRequest request, CancellationToken cancel = default)
    {
        Do($"fetch {request.Release.Version}");
        lock (_lock)
        {
            Requests.Add(request);
        }

        await Task.Yield();
        await Wait.WaitAsync(cancel);
        lock (_lock)
        {
            var result = Fetches.TryDequeue(out var next) ? next : FetchResult.Ready;
            _installed.RemoveWhere(version => !request.Keep.Contains(version) && version != Order?.Version);
            if (result == FetchResult.Ready)
                _installed.Add(request.Release.Version);
            return result;
        }
    }

    public FetchProgress GetProgress(UpdateVersion version) => Progress;

    public async Task<bool> CancelFetch(UpdateVersion version)
    {
        Do($"cancel {version}");
        await Task.Yield();
        lock (_lock)
        {
            _installed.Remove(version);
            return true;
        }
    }

    public async Task<CopySize?> TryCopy(CancellationToken cancel = default)
    {
        Do("try-copy");
        Assert.That(Database, Is.Not.Null, "The script needs update/db for the copy.");
        await Task.Yield();
        await Wait.WaitAsync(cancel);
        EndIfStopped();
        return Copy;
    }

    public async Task<DiskSpace?> MeasureSpace(CancellationToken cancel = default)
    {
        await Task.Yield();
        EndIfStopped();
        return Space;
    }

    public IReadOnlyList<string> GetNewSettings(UpdateVersion version) => NewSettings;

    /// <summary>
    /// The game has ended, and the start script does its work before the next start: it carries out an order, whatever was the reason for the
    /// end, and deletes what doesn't outlive a start.
    /// </summary>
    /// <param name="refuse">Why the order is not carried out, a word of not_installed in start.sh. Null: it is.</param>
    public void RunScript(string? refuse = null)
    {
        File.Delete(Folder.At("update/leaving"));
        Database = null;
        if (Order is not { } order)
            return;

        Order = null;
        if (refuse != null)
        {
            Result = new UpdateResult(order.Version, false, refuse);
            return;
        }

        var previous = Marks.OnTrial ? Marks.Previous : Marks.Current;
        Result = null;
        Folder.Write("versions/current.txt", $"{order.Version}\n");
        Folder.Write("update/trial/info",
            $"VERSION={order.Version}\nPREVIOUS={previous}\nCOPY={(order.Copy == null ? "none" : UpdateFolder.Copy)}\nCOPY_SHA256=none\nDATABASE={order.Database}\nCHANGED={(order.Copy == null ? "no" : "yes")}\n");
        Folder.Write("update/trial/not-started", "");
        Folder.Write("update/trial/not-proven", "");
        Running = ReleaseMaker.Info(order.Version.Number);
    }

    /// <summary>
    /// The owner has gone back to the version before, as "go_back" in start.sh does it.
    /// </summary>
    public void GoBack()
    {
        var from = new UpdateVersion(int.Parse(Marks.TrialVersion!.Split('-')[1]));
        Folder.Write("versions/current.txt", $"{Marks.Previous}\n");
        Folder.Write("update/trial/taken-back", "");
        Order = null;
        Database = null;
        Result = new UpdateResult(from, true, null);
        Blocked.Add(new BlockedVersion(from, true));
        Running = ReleaseMaker.Info(int.Parse(Marks.Current!.Split('-')[1]));
    }

    public void Dispose()
    {
        Folder.Dispose();
    }
}

/// <summary>
/// Puts a clock and an end of the program into a <see cref="ServerUpdateManager"/> that the test controls, so that nothing really shuts down.
/// Give it back with <see cref="Dispose"/> if the manager is the one of a running test server. Main thread of the server only.
/// </summary>
public sealed class ManagerParts : IDisposable
{
    private readonly ServerUpdateManager _manager;
    private readonly UpdateMarks? _marks;
    private readonly bool _started;
    private readonly Dictionary<FieldInfo, object?> _old = new();

    /// <summary>
    /// What the server counts as the time since its start.
    /// </summary>
    public TimeSpan Time { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The texts with which the server was told to end.
    /// </summary>
    public List<string?> Shutdowns { get; } = new();

    public ManagerParts(ServerUpdateManager manager, UpdateMarks? marks)
    {
        _manager = manager;
        _marks = manager.Marks;
        _started = manager.Started;
        manager.Marks = marks;

        var timing = new Mock<IGameTiming>();
        timing.SetupGet(t => t.RealTime).Returns(() => Time);
        Set(timing.Object);
        var server = new Mock<IBaseServer>();
        server.Setup(s => s.Shutdown(It.IsAny<string?>())).Callback((string? reason) => Shutdowns.Add(reason));
        Set(server.Object);
    }

    /// <summary>
    /// Replaces the dependency of this type.
    /// </summary>
    public void Set<T>(T part) where T : class
    {
        var field = typeof(ServerUpdateManager)
            .GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(f => f.FieldType == typeof(T));
        _old.TryAdd(field, field.GetValue(_manager));
        field.SetValue(_manager, part);
    }

    /// <summary>
    /// The manager is as before the first update again, as after a restart of the program.
    /// </summary>
    public void Restart()
    {
        Property(nameof(ServerUpdateManager.Leaving), false);
        _manager.ClearUpdate();
        Property(nameof(ServerUpdateManager.Started), false);
        var mark = typeof(ServerUpdateManager).GetField("_nextStartedMark", BindingFlags.Instance | BindingFlags.NonPublic)!;
        mark.SetValue(_manager, TimeSpan.Zero);
        Shutdowns.Clear();
    }

    private void Property(string name, bool value)
    {
        typeof(ServerUpdateManager).GetProperty(name)!.SetValue(_manager, value);
    }

    public void Dispose()
    {
        Restart();
        Property(nameof(ServerUpdateManager.Started), _started);
        _manager.Marks = _marks;
        foreach (var (field, value) in _old)
        {
            field.SetValue(_manager, value);
        }
    }
}

/// <summary>
/// A clock that stands still until <see cref="Now"/> is changed.
/// </summary>
public sealed class UpdateClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2027, 1, 3, 20, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => Now;

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => Now.UtcTicks;

    /// <summary>
    /// All that were ever made. They don't go by any time, only by <see cref="Fire"/>.
    /// </summary>
    public List<HandTimer> Timers { get; } = new();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new HandTimer(() => callback(state), dueTime, period);
        Timers.Add(timer);
        return timer;
    }

    /// <summary>
    /// The time of every timer has come that was not disposed.
    /// </summary>
    public void Fire()
    {
        foreach (var timer in Timers.Where(t => !t.Disposed).ToList())
        {
            timer.Callback();
        }
    }

    public sealed class HandTimer(Action callback, TimeSpan dueTime, TimeSpan period) : ITimer
    {
        public Action Callback { get; } = callback;
        public TimeSpan DueTime { get; } = dueTime;
        public TimeSpan Period { get; } = period;
        public bool Disposed { get; private set; }

        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

        public void Dispose() => Disposed = true;

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
