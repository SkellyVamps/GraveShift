// SPDX-License-Identifier: AGPL-3.0-or-later

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Content.Server._GraveShift.Database;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// The real folder of the server, and the real programs.
/// </summary>
/// <param name="marks">Knows where the folder is, and reads what belongs to the trial of a version.</param>
/// <param name="log">Gets what went wrong, never with a password, an address or the output of a program.</param>
/// <param name="program">The folder of the version in use. Null: the one from which this program was started.</param>
/// <param name="stop">Somebody has pressed Stop, so the game is about to end.</param>
public sealed partial class UpdateHost(UpdateMarks marks, ISawmill log, string? program = null, CancellationToken stop = default) : IUpdateHost
{
    private const string Config = "server_config.toml";
    private static readonly string[] CardsFile = ["data", "updates", "cards.json"];

    // What start.sh takes, see db_run, setting and check_order there.
    [GeneratedRegex(@"\A[A-Za-z0-9._:/%-]+\z")]
    private static partial Regex Host();

    [GeneratedRegex(@"\A[0-9]{15,22}\z")]
    private static partial Regex Role();

    // What the scripts say.
    [GeneratedRegex(@"\Agraveshift-[1-9][0-9]{0,8}\z")]
    private static partial Regex Version();

    [GeneratedRegex(@"\A(not-installed|taken-back)\z")]
    private static partial Regex Result();

    [GeneratedRegex(@"\A[a-z-]{1,30}\z")]
    private static partial Regex Word();

    [GeneratedRegex(@"\ACOPY ([0-9]{1,15}) ([0-9]{1,9})\n\z")]
    private static partial Regex Copied();

    [GeneratedRegex(@"\A([0-9]{1,12})\t\.\n\z")]
    private static partial Regex Used();

    [GeneratedRegex(@"\n[ \t]*([0-9]{1,12})\n\z")]
    private static partial Regex Free();

    // The programs have limits of their own. These are only for one that hangs.
    private static readonly TimeSpan ShortLimit = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan CopyLimit = TimeSpan.FromHours(2.5);
    private static readonly TimeSpan FetchLimit = TimeSpan.FromHours(6);

    /// <summary>
    /// Stop reaches the game and the programs at the same moment, and the end of a program can be heard first. So a failure is only
    /// believed after this time.
    /// </summary>
    public TimeSpan StopDelay { get; init; } = TimeSpan.FromSeconds(3);

    private readonly CancellationToken _stop = stop;
    private readonly UpdateMarks _marks = marks;
    private readonly ISawmill _log = log;
    private readonly string _program = program ?? AppContext.BaseDirectory;

    private string At(params string[] path) => Path.Combine([_marks.Home, .. path]);

    private string Script => At("start.sh");
    private string Ready => At("update", "ready");
    private string Database => At("update", "db");

    #region Reading

    public ReleaseInfo? ReadRunning()
    {
        if (!File.Exists(Path.Combine(_program, "build.json")) || ReadBytes(Path.Combine(_program, "release-info.json")) is not { } json)
            return null;

        try
        {
            return ReleaseInfo.Read(json);
        }
        catch (FormatException)
        {
            _log.Error("release-info.json of the version in use can't be read, so the server can't tell what a new version would change.");
            return null;
        }
    }

    public ScriptState ReadState()
    {
        return new ScriptState(
            UpdateVersion.Read(_marks.Current),
            UpdateVersion.Read(Value(Ready, "VERSION", Version())),
            ReadResult(),
            UpdateVersion.Read(_marks.TrialVersion),
            UpdateVersion.Read(_marks.Previous),
            _marks.OnTrial,
            ReadBlocked());
    }

    private UpdateResult? ReadResult()
    {
        var file = At("update", "result");
        if (Value(file, "RESULT", Result()) is not { } result || UpdateVersion.Read(Value(file, "VERSION", Version())) is not { } version)
            return null;

        var back = result == "taken-back";
        return new UpdateResult(version, back, back ? null : Value(file, "WHY", Word()));
    }

    // One line each: version, "failed" or "taken-back", time.
    private List<BlockedVersion> ReadBlocked()
    {
        return Lines(At("data", "updates", "blocked"))
            .Select(line => line.Split(' '))
            .Where(words => words.Length > 1 && UpdateVersion.TryParse(words[0], out _))
            .Select(words => new BlockedVersion(UpdateVersion.Read(words[0])!.Value, words[1] == "taken-back"))
            .DistinctBy(blocked => blocked.Version)
            .ToList();
    }

