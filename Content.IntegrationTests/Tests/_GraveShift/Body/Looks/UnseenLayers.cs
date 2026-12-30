// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using Content.Shared.Humanoid;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Species and layers of markings that the game stored for somebody, but never showed: the old pictures of the species had no such
/// layer. Since looks are on the limbs, there is no limb to keep them on a body. The saved character still has them. Everything
/// else must stay, so don't add to this list only to get rid of a failure.
/// </summary>
public static class UnseenLayers
{
    public static readonly string[] Pairs =
    [
        "Diona Tail",
        "Harpy Face", "Harpy Wings",
        "IPC FacialHair", "IPC Snout",
        "Plasmaman Wings",
        "Reptilian Wings",
        "Shadowkin FacialHair", "Shadowkin Hair",
        "SlimePerson HeadTop", "SlimePerson Snout", "SlimePerson Tail",
        "Vox HeadSide",
    ];

    public static bool Contains(string species, HumanoidVisualLayers layer)
    {
        return Pairs.Contains($"{species} {layer}");
    }
}
