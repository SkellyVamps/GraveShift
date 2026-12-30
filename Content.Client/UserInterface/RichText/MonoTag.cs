// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.UIKit._GraveShift.RichText; // GraveShift
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.RichText;

/// <summary>
/// Sets the font to a monospaced variant
/// </summary>
public sealed partial class MonoTag : IMarkupTagHandler
{
    public static readonly ProtoId<FontPrototype> MonoFont = "Monospace";

    [Dependency] private MarkupTagManager _tagManager = default!; // GraveShift

    public string Name => "mono";

    /// <inheritdoc/>
    public void PushDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        _tagManager.PushFont(MonoFont, node.Attributes, context); // GraveShift - font prototypes are obsolete
    }

    /// <inheritdoc/>
    public void PopDrawContext(MarkupNode node, MarkupDrawingContext context)
    {
        context.Font.Pop();
    }
}
