// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Text;
using Content.Goobstation.Common._GraveShift.Updates;
using Content.Shared.CCVar;
using Npgsql;
using Robust.Shared.Configuration;

namespace Content.Server._GraveShift.Database;

/// <summary>
/// How the game reaches PostgreSQL, as it was set when the server started. The copy before an update has to use the same: a setting that was
/// changed while the server runs could send the password somewhere else.
/// </summary>
/// <param name="SslMode"><see cref="Prefer"/>, <see cref="Require"/> or <see cref="VerifyFull"/>.</param>
/// <param name="RootCertificate">Full path of a file. Null if none is set, or if the mode does not look at certificates.</param>
public sealed record PostgresSettings(
    string Host,
    int Port,
    string Database,
    string User,
    string Password,
    string SslMode,
    string? RootCertificate)
{
    // Both Npgsql and PostgreSQL's own programs mean the same by these words.
    public const string Prefer = "prefer";
    public const string Require = "require";
    public const string VerifyFull = "verify-full";

    /// <exception cref="InvalidDataException">
    /// The mode is not known. Going on without the encryption that somebody wanted would be worse than not starting.
    /// </exception>
    public static PostgresSettings Read(IConfigurationManager cfg)
    {
        var mode = cfg.GetCVar(UpdateCVars.DatabaseSslMode).Trim().ToLowerInvariant();
        if (mode is not (Prefer or Require or VerifyFull))
            throw new InvalidDataException($"The setting {UpdateCVars.DatabaseSslMode.Name} must be \"{Prefer}\", \"{Require}\" or \"{VerifyFull}\".");

        var certificate = cfg.GetCVar(UpdateCVars.DatabaseSslRootCertificate).Trim();
        return new PostgresSettings(
            cfg.GetCVar(CCVars.DatabasePgHost),
            cfg.GetCVar(CCVars.DatabasePgPort),
            cfg.GetCVar(CCVars.DatabasePgDatabase),
            cfg.GetCVar(CCVars.DatabasePgUsername),
            cfg.GetCVar(CCVars.DatabasePgPassword),
            mode,
            mode == VerifyFull && certificate != string.Empty ? Path.GetFullPath(certificate) : null);
    }

    /// <summary>
    /// Adds the encryption to the game's own connection. With <see cref="Prefer"/>, the default, it stays letter by letter as it was.
    /// </summary>
    public string Encrypt(string connectionString)
    {
        if (SslMode == Prefer)
            return connectionString;

        return new NpgsqlConnectionStringBuilder(connectionString)
        {
            SslMode = SslMode == VerifyFull ? Npgsql.SslMode.VerifyFull : Npgsql.SslMode.Require,
            RootCertificate = RootCertificate,
        }.ConnectionString;
    }

    // The password must not get into a log by accident, and the name of the user neither.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append($"{Host}:{Port}/{Database}, {SslMode}");
        return true;
    }
}
