// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.CartridgeLoader;
using Content.Shared.PDA;

namespace Content.Server._DV.CartridgeLoader.Cartridges;

// GraveShift - lets the contact list and the calls, which live in another project, send the window again.
public sealed partial class NanoChatCartridgeSystem
{
    public void RefreshUi(EntityUid cartridge)
    {
        if (TryComp<NanoChatCartridgeComponent>(cartridge, out var nanoChat) &&
            CompOrNull<CartridgeComponent>(cartridge)?.LoaderUid is { } loader)
        {
            UpdateUI((cartridge, nanoChat), loader);
        }
    }

    /// <summary>
    /// The same, but only if somebody is looking at it.
    /// </summary>
    public void RefreshOpenUi(EntityUid cartridge)
    {
        if (CompOrNull<CartridgeComponent>(cartridge)?.LoaderUid is { } loader &&
            CompOrNull<CartridgeLoaderComponent>(loader)?.ActiveProgram == cartridge &&
            _ui.IsUiOpen(loader, PdaUiKey.Key))
        {
            RefreshUi(cartridge);
        }
    }
}
