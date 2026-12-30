// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;

// GraveShift - moved out of Content.Client/Stylesheets/StyleNano.cs when official deleted the legacy stylesheets (#46088).
// The namespace stays Content.Client.Stylesheets so existing callers keep compiling.
namespace Content.Client.Stylesheets
{
    public static class ResCacheExtension
    {
        // Goobstation - ZH text support start
        public static Font NotoStack(this IResourceCache resCache, string variation = "Regular", int size = 10, bool display = false)
        {
            var ds = "";
            var sv = variation.StartsWith("Bold", StringComparison.Ordinal) ? "Bold" : "Regular";

            if (variation == "Mono-Regular")
            {
                ds = "Mono";
                sv = "Regular";
            }
            else
            {
                ds = display ? "Display" : "";
            }

            return resCache.GetFont
            (
                // Ew, but ok
                new[]
                {
                    $"/Fonts/NotoSans{ds}/NotoSans{ds}-{sv}.ttf",
                    $"/Fonts/NotoSans/NotoSansSymbols-{sv}.ttf",
                    "/Fonts/NotoSans/NotoSansSymbols2-Regular.ttf",
                    "/Fonts/NotoSans/NotoSansSC-Regular.ttf",
                },
                size
            );
        }
        public static Font NotoStack2ElectricBoogaloo(this IResourceCache resCache, string path = "/Fonts/NotoSans/NotoSans-Regular.ttf", int size = 10)
        {
            return resCache.GetFont
            (
                // Ew, but ok
                new[]
                {
                    path,
                    $"/Fonts/NotoSans/NotoSansSymbols-Regular.ttf",
                    "/Fonts/NotoSans/NotoSansSymbols2-Regular.ttf",
                    "/Fonts/NotoSans/NotoSansSC-Regular.ttf",
                },
                size
            );
        }
        // Goobstation - ZH text support end
    }
}
