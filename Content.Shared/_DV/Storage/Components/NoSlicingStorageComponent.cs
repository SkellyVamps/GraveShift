// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared._DV.Storage.Components;

/// <summary>
/// GraveShift: a storage that refuses bladed items (anything with the Slicing tool quality).
/// Replaces the old Sharp-component blacklist on cheek storage.
/// </summary>
[RegisterComponent]
public sealed partial class NoSlicingStorageComponent : Component;
