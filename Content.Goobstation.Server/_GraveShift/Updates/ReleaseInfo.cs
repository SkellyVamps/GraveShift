// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Content.Goobstation.Server._GraveShift.Discord.Core;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// A step (migration) that a release makes in a PostgreSQL database.
/// </summary>
/// <param name="Checksum">The first 16 digits of the SHA-256 of its source file, with line feeds only.</param>
public sealed record ReleaseMigration(string Id, string Checksum);

/// <summary>
/// One line of the changelog.
/// </summary>
/// <param name="Type">"Add", "Remove", "Tweak" or "Fix". Others are possible.</param>
/// <param name="Message">On one line. For Discord it still has to go through <see cref="ClerkText.ToDiscord"/>.</param>
public sealed record ReleaseChange(string Type, string Message);

/// <summary>
/// An entry of Resources/Changelog/GraveShift.yml.
/// </summary>
/// <param name="Id">Rises with each entry. What is new are those with a higher number than the last one of the running version.</param>
public sealed record ReleaseChangelogEntry(int Id, string Author, IReadOnlyList<ReleaseChange> Changes);

/// <summary>
/// What a version says about itself: release-info.json in the server zip, and most of graveshift-update.json. The format is described in
/// Tools/_GraveShift/make_release_info.py.
/// </summary>
public sealed record ReleaseInfo
{
    public required UpdateVersion Version { get; init; }

    /// <summary>
    /// 40 digits. Links to changes on GitHub use this, never the tag, which can be on another commit.
    /// </summary>
    public required string Commit { get; init; }

    public required string Branch { get; init; }

    /// <summary>
    /// For which major versions of PostgreSQL the programs for the copy are in it.
    /// </summary>
    public required IReadOnlyList<int> Postgres { get; init; }

    /// <summary>
    /// All steps for PostgreSQL that the version knows, in order.
    /// </summary>
    public required IReadOnlyList<ReleaseMigration> Migrations { get; init; }

    /// <summary>
    /// The last 60 entries, oldest first.
    /// </summary>
    public required IReadOnlyList<ReleaseChangelogEntry> Changelog { get; init; }

    /// <summary>
    /// Reads release-info.json of the version in use, which is as trusted as the program itself.
    /// </summary>
    /// <exception cref="FormatException">It is not such a file.</exception>
    public static ReleaseInfo Read(ReadOnlyMemory<byte> json) => ReleaseReader.ReadInfo(json);
}

/// <summary>
/// Reads the two files. Everything is checked against a strict pattern, and texts are cut to a fixed length. Names that are not known are
/// ignored, so that later versions can add some.
/// </summary>
internal static partial class ReleaseReader
{
    private const int MaxMigrations = 2000;
    private const int MaxEntries = 60;
    private const int MaxChanges = 50;

    // What fetch-update.sh takes as a number of bytes.
    private const long MaxBytes = 999_999_999_999;

    [GeneratedRegex(@"\A[0-9a-f]{40}\z")]
    private static partial Regex Commit();

    [GeneratedRegex(@"\A[0-9a-f]{64}\z")]
    internal static partial Regex Sha256();

    [GeneratedRegex(@"\A[0-9]{14}_[A-Za-z0-9_-]{1,200}\z")]
    private static partial Regex MigrationId();

    [GeneratedRegex(@"\A[0-9a-f]{16}\z")]
    private static partial Regex MigrationChecksum();

    public static ReleaseInfo ReadInfo(ReadOnlyMemory<byte> json) => Parse(json, ReadInfo);

    /// <summary>
    /// The four names that only graveshift-update.json has.
    /// </summary>
    public static (ReleaseInfo Info, string Repository, long Size, string Sha256, long UnpackedSize) ReadUpdate(ReadOnlyMemory<byte> json)
    {
        return Parse(json, root => (
            ReadInfo(root),
            Text(root, "repository"),
            Number(root, "size", 1, MaxBytes),
            Text(root, "sha256", Sha256()),
            Number(root, "unpacked_size", 1, MaxBytes)));
    }

    private static T Parse<T>(ReadOnlyMemory<byte> json, Func<JsonElement, T> read)
    {
        try
        {
            // The same name twice could be read in another way by egg-install.sh.
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 16 });
            return read(document.RootElement);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new FormatException("The information about the release cannot be read.", e);
        }
    }

    private static ReleaseInfo ReadInfo(JsonElement root)
    {
        if (Number(root, "format", 0, int.MaxValue) != 1)
            throw new FormatException("The information about the release has a format that this version does not know.");

        var name = Text(root, "version");
        if (!UpdateVersion.TryParse(name, out var version) || Number(root, "number", 1, int.MaxValue) != version.Number)
            throw new FormatException("The information about the release has a wrong version.");

        var migrations = Items(root, "migrations", MaxMigrations)
            .Select(step => new ReleaseMigration(Text(step, "id", MigrationId()), Text(step, "checksum", MigrationChecksum())))
            .ToList();
        if (migrations.Count == 0 || migrations.DistinctBy(m => m.Id, StringComparer.OrdinalIgnoreCase).Count() != migrations.Count)
            throw new FormatException("The information about the release has no database steps, or one of them twice.");

        return new ReleaseInfo
        {
            Version = version,
            Commit = Text(root, "commit", Commit()),
            Branch = Line(root, "branch", 100),
            Postgres = Items(root, "postgres", 50).Select(major => (int) Number(major, 1, 999)).ToList(),
            Migrations = migrations,
            Changelog = Items(root, "changelog", MaxEntries).Select(ReadEntry).ToList(),
        };
    }

    private static ReleaseChangelogEntry ReadEntry(JsonElement entry)
    {
        return new ReleaseChangelogEntry(
            (int) Number(entry, "id", 0, int.MaxValue),
            Line(entry, "author", 100),
            Items(entry, "changes", MaxChanges).Select(change => new ReleaseChange(Line(change, "type", 20), Line(change, "message", 500))).ToList());
    }

    private static IEnumerable<JsonElement> Items(JsonElement parent, string name, int max)
    {
        var list = parent.GetProperty(name);
        return list.GetArrayLength() <= max
            ? list.EnumerateArray()
            : throw new FormatException($"The information about the release has too many {name}.");
    }

    private static long Number(JsonElement parent, string name, long min, long max) => Number(parent.GetProperty(name), min, max);

    private static long Number(JsonElement value, long min, long max)
    {
        return value.TryGetInt64(out var number) && number >= min && number <= max
            ? number
            : throw new FormatException("The information about the release has a wrong number.");
    }

    private static string Text(JsonElement parent, string name)
    {
        return parent.GetProperty(name).GetString() ?? throw new FormatException($"The information about the release has no {name}.");
    }

    private static string Text(JsonElement parent, string name, Regex pattern)
    {
        var text = Text(parent, name);
        return pattern.IsMatch(text) ? text : throw new FormatException($"The information about the release has a wrong {name}.");
    }

    /// <summary>
    /// Free text: one line, no control characters, not longer than this.
    /// </summary>
    private static string Line(JsonElement parent, string name, int max)
    {
        var text = ClerkText.OneLine(Text(parent, name));
        if (text.Length <= max)
            return text;

        return text[..(char.IsHighSurrogate(text[max - 2]) ? max - 2 : max - 1)] + "…";
    }
}
