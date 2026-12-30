using Content.Shared.Throwing;

namespace Content.Server.Atmos.EntitySystems;

public sealed partial class AtmosphereSystem
{
    [Dependency] private readonly ThrowingSystem _throwing = default!;
}
