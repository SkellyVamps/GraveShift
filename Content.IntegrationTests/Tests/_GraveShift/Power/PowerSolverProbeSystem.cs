// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Reflection;
using Content.Server.Power.EntitySystems;
using Content.Server.Power.Pow3r;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Power;

/// <summary>
/// Watches the power solver's input for a test. The solver indexes its storages by the ids listed in each
/// network, so the id of a freed battery, load or supply makes it throw in the middle of a server tick. While a
/// test has it switched on, the probe looks at the networks at the moment the solver is about to run (the id of
/// a device deleted since the last tick may still be listed before that), records every id that does not
/// resolve and takes it out, so that the test can carry on and report all cases instead of dying with the server
/// on the first one.
/// </summary>
public sealed partial class PowerSolverProbeSystem : EntitySystem
{
    private PowerState? _state;

    /// <summary>
    /// Put in front of every recorded problem, to tell what the test was doing.
    /// </summary>
    public string Label = string.Empty;

    public readonly List<string> Problems = new();

    public override void Initialize()
    {
        // Raised by the power system after it has reconnected its networks and right before the solver runs.
        SubscribeLocalEvent<NetworkBatteryPreSync>(OnPreSync);
    }

    public void Begin()
    {
        Problems.Clear();
        Label = string.Empty;
        _state = (PowerState) typeof(PowerNetSystem)
            .GetField("_powerState", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(EntityManager.System<PowerNetSystem>())!;
    }

    public void End()
    {
        _state = null;
    }

    private void OnPreSync(NetworkBatteryPreSync ev)
    {
        if (_state == null)
            return;

        foreach (var net in _state.Networks.Values)
        {
            Check(net, net.BatterySupplies, _state.Batteries, "battery", nameof(net.BatterySupplies));
            Check(net, net.BatteryLoads, _state.Batteries, "battery", nameof(net.BatteryLoads));
            Check(net, net.Loads, _state.Loads, "load", nameof(net.Loads));
            Check(net, net.Supplies, _state.Supplies, "supply", nameof(net.Supplies));
        }
    }

    private void Check<T>(
        PowerState.Network net,
        List<PowerState.NodeId> ids,
        PowerState.GenIdStorage<T> storage,
        string kind,
        string list)
    {
        for (var i = ids.Count - 1; i >= 0; i--)
        {
            if (Resolves(storage, ids[i]))
                continue;

            Problems.Add($"[{Label}] the solver was given network {net.Id} with the freed {kind} {ids[i]} in {list}");
            ids.RemoveAt(i);
        }
    }

    private static bool Resolves<T>(PowerState.GenIdStorage<T> storage, PowerState.NodeId id)
    {
        try
        {
            _ = storage[id];
            return true;
        }
        catch (Exception e) when (e is KeyNotFoundException or IndexOutOfRangeException)
        {
            return false;
        }
    }
}
