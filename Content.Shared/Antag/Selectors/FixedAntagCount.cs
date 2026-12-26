using Robust.Shared.Random;

namespace Content.Shared.Antag.Selectors;

/// <summary>
/// Always spawns this many antags.
/// </summary>
public sealed partial class FixedAntagCount : AntagCountSelector
{
    [DataField]
    public int Count = 1;

    public override int MinCount => Count; // GraveShift
    public override int MaxCount => Count; // GraveShift

    public override int GetTargetAntagCount(IRobustRandom random, int playerCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(Count); // GraveShift: 0 is allowed, the game director can ask for none
        return Count;
    }
}
