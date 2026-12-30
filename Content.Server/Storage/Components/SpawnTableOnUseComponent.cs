// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Storage.EntitySystems;
using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Audio;

namespace Content.Server.Storage.Components;

/// <summary>
/// Spawns items from an entity table when used in hand.
/// </summary>
[RegisterComponent, Access(typeof(SpawnTableOnUseSystem))]
public sealed partial class SpawnTableOnUseComponent : Component
{
    /// <summary>
    /// The entity table to select entities from.
    /// </summary>
    [DataField(required: true)]
    public EntityTableSelector Table = default!;

    /// <summary>
    /// A sound to play when the items are spawned. For example, gift boxes being unwrapped.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    /// How many uses before the item should delete itself.
    /// </summary>
    [DataField]
    public int Uses = 1;

    /// <summary>
    /// GraveShift - If true, only the last spawned item is put in the user's hand and the others are dropped next to
    /// them. If false, every item goes in a hand for as long as there are free ones.
    /// </summary>
    [DataField]
    public bool PickupLastOnly;
}
