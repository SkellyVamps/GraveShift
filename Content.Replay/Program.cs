// SPDX-License-Identifier: MIT

using Robust.Client;

namespace Content.Replay;

internal static class Program
{
    public static void Main(string[] args)
    {
        ContentStart.StartLibrary(args, new GameControllerOptions()
        {
#if FULL_RELEASE
            Sandboxing = true,
#else
            Sandboxing = false, // GraveShift: see Content.Client/Program.cs, a sandboxed start from disk loads every type twice.
#endif
            ContentModulePrefix = "Content.",
            ContentBuildDirectory = "Content.Replay",
            DefaultWindowTitle = "SS14 Replay",
            UserDataDirectoryName = "Space Station 14",
            ConfigFileName = "replay.toml"
        });
    }
}
