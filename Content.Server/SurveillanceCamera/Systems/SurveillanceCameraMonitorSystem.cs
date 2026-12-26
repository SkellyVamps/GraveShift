// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.SurveillanceCamera.Components;
using Content.Shared.DeviceNetwork;
using Content.Shared.DeviceNetwork.Events;
using Content.Shared.DeviceNetwork.Systems;
using Content.Shared.Power;
using Content.Shared.SurveillanceCamera;
using Robust.Shared.Prototypes;

// Goobstation
using Content.Goobstation.Common.SurveillanceCamera;
using Content.Shared.UserInterface;
using Robust.Server.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Player;
using System.Runtime.InteropServices;

namespace Content.Server.SurveillanceCamera;

public sealed partial class SurveillanceCameraMonitorSystem : EntitySystem
{
    [Dependency] private SurveillanceCameraSystem _surveillanceCameras = default!;
    [Dependency] private SharedUserInterfaceSystem _userInterface = default!;
    [Dependency] private DeviceNetworkSystem _deviceNetworkSystem = default!;
    [Dependency] private DeviceNetworkRouterSystem _deviceNetworkRouter = default!;
    [Dependency] private MetaDataSystem _meta = default!;

    // Goobstation
    [Dependency] private PvsOverrideSystem _pvsOverrideSystem = default!;
    [Dependency] private EntityManager _entityManager = default!;

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<SurveillanceCameraMonitorComponent>(SurveillanceCameraMonitorUiKey.Key, subs =>
        {
            subs.Event<SurveillanceCameraRefreshCamerasMessage>(OnRefreshCamerasMessage);
            subs.Event<SurveillanceCameraRefreshSubnetsMessage>(OnRefreshSubnetsMessage);
            subs.Event<SurveillanceCameraDisconnectMessage>(OnDisconnectMessage);
            subs.Event<SurveillanceCameraMonitorSwitchMessage>(OnSwitchMessage);
            subs.Event<BoundUIClosedEvent>(OnBoundUiClose);
            subs.Event<BoundUIOpenedEvent>(OnBoundUiOpen);
        });
    }

    private const float MaxHeartbeatTime = 3f; // Goobstation
    private const float HeartbeatDelay = 1f; // Goobstation

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<ActiveSurveillanceCameraMonitorComponent, SurveillanceCameraMonitorComponent>();
        while (query.MoveNext(out var uid, out _, out var monitor))
        {
            /*if (Paused(uid))
            {
                continue;
            } Goobstation remove */
            monitor.LastHeartbeatSent += frameTime;
            SendHeartbeat(uid, monitor.ActiveCameraAddress, monitor); // Goobstation
            monitor.LastHeartbeat += frameTime;

            if (monitor.LastHeartbeat > MaxHeartbeatTime) // Goobstation
            {
                DisconnectCamera(uid, true, monitor);
                RemComp<ActiveSurveillanceCameraMonitorComponent>(uid);
                monitor.LastHeartbeatSent = 0f; // Goobstation
                monitor.LastHeartbeat = 0f; // Goobstation
                RefreshCameras(uid, monitor); // Goobstation
            }
        }
        // Goobstation start
        var queryTwo = EntityQueryEnumerator<ReconnectingSurveillanceCameraMonitorComponent, SurveillanceCameraMonitorComponent>();
        while (queryTwo.MoveNext(out var uid, out var reconnectingComponent, out var monitor))
        {
            if (reconnectingComponent.TicksDelay-- == 0)
            {
                ReconnectToSubnets(uid, monitor);
                RemComp<ReconnectingSurveillanceCameraMonitorComponent>(uid);
            }
        }
        // Typed device network packets are delivered immediately, so refreshing inside the query below could
        // re-add HasMobileCamerasSurveillanceCameraMonitorComponent while it is being enumerated.
        var monitorsToRefresh = new List<(EntityUid, SurveillanceCameraMonitorComponent)>();
        var queryThree = EntityQueryEnumerator<HasMobileCamerasSurveillanceCameraMonitorComponent, SurveillanceCameraMonitorComponent>();
        while (queryThree.MoveNext(out var uid, out var _, out var monitor))
        {
            if (monitor.KnownMobileCameras.Count > 0)
            {
                // Collect expired cameras and cache their entity references
                var expiredCameras = new Dictionary<DeviceAddress, EntityUid>();

                foreach (var (key, cameraData) in monitor.KnownMobileCameras)
                {
                    ref var lastSent = ref CollectionsMarshal.GetValueRefOrAddDefault(
                        monitor.KnownMobileCamerasLastHeartbeatSent, key, out bool sentExists);
                    ref var lastHeartbeat = ref CollectionsMarshal.GetValueRefOrAddDefault(
                        monitor.KnownMobileCamerasLastHeartbeat, key, out bool hbExists);

                    if (!sentExists) lastSent = 0f;
                    if (!hbExists) lastHeartbeat = 0f;

                    lastSent += frameTime;
                    lastHeartbeat += frameTime;

                    SendHeartbeat(uid, key, monitor);

                    if (lastHeartbeat > MaxHeartbeatTime)
                        expiredCameras[key] = _entityManager.GetEntity(cameraData.Item2.Item2.NetEntity);
                }

                // Remove PVS overrides for all viewers in a single pass
                foreach (var player in monitor.Viewers)
                {
                    if (!TryComp<ActorComponent>(player, out var actor))
                        continue;

                    foreach (var entity in expiredCameras.Values)
                        _pvsOverrideSystem.RemoveSessionOverride(entity, actor.PlayerSession);
                }

                // Remove expired cameras from all dictionaries
                foreach (var key in expiredCameras.Keys)
                {
                    monitor.KnownMobileCameras.Remove(key);
                    monitor.KnownMobileCamerasLastHeartbeat.Remove(key);
                    monitor.KnownMobileCamerasLastHeartbeatSent.Remove(key);
                }

                // Cleanup component if empty
                if (monitor.KnownMobileCameras.Count == 0)
                    RemComp<HasMobileCamerasSurveillanceCameraMonitorComponent>(uid);

                // Refresh subnets as clearly something went wrong with the networking
                if (expiredCameras.Count > 0)
                    monitorsToRefresh.Add((uid, monitor)); // Goobstation
            }
        }

        foreach (var (uid, monitor) in monitorsToRefresh)
            RefreshCameras(uid, monitor);
        // Goobstation end
    }

    /// ROUTING:
    ///
    /// Monitor freq: General frequency for cameras, routers, and monitors to speak on.
    ///
    /// Subnet freqs: Frequency for each specific subnet. Routers ping cameras here,
    ///               cameras ping back on monitor frequency. When a monitor
    ///               selects a subnet, it saves that subnet's frequency
    ///               so it can connect to the camera. All outbound cameras
    ///               always speak on the monitor frequency and will not
    ///               do broadcast pings - whatever talks to it, talks to it.
    ///
    /// How a camera is discovered:
    ///
    /// Subnet ping:
    /// Surveillance camera monitor - [ monitor freq ] -> Router
    /// Router -> camera discovery
    /// Router - [ subnet freq ] -> Camera
    /// Camera -> router ping
    /// Camera - [ monitor freq ] -> Router
    /// Router -> monitor data forward
    /// Router - [ monitor freq ] -> Monitor

    #region Event Handling

    [SubscribeLocalEvent]
    private void OnComponentStartup(EntityUid uid, SurveillanceCameraMonitorComponent component, ComponentStartup args)
    {
        _meta.AddFlag(uid, MetaDataFlags.ExtraTransformEvents);
        // RefreshSubnets(uid, component); Goobstation remove
    }

    [SubscribeLocalEvent]
    private void OnMonitorGridChanged(Entity<SurveillanceCameraMonitorComponent> ent, ref GridUidChangedEvent args)
    {
        if (_userInterface.IsUiOpen(ent.Owner, SurveillanceCameraMonitorUiKey.Key))
            SendCameraMapUpdate(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnCameraConnect(Entity<SurveillanceCameraMonitorComponent> ent, ref DeviceNetworkPacketEvent<SurveillanceCameraConnectPayload> args)
    {
        var payload = args.Data;
        if (ent.Comp.NextCameraAddress == payload.SenderAddress)
        {
            if (payload.SenderAddress != null)
                ent.Comp.ActiveCameraAddress = payload.SenderAddress.Value;
            TrySwitchCameraByUid(ent, payload.Sender, ent.Comp);
        }

        ent.Comp.NextCameraAddress = null;
    }

    [SubscribeLocalEvent]
    private void OnCameraHeartbeat(Entity<SurveillanceCameraMonitorComponent> ent, ref DeviceNetworkPacketEvent<SurveillanceCameraHeartbeatPayload> args)
    {
        if (args.Data.SenderAddress == ent.Comp.ActiveCameraAddress)
        {
            ent.Comp.LastHeartbeat = 0;
        }
        // Goobstation start
        if (args.Data.SenderAddress is { } senderAddress
            && ent.Comp.KnownMobileCamerasLastHeartbeat.ContainsKey(senderAddress))
            ent.Comp.KnownMobileCamerasLastHeartbeat[senderAddress] = 0;
        // Goobstation end
    }

    [SubscribeLocalEvent]
    private void OnCameraData(Entity<SurveillanceCameraMonitorComponent> ent, ref DeviceNetworkPacketEvent<SurveillanceCameraDataPayload> args)
    {
        var payload = args.Data;
        var (uid, component) = ent;

        // Goobstation start - no active subnet, cameras carry their map position and may be mobile
        if (payload.SenderAddress is not { } address
            || !_surveillanceCameras.TryGetCameraMapData(payload.Sender, out var netEntity, out var mobile))
        {
            return;
        }

        var name = payload.Name;
        if (mobile) // if camera is mobile, it should be in the mobile cameras list
        {
            if (component.KnownMobileCameras.Count == 0) // was it the first mobile camera added?
                EnsureComp<HasMobileCamerasSurveillanceCameraMonitorComponent>(uid);
            if (!component.KnownMobileCameras.ContainsKey(address))
            {
                component.KnownMobileCameras.Add(address, (name, netEntity));
                foreach (var player in component.Viewers)
                    if (TryComp<ActorComponent>(player, out var actor))
                        _pvsOverrideSystem.AddSessionOverride(_entityManager.GetEntity(netEntity.Item2.NetEntity), actor.PlayerSession);
            }
        }
        else if (!component.KnownCameras.ContainsKey(address))
            component.KnownCameras.Add(address, (name, netEntity));
        // Goobstation end

        UpdateUserInterface(uid, component);
    }

    [SubscribeLocalEvent]
    private void OnSubnetData(Entity<SurveillanceCameraMonitorComponent> ent, ref DeviceNetworkPacketEvent<SurveillanceCameraSubnetDataPayload> args)
    {
        ent.Comp.KnownSubnets.TryAdd(args.Data.TransmitFrequency, args.SenderAddress);
        UpdateUserInterface(ent, ent.Comp);
    }

    private void OnDisconnectMessage(EntityUid uid, SurveillanceCameraMonitorComponent component,
        SurveillanceCameraDisconnectMessage message)
    {
        DisconnectCamera(uid, true, component);
    }

    private void OnRefreshCamerasMessage(EntityUid uid, SurveillanceCameraMonitorComponent component,
        SurveillanceCameraRefreshCamerasMessage message)
    {
        RefreshCameras(uid, component); // Goobstation
    }

    // Goobstation start
    private void RefreshCameras(EntityUid uid, SurveillanceCameraMonitorComponent component)
    {
        foreach (var player in component.Viewers)
            if (TryComp<ActorComponent>(player, out var actor))
                foreach (var camera in component.KnownMobileCameras)
                    _pvsOverrideSystem.RemoveSessionOverride(_entityManager.GetEntity(camera.Value.Item2.Item2.NetEntity), actor.PlayerSession);
        component.KnownCameras.Clear();
        component.KnownMobileCameras.Clear();
        RequestKnownSubnetsInfo(uid, component);
    }
    // Goobstation end

    private void OnRefreshSubnetsMessage(EntityUid uid, SurveillanceCameraMonitorComponent component,
        SurveillanceCameraRefreshSubnetsMessage message)
    {
        RefreshSubnets(uid, component);
    }

    private void OnSwitchMessage(EntityUid uid, SurveillanceCameraMonitorComponent component, SurveillanceCameraMonitorSwitchMessage message)
    {
        // there would be a null check here, but honestly
        // whichever one is the "latest" switch message gets to
        // do the switch
        TrySwitchCameraByAddress(uid, message.Address, component);
    }

    [SubscribeLocalEvent]
    private void OnPowerChanged(EntityUid uid, SurveillanceCameraMonitorComponent component, ref PowerChangedEvent args)
    {
        if (!args.Powered)
        {
            RemoveActiveCamera(uid, component);
            component.NextCameraAddress = null;
            // Goobstation start
            foreach (var subnetwork in component.KnownSubnets.Keys)
                DisconnectFromSubnet(uid, subnetwork, component);
            // Goobstation end
        }
    }

    [SubscribeLocalEvent]
    private void OnShutdown(EntityUid uid, SurveillanceCameraMonitorComponent component, ref ComponentShutdown args)
    {
        RemoveActiveCamera(uid, component);
    }

    // This is to ensure that there's no delay in ensuring that a camera is deactivated.
    [SubscribeLocalEvent]
    private void OnSurveillanceCameraDeactivate(EntityUid uid, SurveillanceCameraMonitorComponent monitor, SurveillanceCameraDeactivateEvent args)
    {
        DisconnectCamera(uid, false, monitor);
    }

    [SubscribeLocalEvent]
    private void OnCameraMapMarkersChanged(Entity<SurveillanceCameraMapComponent> ent, ref SurveillanceCameraMapMarkersChangedEvent args)
    {
        var query = EntityQueryEnumerator<SurveillanceCameraMonitorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.GridUid != ent.Owner)
                continue;

            if (_userInterface.IsUiOpen(uid, SurveillanceCameraMonitorUiKey.Key))
                SendCameraMapUpdate(uid);
        }
    }

    private void OnBoundUiOpen(EntityUid uid, SurveillanceCameraMonitorComponent component, BoundUIOpenedEvent args)
    {
        AddViewer(uid, args.Actor, component);
        SendCameraMapUpdate(uid);
    }

    private void OnBoundUiClose(EntityUid uid, SurveillanceCameraMonitorComponent component, BoundUIClosedEvent args)
    {
        RemoveViewer(uid, args.Actor, component);
    }

    #endregion

    private void SendHeartbeat(EntityUid uid, DeviceAddress cameraAdress, SurveillanceCameraMonitorComponent? monitor = null) // Goobstation
    {
        if (!Resolve(uid, ref monitor)
            || monitor.LastHeartbeatSent < HeartbeatDelay) // Goobstation
        {
            return;
        }

        // Goobstation start
        // No active subnet: ask every known router to relay the heartbeat request on its own subnet frequency.
        foreach (var (subnet, subnetAddress) in monitor.KnownSubnets)
        {
            var payload = new SurveillanceCameraHeartbeatRequestPayload();
            _deviceNetworkRouter.SendPacketRouted(uid, ref payload, subnetAddress, cameraAdress, ProtoMan.Index(subnet).Frequency);
        }

        monitor.LastHeartbeatSent = 0;
        // Goobstation end
    }

    private void DisconnectCamera(EntityUid uid, bool removeViewers, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor))
        {
            return;
        }

        if (removeViewers)
        {
            RemoveActiveCamera(uid, monitor);
        }

        monitor.ActiveCamera = null;
        monitor.ActiveCameraAddress = DeviceAddress.Invalid;
        RemComp<ActiveSurveillanceCameraMonitorComponent>(uid);
        UpdateUserInterface(uid, monitor);
    }

    private void RefreshSubnets(EntityUid uid, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor)
            || HasComp<ReconnectingSurveillanceCameraMonitorComponent>(uid)) // Goobstation
        {
            return;
        }

        // Goobstation start
        foreach (var subnetAddress in monitor.KnownSubnets.Values)
        {
            var payload = new SurveillanceCameraSubnetDisconnectPayload();
            _deviceNetworkSystem.SendPacket(uid, subnetAddress, ref payload);
        }
        // Goobstation end

        monitor.KnownSubnets.Clear();
        PingSubnets(uid, monitor);

        EnsureComp<ReconnectingSurveillanceCameraMonitorComponent>(uid); // Goobstation
    }

    // Goobstation start
    private void ReconnectToSubnets(EntityUid uid, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor, false))
        {
            return;
        }
        foreach (var subnetAddress in monitor.KnownSubnets.Values)
        {
            var payload = new SurveillanceCameraSubnetConnectPayload();
            _deviceNetworkSystem.SendPacket(uid, subnetAddress, ref payload);
        }
    }
    // Goobstation end

    // Goobstation start
    private void PingSubnets(EntityUid uid, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor))
        {
            return;
        }

        var payload = new SurveillanceCameraPingSubnetPayload();
        _deviceNetworkSystem.SendPacket(uid, null, ref payload);
    }
    // Goobstation end

    // Goobstation start
    private void RequestKnownSubnetsInfo(EntityUid uid, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor))
        {
            return;
        }

        // The router pings its subnet when a monitor connects, and every camera on it answers with its data.
        foreach (var subnetAddress in monitor.KnownSubnets.Values)
        {
            var payload = new SurveillanceCameraSubnetConnectPayload();
            _deviceNetworkSystem.SendPacket(uid, subnetAddress, ref payload);
        }
    }
    // Goobstation end

    private void DisconnectFromSubnet(EntityUid uid, ProtoId<DeviceFrequencyPrototype> subnet, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor)
            || !monitor.KnownSubnets.TryGetValue(subnet, out var address))
        {
            return;
        }

        var payload = new SurveillanceCameraSubnetDisconnectPayload();
        _deviceNetworkSystem.SendPacket(uid, address, ref payload);
    }

    // Adds a viewer to the camera and the monitor.
    private void AddViewer(EntityUid uid, EntityUid player, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor))
        {
            return;
        }

        monitor.Viewers.Add(player);

        // Goobstation start
        if (TryComp<ActorComponent>(player, out var actor))
            foreach (var camera in monitor.KnownMobileCameras)
                _pvsOverrideSystem.AddSessionOverride(_entityManager.GetEntity(camera.Value.Item2.Item2.NetEntity), actor.PlayerSession);
        // Goobstation end

        if (monitor.ActiveCamera != null)
        {
            _surveillanceCameras.AddActiveViewer(monitor.ActiveCamera.Value, player, uid);
        }

        UpdateUserInterface(uid, monitor, player);
    }

    // Removes a viewer from the camera and the monitor.
    private void RemoveViewer(EntityUid uid, EntityUid player, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor))
        {
            return;
        }

        monitor.Viewers.Remove(player);

        // Goobstation end
        if (TryComp<ActorComponent>(player, out var actor))
            foreach (var camera in monitor.KnownMobileCameras)
                _pvsOverrideSystem.RemoveSessionOverride(_entityManager.GetEntity(camera.Value.Item2.Item2.NetEntity), actor.PlayerSession);
        // Goobstation start

        if (monitor.ActiveCamera != null)
        {
            _surveillanceCameras.RemoveActiveViewer(monitor.ActiveCamera.Value, player);
        }
    }

    // Sets the camera. If the camera is not null, this will return.
    //
    // The camera should always attempt to switch over, rather than
    // directly setting it, so that the active viewer list and view
    // subscriptions can be updated.
    private void SetCamera(EntityUid uid, EntityUid camera, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor)
            || monitor.ActiveCamera != null)
        {
            return;
        }

        _surveillanceCameras.AddActiveViewers(camera, monitor.Viewers, uid);

        monitor.ActiveCamera = camera;

        // Reset the heartbeat timers for the new device.
        monitor.LastHeartbeat = 0;
        monitor.LastHeartbeatSent = 0;

        EnsureComp<ActiveSurveillanceCameraMonitorComponent>(uid); // Goobstation

        UpdateUserInterface(uid, monitor);
    }

    // Switches the camera's viewers over to this new given camera.
    private void SwitchCamera(EntityUid uid, EntityUid camera, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor)
            || monitor.ActiveCamera == null)
        {
            return;
        }

        _surveillanceCameras.SwitchActiveViewers(monitor.ActiveCamera.Value, camera, monitor.Viewers, uid);

        monitor.ActiveCamera = camera;

        // Reset the heartbeat timers for the new device.
        monitor.LastHeartbeat = 0;
        monitor.LastHeartbeatSent = 0;

        UpdateUserInterface(uid, monitor);
    }

    private void TrySwitchCameraByAddress(EntityUid uid, DeviceAddress address,
        SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor)) // Goobstation - removed extra checks since no more active subnet
        {
            return;
        }

        // Goobstation start
        // No active subnet: ask every known router to relay the connect request on its own subnet frequency.
        monitor.NextCameraAddress = address;
        foreach (var (subnet, subnetAddress) in monitor.KnownSubnets)
        {
            var payload = new SurveillanceCameraConnectRequestPayload();
            _deviceNetworkRouter.SendPacketRouted(uid, ref payload, subnetAddress, address, ProtoMan.Index(subnet).Frequency);
        }
        // Goobstation end
    }

    // Attempts to switch over the current viewed camera on this monitor
    // to the new camera.
    private void TrySwitchCameraByUid(EntityUid uid, EntityUid newCamera, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor))
        {
            return;
        }

        if (monitor.ActiveCamera == null)
        {
            SetCamera(uid, newCamera, monitor);
        }
        else
        {
            SwitchCamera(uid, newCamera, monitor);
        }
    }

    private void RemoveActiveCamera(EntityUid uid, SurveillanceCameraMonitorComponent? monitor = null)
    {
        if (!Resolve(uid, ref monitor)
            || monitor.ActiveCamera == null)
        {
            return;
        }

        _surveillanceCameras.RemoveActiveViewers(monitor.ActiveCamera.Value, monitor.Viewers, uid);

        UpdateUserInterface(uid, monitor);
    }

    private void UpdateUserInterface(EntityUid uid, SurveillanceCameraMonitorComponent? monitor = null, EntityUid? player = null)
    {
        if (!Resolve(uid, ref monitor))
        {
            return;
        }

        var state = new SurveillanceCameraMonitorUiState(GetNetEntity(monitor.ActiveCamera), // Goobstation
            monitor.ActiveCameraAddress, monitor.KnownCameras, monitor.KnownMobileCameras); // Goobstation
        _userInterface.SetUiState(uid, SurveillanceCameraMonitorUiKey.Key, state);
    }

    private void SendCameraMapUpdate(EntityUid uid)
    {
        var grid = Transform(uid).GridUid;
        var markers = TryComp<SurveillanceCameraMapComponent>(grid, out var map) ? map.Cameras : [];
        var message = new SurveillanceCameraMonitorMapUpdateMessage(GetNetEntity(grid) ?? NetEntity.Invalid, markers);
        _userInterface.ServerSendUiMessage(uid, SurveillanceCameraMonitorUiKey.Key, message);
    }
}
