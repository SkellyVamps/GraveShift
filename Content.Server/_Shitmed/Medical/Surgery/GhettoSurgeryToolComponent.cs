// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Server._Shitmed.Medical.Surgery;

/// <summary>
/// Added to Slicing tools by <see cref="GhettoSurgerySystem"/>; remembers which surgery components the item already had.
/// GraveShift: these fields used to live on Goob's edit of SharpComponent, which official removed.
/// </summary>
[RegisterComponent]
public sealed partial class GhettoSurgeryToolComponent : Component
{
    [DataField]
    public bool HadSurgeryTool;

    [DataField]
    public bool HadScalpel;

    [DataField]
    public bool HadBoneSaw;
}
