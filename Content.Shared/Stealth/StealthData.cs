using Robust.Shared.Serialization;

namespace Content.Shared.Stealth;

/// <summary>
/// Used to neatly store and pass around stealth data.
/// </summary>
[DataDefinition]
[Serializable, NetSerializable]
public partial record struct StealthData
{
    /// <summary>
    /// The color of the stealth shimmer
    /// </summary>
    [DataField]
    public Color Tint = Color.Blue;

    /// <summary>
    /// Minimum visibility before the entity becomes unexaminable (and thus no longer appears on context menus).
    /// </summary>
    [DataField]
    public float ExamineThreshold = 0.5f;

    /// <summary>
    /// Localization string for how you'd like to describe this effect.
    /// </summary>
    [DataField]
    public LocId? ExaminedDesc = "stealth-visual-effect";

    /// <summary>
    /// Minimum visibility. Note that the visual effect caps out at -1, but this value is allowed to be larger or smaller.
    /// </summary>
    [DataField]
    public float MinVisibility = -1.5f; // Goobstation - Proper invisibility: changes -1 to -1.5

    /// <summary>
    /// Maximum visibility. Note that the visual effect caps out at +1, but this value is allowed to be larger or smaller.
    /// </summary>
    [DataField]
    public float MaxVisibility = 1.5f;

    /// <summary>
    /// The frequency of the shimmer effect. 0 disables the shimmering, leaving only a static distortion.
    /// </summary>
    [DataField]
    public float ShimmerFrequency = 1f;

    /// <summary>
    /// The strength of the distortion
    /// </summary>
    [DataField]
    public float DistortionMultiplier = 1f;

    /// <summary>
    /// Forced visibility to be granted by this component.
    /// Applies to the entity if <see cref="ChangeOnMovement"/> is false.
    /// </summary>
    [DataField]
    public float? Visibility;

    /// <summary>
    /// Whether the visibility of the target entity should change based on movement.
    /// </summary>
    [DataField]
    public bool ChangeOnMovement = true;

    /// <summary>
    /// Rate that effects how fast an entity's visibility passively changes.
    /// </summary>
    [DataField]
    public float PassiveVisibilityRate = -0.15f;

    /// <summary>
    /// Rate for movement induced visibility changes. Scales amount of tiles traveled.
    /// </summary>
    [DataField]
    public float MovementVisibilityRate = 0.2f;

    // Goobstation - Start: these lived on StealthOnMoveComponent before official's stealth refactor (#46932)
    /// <summary>
    /// How much to penalize minimum visibility depending on velocity. Only used if <see cref="ChangeOnMovement"/> is true.
    /// </summary>
    [DataField]
    public float InvisibilityPenalty = 1f;

    /// <summary>
    /// Don't penalize minimum visibility beyond this amount.
    /// </summary>
    [DataField]
    public float MaxInvisibilityPenalty = 0.5f;

    /// <summary>
    /// How long you shouldn't move to start accumulating stealth.
    /// </summary>
    [DataField]
    public TimeSpan NoMoveTime = TimeSpan.Zero;

    /// <summary>
    /// Break stealth on any movement.
    /// </summary>
    [DataField]
    public bool BreakOnMove;
    // Goobstation - End

    public StealthData()
    {

    }
}