    public string? ReadApprovals() => ReadBytes(At("update", "approvals.json")) is { } text ? Encoding.UTF8.GetString(text) : null;

    public string? ReadCards() => ReadBytes(At(CardsFile)) is { } text ? Encoding.UTF8.GetString(text) : null;

    public FetchProgress GetProgress(UpdateVersion version)
    {
        long? bytes = null;
        try
        {
            var part = new FileInfo(At("update", $"{version}.zip.part"));
            if (part.Exists)
                bytes = part.Length;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It was deleted just now.
        }

        return new FetchProgress(bytes, Directory.Exists(At("versions", $"{version}.new")));
    }

    public IReadOnlyList<string> GetNewSettings(UpdateVersion version)
    {
        return ReadBytes(At("versions", version.ToString(), Config)) is { } example && ReadBytes(At(Config)) is { } own
            ? ConfigKeys.Missing(Encoding.UTF8.GetString(example), Encoding.UTF8.GetString(own))
            : [];
    }

    /// <summary>
    /// The function "value" of the script: that of the last line KEY=..., but only if it looks as it must.
    /// </summary>
    private string? Value(string file, string key, Regex pattern)
    {
        var line = Lines(file).LastOrDefault(l => l.StartsWith($"{key}=", StringComparison.Ordinal));
        var text = line?[(key.Length + 1)..];
        return text != null && pattern.IsMatch(text) ? text : null;
    }

    // Byte by byte, as the script does it: with UTF-8 three invisible bytes in front would be lost.
    private string[] Lines(string file)
    {
        return ReadBytes(file) is { } text
            ? Encoding.Latin1.GetString(text).Replace("\0", string.Empty).Replace("\r", string.Empty).Split('\n')
            : [];
    }

    private byte[]? ReadBytes(string file)
    {
        try
        {
            return File.ReadAllBytes(file);
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Error($"{Path.GetFileName(file)} can't be read ({e.GetType().Name}).");
            return null;
        }
    }

    #endregion

    #region Writing

    public void WriteApprovals(string text) => UpdateMarks.Put(At("update", "approvals.json"), text, true);

    public void WriteCards(string text)
    {
        // The script only makes the folder with the first update.
        Directory.CreateDirectory(At("data", "updates"));
        UpdateMarks.Put(At(CardsFile), text);
    }

    public void WriteOrder(UpdateOrder order)
    {
        // All of it was checked before. This only makes sure that nothing else can ever get into the file.
        if (order.Version.Number < 1)
            throw new ArgumentException("The order has no version.");
        foreach (var sum in new[] { order.Sha256, order.Config, order.Database })
        {
            if (!ReleaseReader.Sha256().IsMatch(sum))
                throw new ArgumentException("A checksum in the order is wrong.");
        }

        if (order.LimitMb < 0 || order.Copy is { Bytes: <= 0 } or { Seconds: < 0 })
            throw new ArgumentException("A number in the order is wrong.");

        var text = new StringBuilder();
        Add(text, "VERSION", order.Version.ToString());
        Add(text, "SHA256", order.Sha256);
        Add(text, "COPY", order.Copy == null ? "no" : "yes");
        Add(text, "CONFIG", order.Config);
        Add(text, "DATABASE", order.Database);
        Add(text, "LIMIT_MB", Number(order.LimitMb));
        Add(text, "MADE", Number(order.Made.ToUnixTimeSeconds()));
        if (order.Copy is { } copy)
        {
            Add(text, "COPY_MB", Number(copy.Megabytes));
            Add(text, "COPY_SECONDS", Number(copy.Seconds));
        }

        UpdateMarks.Put(Ready, text.ToString());
    }

