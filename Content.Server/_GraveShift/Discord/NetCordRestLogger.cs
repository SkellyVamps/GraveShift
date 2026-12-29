// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text.RegularExpressions;
using NetCord.Logging;
using LogLevel = NetCord.Logging.LogLevel;
using RobustLogLevel = Robust.Shared.Log.LogLevel;

namespace Content.Server._GraveShift.Discord;

/// <summary>
/// Logs warnings and errors about requests to Discord. The library also logs the address of every request, and for answers to commands
/// and buttons that address holds a key with which anybody could answer in the name of the bot. So those lines are left out, and the
/// key is cut out of the rest.
/// </summary>
internal sealed partial class NetCordRestLogger(ISawmill sawmill) : IRestLogger
{
    [GeneratedRegex(@"(interactions|webhooks)/([^/\s]+)/[^/\s']+")]
    private static partial Regex Key();

    public static string Clean(string text) => Key().Replace(text, "$1/$2/...");

    public void Log<TState>(LogLevel logLevel, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (logLevel is not (LogLevel.Warning or LogLevel.Error or LogLevel.Critical))
            return;

        // The library has already put the exception into the text where it matters.
        sawmill.Log(logLevel == LogLevel.Warning ? RobustLogLevel.Warning : RobustLogLevel.Error, Clean(formatter(state, exception)));
    }
}
