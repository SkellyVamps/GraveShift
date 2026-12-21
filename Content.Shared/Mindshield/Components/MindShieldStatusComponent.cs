using Robust.Shared.GameStates;

namespace Content.Shared.Mindshield.Components;

/// <summary>
/// This component stores an entity's mindshield status for easier retrieval later on
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(MindShieldSystem))]
public sealed partial class MindShieldStatusComponent : Component
{
    /// <summary>
    /// Whether the entity is protected from mind control & co.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsMindshielded;

    /// <summary>
    /// Whether the sec HUD will show a mindshield icon
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsVisible;

    /// <summary>
    /// Goobstation - whether the mindshield is broken (head revs break mindshields instead of destroying them).
    /// The sec HUD shows a broken mindshield icon for these.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsBroken;
}
