// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid.Markings;

namespace Content.Client._GraveShift.Humanoid;

/// <summary>
/// The names of markings for windows. Many have none for their pictures.
/// </summary>
public static class MarkingTexts
{
    public static string GetName(MarkingPrototype marking)
    {
        return IoCManager.Resolve<ILocalizationManager>().TryGetString($"marking-{marking.ID}", out var name) ? name : marking.ID;
    }

    /// <summary>
    /// The name of a picture of a marking, or "Colour 1" and so on. The only picture is called like the marking, because many texts
    /// for it are just the name of the file.
    /// </summary>
    public static string GetLayerName(MarkingPrototype marking, int index)
    {
        if (marking.Sprites.Count == 1)
            return GetName(marking);

        return IoCManager.Resolve<ILocalizationManager>().TryGetString(marking.Sprites[index].GetLocId(marking.ID), out var name)
            ? name
            : Loc.GetString("markings-color-number", ("number", index + 1));
    }
}
