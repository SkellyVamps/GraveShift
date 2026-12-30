// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Administration;
using Content.Shared.Administration;
using Content.Shared.DeviceConfigurator.Systems;
using Robust.Shared.Console;

namespace Content.Goobstation.Server.DeviceNetwork;

/// <summary>
///     Command for synchronizing DeviceList and DeviceNetwork
/// </summary>

[AdminCommand(AdminFlags.Mapping)]
public sealed partial class DeviceListSyncCommand : LocalizedCommands
{
    [Dependency] private IEntityManager _entityManager = default!;
    public override string Command => "synchronizedevicelists";

    public override async void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length > 0)
        {
            shell.WriteError("This command takes no arguments!");
            return;
       }

        // device <-> list bookkeeping lives on LinkedDeviceNetworkComponent since the device network refactor
        var updatedDevices = _entityManager.System<DeviceListSystem>().SynchronizeDeviceLists();

        shell.WriteLine($"Successfully synchronized {updatedDevices} devices.");
    }
}