    public void DeleteOrder()
    {
        // Emptied and flushed first. Otherwise the order could be back after a power cut, although somebody has cancelled it.
        try
        {
            using var stream = new FileStream(Ready, FileMode.Open, FileAccess.Write);
            stream.SetLength(0);
            stream.Flush(true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It is not there, or deleting says what is wrong.
        }

        Delete(Ready);
    }

    public void WriteDatabase(PostgresSettings settings, int postgresMajor)
    {
        // No value is named here, since one of them is the password.
        if (!Host().IsMatch(settings.Host))
            throw new ArgumentException("The address of the database has signs in it that the start script does not take.");
        if (settings.Port is < 1 or > 65535 || postgresMajor is < 1 or > 999)
            throw new ArgumentException("The port or the version of the database is wrong.");
        if (settings.Database == string.Empty || settings.User == string.Empty)
            throw new ArgumentException("The name of the database or of its user is missing.");
        if (settings.SslMode is not (PostgresSettings.Prefer or PostgresSettings.Require or PostgresSettings.VerifyFull))
            throw new ArgumentException("The encryption of the database is not one that the start script knows.");

        // Without a file the game trusts what the system trusts. PostgreSQL's programs only do that when told so, and only from 16 on.
        var certificate = settings.RootCertificate;
        if (settings.SslMode == PostgresSettings.VerifyFull && certificate == null)
        {
            if (postgresMajor < 16)
                throw new ArgumentException("With \"verify-full\" and a PostgreSQL older than 16, a copy needs database.graveshift_ssl_root_certificate.");
            certificate = "system";
        }

        var text = new StringBuilder();
        Add(text, "HOST", settings.Host);
        Add(text, "PORT", Number(settings.Port));
        Add(text, "NAME", settings.Database);
        Add(text, "USER", settings.User);
        Add(text, "PASSWORD", settings.Password);
        Add(text, "MAJOR", Number(postgresMajor));
        Add(text, "SSLMODE", settings.SslMode);
        if (certificate != null)
            Add(text, "SSLROOTCERT", certificate);
        UpdateMarks.Put(Database, text.ToString(), true);
    }

    public void DeleteDatabase() => Delete(Database);

    public void WriteWebhook(WebhookAddress? address)
    {
        var file = At("update", "webhook");
        if (address == null)
            Delete(file);
        else
            UpdateMarks.Put(file, $"{address.Secret}\n", true);
    }

    public void WriteSettings(ulong? pingRole, int copyDays)
    {
        if (copyDays is < 0 or > 9999)
            throw new ArgumentOutOfRangeException(nameof(copyDays));

        var text = new StringBuilder();
        // The script would not take any other number either.
        if (pingRole?.ToString(CultureInfo.InvariantCulture) is { } role && Role().IsMatch(role))
            Add(text, "PING", role);
        Add(text, "COPY_DAYS", Number(copyDays));
        UpdateMarks.Put(At("update", "settings"), text.ToString(), true);
    }

    private static void Add(StringBuilder text, string key, string value)
    {
        // Each of these signs would end the line for the script, or get lost there.
        if (value.IndexOfAny(['\n', '\r', '\0']) >= 0)
            throw new ArgumentException($"{key} has a sign in it that the start script can't read.");

        text.Append(key).Append('=').Append(value).Append('\n');
    }

    private static string Number(long number) => number.ToString(CultureInfo.InvariantCulture);

    private static void Delete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (DirectoryNotFoundException)
        {
            // Then the file is not there either.
        }
    }

    #endregion

    #region Programs

    public async Task<string?> GetConfigSum(CancellationToken cancel = default)
    {
        var (code, text) = await Run("start.sh database-sum", ShortLimit, cancel, "bash", Script, "database-sum");
        if (code == 0 && text.EndsWith('\n') && ReleaseReader.Sha256().IsMatch(text[..^1]))
            return text[..^1];

        Failed("start.sh database-sum", code);
        return null;
    }

    public async Task<FetchResult> Fetch(FetchRequest request, CancellationToken cancel = default)
    {
        var release = request.Release;
        // In a session of its own, so that Stop does not reach it in the middle of a file. start.sh ends what is left of it.
        string[] command =
        [
            "setsid", "--wait", "nice", "-n", "19", "bash", Path.Combine(_program, "fetch-update.sh"),
            release.Version.ToString(),
            release.Address,
            Number(release.Size),
            release.Sha256,
            Number(release.UnpackedSize),
            Number(request.CopyMb),
            Number(request.LimitMb),
            Number(Math.Max(0, request.KbPerSecond)),
            .. request.Keep.Select(version => version.ToString()),
        ];
        var (code, _) = await Run("fetch-update.sh", FetchLimit, cancel, command);
        var result = code is >= 0 and < (int) FetchResult.Ended && Enum.IsDefined((FetchResult) code) ? (FetchResult) code : FetchResult.Ended;

        // The same question that start.sh asks before it installs it.
        if (result == FetchResult.Ready && string.Concat(Lines(At("versions", release.Version.ToString(), ".verified"))) != release.Sha256)
            result = FetchResult.Ended;

        if (result == FetchResult.Ended)
            Failed("fetch-update.sh", code);
        return result;
    }

    public async Task<bool> CancelFetch(UpdateVersion version)
    {
        var (code, _) = await Run("start.sh cancel", ShortLimit, CancellationToken.None, "bash", Script, "cancel", version.ToString());
        if (code == 0)
            return true;

        Failed("start.sh cancel", code);
        return false;
    }

