// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common.CCVar;
using Robust.Shared.Configuration;

namespace Content.Client._GraveShift.Humanoid;

/// <summary>
/// The markings that the player has starred. They are in the settings of the client, so they are the same for all characters and servers.
/// </summary>
public static class MarkingFavourites
{
    /// <summary>
    /// The IDs in the order in which they were starred. Some may not exist any more, or not on this server.
    /// </summary>
    public static List<string> Get()
    {
        return IoCManager.Resolve<IConfigurationManager>().GetCVar(GoobCVars.MarkingFavourites)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct()
            .ToList();
    }

    /// <summary>
    /// Stars a marking or takes its star, and saves that at once.
    /// </summary>
    public static void Set(string marking, bool isFavourite)
    {
        var favourites = Get();
        favourites.Remove(marking);
        if (isFavourite)
            favourites.Add(marking);

        var config = IoCManager.Resolve<IConfigurationManager>();
        config.SetCVar(GoobCVars.MarkingFavourites, string.Join(',', favourites));
        config.SaveToFile();
    }
}
