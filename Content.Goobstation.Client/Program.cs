// SPDX-License-Identifier: MPL-2.0

using Robust.Client;

namespace Content.Goobstation.Client;

internal sealed class Program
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
