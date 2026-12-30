// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// The public keys with which our releases are checked. One, or two while the key is being changed. None as long as releases are not signed.
/// </summary>
public sealed partial class ReleaseKeys
{
    private const string Resource = "GraveShift.release-key.pub";

    // P-256, also called prime256v1.
    private const string Curve = "1.2.840.10045.3.1.7";

    [GeneratedRegex(@"-----BEGIN PUBLIC KEY-----\n[A-Za-z0-9+/=\n]+\n-----END PUBLIC KEY-----")]
    private static partial Regex Pem();

    private readonly List<string> _keys;

    /// <param name="text">The keys as in release-key.pub. Anything that is not a key is an error, never "no key".</param>
    /// <exception cref="FormatException"/>
    public ReleaseKeys(string text)
    {
        text = text.Replace("\r\n", "\n").Trim();
        _keys = Pem().Matches(text).Select(match => match.Value).ToList();
        if (string.Join('\n', _keys) != text || _keys.Count > 2)
            throw new FormatException("The file with the public keys must be empty or have one or two keys in it, and nothing else.");

        foreach (var key in _keys)
        {
            using var opened = Open(key);
        }
    }

    /// <summary>
    /// Those that were compiled into this version, Tools/_GraveShift/pelican/release-key.pub.
    /// </summary>
    /// <exception cref="FormatException"/>
    public static ReleaseKeys BuiltIn()
    {
        using var stream = typeof(ReleaseKeys).Assembly.GetManifestResourceStream(Resource) ??
            throw new FormatException("The public keys are missing in this build.");
        using var reader = new StreamReader(stream);
        return new ReleaseKeys(reader.ReadToEnd());
    }

    public bool IsEmpty => _keys.Count == 0;

    /// <summary>
    /// Whether one of our keys has signed exactly these bytes.
    /// </summary>
    public bool HaveSigned(ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature)
    {
        foreach (var text in _keys)
        {
            using var key = Open(text);
            // The format that openssl writes. Without naming it, every good signature counts as wrong.
            if (key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence))
                return true;
        }

        return false;
    }

    private static ECDsa Open(string text)
    {
        var key = ECDsa.Create();
        try
        {
            key.ImportFromPem(text);
            if (key.ExportParameters(false).Curve.Oid.Value == Curve)
                return key;
        }
        catch (Exception e) when (e is CryptographicException or ArgumentException)
        {
            key.Dispose();
            throw new FormatException("A public key is broken.", e);
        }

        key.Dispose();
        throw new FormatException("A public key is not of the right kind (ECDSA P-256).");
    }
}

/// <summary>
/// Why a release is not accepted.
/// </summary>
public enum ReleaseProblem : byte
{
    /// <summary>This version has no key in it, so it can't check any release.</summary>
    NoKey,

    /// <summary>The signature is not from us. Somebody has exchanged a file, or the key was changed.</summary>
    WrongSignature,

    /// <summary>It is signed, but something in it is not as it must be.</summary>
    Unreadable,

    /// <summary>It is signed, but belongs to another release.</summary>
    OtherVersion,

    /// <summary>It is signed, but belongs to another repository.</summary>
    OtherRepository,
}

public sealed class ReleaseRejectedException(ReleaseProblem problem, Exception? inner = null)
    : Exception($"The release is not accepted: {problem}.", inner)
{
    public ReleaseProblem Problem { get; } = problem;
}

/// <summary>
/// A release whose signature, tag and repository are right. There is no other way to get one than <see cref="Open"/>, so whatever wants one
/// can't be given a release that nobody has checked.
/// </summary>
public sealed class SignedRelease
{
    /// <summary>
    /// The only repository from which this server takes updates.
    /// </summary>
    public const string Repository = "SkellyVamps/GraveShift";

    public const string ZipFile = "SS14.Server_linux-x64.zip";
    public const string InfoFile = "graveshift-update.json";
    public const string SignatureFile = "graveshift-update.json.sig";

    public ReleaseInfo Info { get; }

    /// <summary>
    /// Of the server zip, in bytes.
    /// </summary>
    public long Size { get; }

    /// <summary>
    /// Of the server zip, 64 small hex digits. An approval counts for exactly this file.
    /// </summary>
    public string Sha256 { get; }

    /// <summary>
    /// Of everything in the server zip, in bytes.
    /// </summary>
    public long UnpackedSize { get; }

    public UpdateVersion Version => Info.Version;

    /// <summary>
    /// Where the server zip is.
    /// </summary>
    public string Address => AddressOf(Version, ZipFile);

    private SignedRelease(ReleaseInfo info, long size, string sha256, long unpackedSize)
    {
        Info = info;
        Size = size;
        Sha256 = sha256;
        UnpackedSize = unpackedSize;
    }

    /// <summary>
    /// The address of a file of a release. It is always made here and never taken from an answer of GitHub.
    /// </summary>
    /// <param name="file">One of the three constants.</param>
    public static string AddressOf(UpdateVersion version, string file)
    {
        return $"https://github.com/{Repository}/releases/download/{version}/{file}";
    }

    /// <summary>
    /// Checks the signature over the bytes as they were downloaded, and only then reads them.
    /// </summary>
    /// <param name="version">The tag of the release from which the files come.</param>
    /// <exception cref="ReleaseRejectedException"/>
    public static SignedRelease Open(UpdateVersion version, byte[] info, byte[] signature, ReleaseKeys keys)
    {
        if (keys.IsEmpty)
            throw new ReleaseRejectedException(ReleaseProblem.NoKey);

        if (!keys.HaveSigned(info, signature))
            throw new ReleaseRejectedException(ReleaseProblem.WrongSignature);

        try
        {
            var read = ReleaseReader.ReadUpdate(info);
            if (read.Info.Version != version)
                throw new ReleaseRejectedException(ReleaseProblem.OtherVersion);

            if (read.Repository != Repository)
                throw new ReleaseRejectedException(ReleaseProblem.OtherRepository);

            return new SignedRelease(read.Info, read.Size, read.Sha256, read.UnpackedSize);
        }
        catch (FormatException e)
        {
            throw new ReleaseRejectedException(ReleaseProblem.Unreadable, e);
        }
    }
}
