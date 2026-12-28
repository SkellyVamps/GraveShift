// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client;

namespace Content.Client
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
#if FULL_RELEASE
            ContentStart.Start(args);
#else
            // GraveShift: since RobustToolbox 300 a sandboxed client loads our assemblies from memory. Started from here they are on disk as well,
            // so every type would exist twice and the start fails. SandboxTest checks the sandbox, and the launcher always uses it.
            ContentStart.StartLibrary(args, new GameControllerOptions { Sandboxing = false });
#endif
        }
    }
}
