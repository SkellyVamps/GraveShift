// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.DeviceConfigurator.Components;

namespace Content.Shared.DeviceConfigurator.Systems;

public sealed partial class DeviceListSystem
{
    /// <summary>
    /// Goobstation - sync device lists.
    /// Makes sure every device saved on a <see cref="DeviceListComponent"/> points back at that list.
    /// Used by the synchronizedevicelists mapping command.
    /// </summary>
    /// <returns>The number of devices that had to be fixed.</returns>
    public int SynchronizeDeviceLists()
    {
        var updatedDevices = 0;
        var query = AllEntityQuery<DeviceListComponent>();
        while (query.MoveNext(out var listEnt, out var listComp))
        {
            foreach (var device in listComp.Devices)
            {
                if (!_deviceNetworkQuery.HasComp(device))
                    continue;

                var linked = EnsureComp<LinkedDeviceNetworkComponent>(device);
                if (!linked.DeviceLists.Add(listEnt))
                    continue;

                DirtyField(device, linked, nameof(LinkedDeviceNetworkComponent.DeviceLists));
                updatedDevices++;
            }
        }

        return updatedDevices;
    }
}
