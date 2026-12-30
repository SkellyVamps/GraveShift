// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client._GraveShift.Lobby;
using Content.Client.Players.PlayTimeTracking;
using Content.Goobstation.Shared._GraveShift.Lobby;

namespace Content.Goobstation.Client._GraveShift.Lobby;

/// <summary>
/// Says under a job in the character editor when the coming map, or one that may come, does not have it.
/// </summary>
public sealed partial class JobMapNoteSystem : EntitySystem
{
    [Dependency] private JobRequirementsManager _requirements = default!;

    /// <summary>
    /// More maps than this are counted instead of named.
    /// </summary>
    private const int NamedMaps = 3;

    public List<NextMap> Maps { get; private set; } = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<NextMapsEvent>(OnNextMaps);
        SubscribeLocalEvent<JobMapNoteEvent>(OnJobMapNote);
    }

    private void OnNextMaps(NextMapsEvent ev)
    {
        Maps = ev.Maps;

        // Draws the job list anew.
        _requirements.NotifyUpdated();
    }

    private void OnJobMapNote(ref JobMapNoteEvent ev)
    {
        var job = ev.Job;
        var without = Maps.Where(map => map.MissingJobs.Contains(job)).Select(map => map.Name).ToList();
        if (without.Count == 0)
            return;

        if (Maps.Count == 1)
            ev.Note = Loc.GetString("lobby-job-note-map", ("map", without[0]));
        else if (without.Count == Maps.Count)
            ev.Note = Loc.GetString("lobby-job-note-no-map");
        else if (without.Count > NamedMaps)
            ev.Note = Loc.GetString("lobby-job-note-many-maps", ("count", without.Count), ("total", Maps.Count));
        else
            ev.Note = Loc.GetString("lobby-job-note-some-maps", ("maps", string.Join(", ", without)));
    }
}