    public async Task<CopySize?> TryCopy(CancellationToken cancel = default)
    {
        // Not in a session of its own: unlike a download, start.sh would not find it after Stop.
        var (code, text) = await Run("start.sh try-copy", CopyLimit, cancel, "nice", "-n", "19", "bash", Script, "try-copy");
        if (code == 0
            && Copied().Match(text) is { Success: true } match
            && long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) is > 0 and var bytes)
            return new CopySize(bytes, int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));

        Failed("start.sh try-copy", code);
        return null;
    }

    public async Task<DiskSpace?> MeasureSpace(CancellationToken cancel = default)
    {
        // The same two questions as in the scripts. "du" also complains about files that vanish while it counts, so its code says nothing.
        var (usedCode, usedText) = await Run("du", ShortLimit, cancel, "nice", "-n", "19", "du", "-sm", "--apparent-size", ".");
        var (freeCode, freeText) = await Run("df", ShortLimit, cancel, "df", "--output=avail", "-m", ".");
        if (usedCode != null
            && freeCode == 0
            && Used().Match(usedText) is { Success: true } used
            && Free().Match(freeText) is { Success: true } free)
            return new DiskSpace(
                long.Parse(used.Groups[1].Value, CultureInfo.InvariantCulture),
                long.Parse(free.Groups[1].Value, CultureInfo.InvariantCulture));

        _log.Error($"The space on the disk can't be measured (du: {usedCode}, df: {freeCode}).");
        return null;
    }

    private void Failed(string what, int? code)
    {
        // Without a code it was logged already.
        if (code != null)
            _log.Error($"{what} did not work (code {code}).");
    }

    /// <summary>
    /// Runs a program in the folder of the server to its end, without a shell in between.
    /// </summary>
    /// <param name="what">For the log.</param>
    /// <returns>Its code and the beginning of what it has said. No code if it could not be started or took too long.</returns>
    /// <exception cref="OperationCanceledException">Cancelled, or Stop was pressed. Then nothing that it said counts.</exception>
    private Task<(int? Code, string Text)> Run(string what, TimeSpan limit, CancellationToken cancel, params string[] command)
    {
        // "env" only looks where programs are. .NET itself would also look in the folder of the server.
        var start = new ProcessStartInfo("/usr/bin/env", command)
        {
            WorkingDirectory = _marks.Home,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.Environment[UpdateMarks.HomeVariable] = _marks.Home;
        return Task.Run(async () =>
        {
            _stop.ThrowIfCancellationRequested();
            var result = await Run(what, start, limit, cancel);
            if (result.Code != 0)
                await Task.Delay(StopDelay, _stop);
            _stop.ThrowIfCancellationRequested();
            return result;
        }, cancel);
    }

    private async Task<(int? Code, string Text)> Run(string what, ProcessStartInfo start, TimeSpan limit, CancellationToken cancel)
    {
        Process process;
        try
        {
            process = Process.Start(start)!;
        }
        catch (Win32Exception e)
        {
            _log.Error($"{what} can't be started (error {e.NativeErrorCode}).");
            return (null, string.Empty);
        }

        using (process)
        {
            using var end = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            end.CancelAfter(limit);
            // Both are read to the end, or the program would wait for ever.
            var output = Read(process.StandardOutput.BaseStream);
            var errors = Read(process.StandardError.BaseStream);
            try
            {
                process.StandardInput.Close();
                await process.WaitForExitAsync(end.Token);
                await Task.WhenAll(output, errors).WaitAsync(end.Token);
                return (process.ExitCode, await output);
            }
            catch (OperationCanceledException)
            {
                await Kill(what, process);
                cancel.ThrowIfCancellationRequested();
                _log.Error($"{what} took too long and was ended.");
                return (null, string.Empty);
            }
        }
    }

    private async Task Kill(string what, Process process)
    {
        try
        {
            // With all that it has started, such as curl or pg_dump.
            process.Kill(true);
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException or TimeoutException)
        {
            _log.Error($"{what} could not be ended ({e.GetType().Name}).");
        }
    }

    /// <summary>
    /// Reads all, but only keeps the beginning.
    /// </summary>
    private static async Task<string> Read(Stream stream)
    {
        var kept = new StringBuilder();
        var buffer = new byte[4096];
        try
        {
            int length;
            while ((length = await stream.ReadAsync(buffer)) > 0)
            {
                if (kept.Length < 1000)
                    kept.Append(Encoding.Latin1.GetString(buffer, 0, length));
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException)
        {
            // It was closed because the program was ended.
        }

        return kept.ToString();
    }

    #endregion
}
