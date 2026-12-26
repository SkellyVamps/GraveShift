// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.DeviceLinking.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.DeviceLinking.Systems;

// Goobstation / Einstein Engines additions to the device link API, ported onto the predicted shared system.
public sealed partial class DeviceLinkSystem
{
    /// <summary>
    /// Goobstation - Removes a port from a source.
    /// </summary>
    public void RemoveSourcePort(EntityUid uid, ProtoId<SourcePortPrototype> port)
    {
        if (!_deviceLinkSourceQuery.TryComp(uid, out var comp))
            return;

        comp.Ports.Remove(port);
        if (comp.Ports.Count == 0)
            RemCompDeferred<DeviceLinkSourceComponent>(uid);
        else
            Dirty(uid, comp);
    }

    /// <summary>
    /// Goobstation - Removes a port from a sink.
    /// </summary>
    public void RemoveSinkPort(EntityUid uid, ProtoId<SinkPortPrototype> port)
    {
        if (!_deviceLinkSinkQuery.TryComp(uid, out var comp))
            return;

        comp.Ports.Remove(port);
        if (comp.Ports.Count == 0)
            RemCompDeferred<DeviceLinkSinkComponent>(uid);
        else
            DirtyField(uid, comp, nameof(DeviceLinkSinkComponent.Ports));
    }

    /// <summary>
    /// Einstein Engines: Removes every link from the given source
    /// </summary>
    public void RemoveAllFromSource(Entity<DeviceLinkSourceComponent?> source, Predicate<EntityUid>? filter = null)
    {
        if (!_deviceLinkSourceQuery.Resolve(source.Owner, ref source.Comp))
            return;

        // copy the keys, removing a link mutates LinkedPorts
        foreach (var sinkUid in new List<EntityUid>(source.Comp.LinkedPorts.Keys))
        {
            if (filter == null || filter.Invoke(sinkUid))
                RemoveSinkFromSource(source, sinkUid);
        }
    }
}
