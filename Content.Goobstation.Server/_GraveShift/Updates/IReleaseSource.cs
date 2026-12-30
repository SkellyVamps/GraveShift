// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Threading;
using System.Threading.Tasks;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// Where the releases come from. The real one, <see cref="GitHubReleases"/>, is the only place that talks to GitHub. Tests have one of their own.
/// </summary>
/// <remarks>
/// Nothing that comes from here is believed. A release only counts after <see cref="SignedRelease.Open"/>, which the caller does.
/// All failures are a <see cref="ReleaseSourceException"/>. The methods can end on any thread.
/// </remarks>
public interface IReleaseSource
{
    /// <summary>
    /// The newest releases that could be ours, newest first: published, no prerelease, a right tag, and all three files of
    /// <see cref="SignedRelease"/> completely uploaded. Older ones than the running version are in it too.
    /// </summary>
    Task<IReadOnlyList<UpdateVersion>> List(CancellationToken cancel = default);

    /// <summary>
    /// Downloads the two small files of a release, byte by byte as they are there. At most 1 MB.
    /// </summary>
    Task<ReleaseFiles> Read(UpdateVersion version, CancellationToken cancel = default);
}

/// <param name="Info">graveshift-update.json</param>
/// <param name="Signature">graveshift-update.json.sig</param>
public sealed record ReleaseFiles(byte[] Info, byte[] Signature);

public enum ReleaseSourceError : byte
{
    /// <summary>No answer, or an error of the server. Try again later.</summary>
    Unreachable,

    /// <summary>Too many requests. Nothing is asked before <see cref="ReleaseSourceException.RetryAt"/>.</summary>
    RateLimited,

    /// <summary>The release or one of its files is not there (any more).</summary>
    Gone,

    /// <summary>The answer is too long or can't be read.</summary>
    Unreadable,
}

/// <param name="retryAt">When it may be asked again, if GitHub has said so.</param>
public sealed class ReleaseSourceException(ReleaseSourceError error, DateTimeOffset? retryAt = null, Exception? inner = null)
    : Exception($"GitHub does not give what the server needs: {error}.", inner)
{
    public ReleaseSourceError Error { get; } = error;

    public DateTimeOffset? RetryAt { get; } = retryAt;
}
