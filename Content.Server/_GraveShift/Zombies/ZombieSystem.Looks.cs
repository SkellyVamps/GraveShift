// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server._GraveShift.HeightAdjust;
using Content.Shared._Goobstation.Wizard.Mutate;
using Content.Shared._GraveShift.Body;

namespace Content.Server.Zombies;

// A zombie looks like the person it was.
public sealed partial class ZombieSystem
{
    [Dependency] private BodySizeSystem _bodySize = default!;

    /// <summary>
    /// Gives the new body of a zombie the looks and the size of the person, still in their own colours. Bark and voice chat stay those of the new body.
    /// </summary>
    /// <returns>The person's own looks, for a clone. Null for creatures without looks, such as animals.</returns>
    private HumanoidLooks? KeepLooks(EntityUid person, EntityUid zombie)
    {
        if (_humanoidAppearance.TakeLooks(person) is not { } looks)
            return null;

        // The new body is no hulk.
        if (TryComp<HulkComponent>(person, out var hulk))
            looks.UndoPaint(hulk.SkinColor, hulk.OldSkinColor, hulk.OldEyeColor, hulk.OldCustomBaseLayers);

        _humanoidAppearance.LoadLooksOnNewBody(zombie, looks);
        _bodySize.CopySize(person, zombie);
        // The colours of a zombie come next, for every limb.
        _humanoidAppearance.EvenOutSkin(zombie);
        return looks;
    }
}
