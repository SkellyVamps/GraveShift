using Content.Goobstation.Common.Kitchen;

namespace Content.Server.Kitchen.EntitySystems;

// Goob - moved from MicrowaveSystem.Goob.cs after the microwave refactor (#43129).
public sealed partial class ServerMicrowaveSystem
{
    private readonly Dictionary<EntityUid, EntityUid> _goobCooks = new();

    protected override void GoobRememberCook(EntityUid microwave, EntityUid? user)
    {
        if (user is { } cook)
            _goobCooks[microwave] = cook;
        else
            _goobCooks.Remove(microwave);
    }

    protected override void GoobRaiseCooked(EntityUid microwave, int count)
    {
        if (!_goobCooks.Remove(microwave, out var cook) || count <= 0 || TerminatingOrDeleted(cook))
            return;

        var ev = new FoodCookedEvent(microwave, count);
        RaiseLocalEvent(cook, ref ev);
    }
}
