// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Roles;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.Lobby;

/// <summary>
/// Server to client, in the lobby: the maps the coming round can be on. It is a single one as soon as the map is
/// chosen, and empty while a round runs.
/// </summary>
[Serializable, NetSerializable]
public sealed class NextMapsEvent(List<NextMap> maps) : EntityEventArgs
{
    public readonly List<NextMap> Maps = maps;
}

/// <summary>
/// A map that can come next. Clients do not load the map prototypes, so this has all they need of one.
/// </summary>
[Serializable, NetSerializable]
public sealed class NextMap(string name, HashSet<ProtoId<JobPrototype>> missingJobs)
{
    public readonly string Name = name;

    /// <summary>
    /// Jobs players can ask for that have no place on this map, neither at the start nor later.
    /// </summary>
    public readonly HashSet<ProtoId<JobPrototype>> MissingJobs = missingJobs;
}
