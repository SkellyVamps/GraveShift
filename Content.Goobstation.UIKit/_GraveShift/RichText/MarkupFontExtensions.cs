// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.Graphics;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Goobstation.UIKit._GraveShift.RichText;

/// <summary>
/// Gets fonts by id through the engine's own [font] markup tag, so that no code of ours has to read font prototypes.
/// </summary>
public static class MarkupFontExtensions
{
    private const string FontTagName = "font";
    private const string SizeAttribute = "size";

    /// <summary>
    /// Pushes a font just as [font="fontId"] with the given attributes would.
    /// An unknown id gives the default font. Without a size attribute the size of the previous font is kept.
    /// </summary>
    public static void PushFont(
        this MarkupTagManager tags,
        string fontId,
        Dictionary<string, MarkupParameter> attributes,
        MarkupDrawingContext context)
    {
        // The engine always registers this tag.
        var handler = tags.GetMarkupTagHandler(FontTagName)!;
        handler.PushDrawContext(new MarkupNode(FontTagName, new MarkupParameter(fontId), attributes), context);
    }

    /// <summary>
    /// Gets the font that [font="fontId" size=size] would use. An unknown id gives the default font.
    /// </summary>
    public static Font GetFont(this MarkupTagManager tags, string fontId, int size)
    {
        var context = new MarkupDrawingContext(owner: null);
        var attributes = new Dictionary<string, MarkupParameter>
        {
            [SizeAttribute] = new MarkupParameter((long?) size),
        };

        tags.PushFont(fontId, attributes, context);
        return context.Font.Pop();
    }
}
