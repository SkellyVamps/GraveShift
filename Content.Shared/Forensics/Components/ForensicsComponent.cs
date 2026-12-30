// SPDX-License-Identifier: MIT

using Robust.Shared.GameStates;

namespace Content.Shared.Forensics.Components; // Goob/Einstein Engins - Shared Forensics Component

/// <summary>
/// Leaves evidence on entities for <see cref="ForensicScannerComponent"/> to find.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState] // Einstein Engines - Network that shit
public sealed partial class ForensicsComponent : Component
{
    /// <summary>
    /// Leaves evidence of FingerPrints left by uncovered hands.
    /// </summary>
    [DataField, AutoNetworkedField] // Einstein Engines - Network that shit
    public HashSet<string> Fingerprints = [];

    /// <summary>
    /// Leaves evidence of Fibers left by gloves.
    /// </summary>
    [DataField, AutoNetworkedField] // Einstein Engines - Network that shit
    public HashSet<string> Fibers = [];

    /// <summary>
    /// Leaves evidence of DNA left by bodily fluids.
    /// Goobstation - each DNA is stored with the time it was left (freshness).
    /// </summary>
    [DataField, AutoNetworkedField] // Einstein Engines - Network that shit
    public HashSet<(string, TimeSpan)> DNAs = new(); // Goobstation

    [DataField, AutoNetworkedField] // Einstein Engines - Scent Tracking
    public string Scent = String.Empty;

    /// <summary>
    /// Leaves evidence of Residues left by cleaning products.
    /// </summary>
    [DataField, AutoNetworkedField] // Einstein Engines - Network that shit
    public HashSet<string> Residues = [];

    /// <summary>
    /// How close you must be to wipe the prints/blood/etc. off of this entity
    /// </summary>
    [DataField]
    public float CleanDistance = 1.5f;

    /// <summary>
    /// Can the DNA be cleaned off of this entity?
    /// e.g. you can wipe the DNA off of a knife, but not a cigarette
    /// </summary>
    [DataField]
    public bool CanDnaBeCleaned = true;

    /// <summary>
    /// Moment in time next effect will be spawned - Einstein Engines
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan TargetTime = TimeSpan.Zero;
}
