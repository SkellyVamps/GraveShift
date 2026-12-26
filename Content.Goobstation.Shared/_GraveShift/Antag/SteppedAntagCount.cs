// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Antag.Selectors;
using Robust.Shared.Random;

namespace Content.Goobstation.Shared._GraveShift.Antag;

/// <summary>
/// Spawns a number of antags that is looked up in a table of player counts.
/// </summary>
public sealed partial class SteppedAntagCount : AntagCountSelector
{
    /// <summary>
    /// The number of antags from each player count on. The first step should be 0 players.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<int, int> Steps = new();

    public override int MinCount => Steps.Values.DefaultIfEmpty().Min();
    public override int MaxCount => Steps.Values.DefaultIfEmpty().Max();

    public override int GetTargetAntagCount(IRobustRandom random, int playerCount)
    {
        return Steps.Where(step => step.Key <= playerCount).OrderBy(step => step.Key).LastOrDefault().Value;
    }
}
