// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Station.Systems;
using Content.Shared.Audio;
using JetBrains.Annotations;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems; // Goobstation
using Robust.Shared.Console;
using Robust.Shared.Player;

namespace Content.Server.Audio;

/// <inheritdoc/>
public sealed partial class ServerGlobalSoundSystem : GlobalSoundSystem
{
    [Dependency] private IConsoleHost _conHost = default!;
    [Dependency] private ServerStationSystem _stationSystem = default!; // Goobstation
    [Dependency] private SharedAudioSystem _audio = default!; // Goobstation - the base's _audio is private

    /// <inheritdoc/>
    public override void Shutdown()
    {
        base.Shutdown();
        _conHost.UnregisterCommand("playglobalsound");
    }

    /// <summary>
    /// Plays an admin sound for the selected players and optionally records it for replay.
    /// </summary>
    /// <param name="playerFilter">Players who should receive the sound.</param>
    /// <param name="specifier">Resolved sound to play.</param>
    /// <param name="audioParams">Optional parameters controlling playback.</param>
    /// <param name="replay">Whether the network event should be recorded for replay.</param>
    [PublicAPI]
    public void PlayAdminGlobal(Filter playerFilter, ResolvedSoundSpecifier specifier, AudioParams? audioParams = null, bool replay = true)
    {
        var msg = new AdminSoundEvent(specifier, audioParams);
        RaiseNetworkEvent(msg, playerFilter, recordReplay: replay);
    }

    // Goobstation start - station event music with custom audio params.
    // The base (shared) overloads take no AudioParams; these server overloads win overload resolution
    // for callers holding a ServerGlobalSoundSystem.
    private Filter GetStationAndPvsFilter(EntityUid source)
    {
        var stationFilter = _stationSystem.GetInOwningStation(source);
        stationFilter.AddPlayersByPvs(source, entityManager: EntityManager);
        return stationFilter;
    }

    public void DispatchStationEventMusic(EntityUid source, SoundSpecifier sound, StationEventMusicType type, AudioParams? audioParams = null) // goob edit
    {
        DispatchStationEventMusic(source, _audio.ResolveSound(sound), type, audioParams); // goob edit
    }

    public void DispatchStationEventMusic(EntityUid source, ResolvedSoundSpecifier specifier, StationEventMusicType type, AudioParams? audioParams = null) // goob edit
    {
        var audio = audioParams ?? AudioParams.Default.WithVolume(-8); // goob edit
        var msg = new StationEventMusicEvent(specifier, type, audio);

        var filter = GetStationAndPvsFilter(source);
        RaiseNetworkEvent(msg, filter);
    }
    // Goobstation end
}
