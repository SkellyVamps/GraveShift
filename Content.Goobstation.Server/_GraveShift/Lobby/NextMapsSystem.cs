// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.Lobby;
using Content.Server.GameTicking;
using Content.Server.Maps;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server._GraveShift.Lobby;

/// <summary>
/// Tells the players which maps the coming round can be on, so that the character editor can say which jobs
/// are not there.
/// </summary>
/// <remarks>
/// The choice changes with votes, admin commands, the game mode and the number of players, so it is looked up
/// once a second in the lobby and sent when it is a different one.
/// </remarks>
public sealed partial class NextMapsSystem : EntitySystem
{
    [Dependency] private IComponentFactory _factory = default!;
    [Dependency] private IGameMapManager _maps = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ServerGameTicker _ticker = default!;

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private List<GameMapPrototype> _known = new();
    private NextMapsEvent _message = new(new());
    private TimeSpan _next;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerJoinedLobbyEvent>(OnJoinedLobby);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _next)
            return;

        _next = _timing.CurTime + Interval;

        var maps = GetNextMaps();
        if (maps.SequenceEqual(_known))
            return;

        _known = maps;
        _message = new NextMapsEvent(maps.Select(map => new NextMap(map.MapName, GetMissingJobs(map))).ToList());
        RaiseNetworkEvent(_message, Filter.Broadcast());
    }

    private void OnJoinedLobby(PlayerJoinedLobbyEvent ev)
    {
        RaiseNetworkEvent(_message, ev.PlayerSession);
    }

    private List<GameMapPrototype> GetNextMaps()
    {
        if (_ticker.DummyTicker || _ticker.RunLevel != GameRunLevel.PreRoundLobby)
            return new();

        if (_maps.GetSelectedMap() is { } chosen)
            return new() { chosen };

        return _maps.CurrentlyEligibleMaps()
            .OrderBy(map => map.MapName, StringComparer.Ordinal)
            .ToList();
    }

    private HashSet<ProtoId<JobPrototype>> GetMissingJobs(GameMapPrototype map)
    {
        var offered = new HashSet<ProtoId<JobPrototype>>();
        var known = false;
        foreach (var station in map.Stations.Values)
        {
            if (!station.StationComponentOverrides.TryGetComponent<StationJobsComponent>(_factory, out var jobs))
                continue;

            known = true;
            foreach (var (job, places) in jobs.SetupAvailableJobs)
            {
                if (places.Any(count => count != 0))
                    offered.Add(job);
            }
        }

        // A map that does not list its jobs is not said to lack any.
        if (!known)
            return new();

        return ProtoMan.EnumeratePrototypes<JobPrototype>()
            .Where(job => job.SetPreference && !offered.Contains(job.ID))
            .Select(job => new ProtoId<JobPrototype>(job.ID))
            .ToHashSet();
    }
}
