using System.Diagnostics.CodeAnalysis;
using Content.Goobstation.UIKit._GraveShift.RichText; // GraveShift
using Content.Goobstation.UIKit.UserInterface.Chat;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Client.Chat;

public sealed partial class TextShaderTag : IMarkupTagHandler
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private MarkupTagManager _tagManager = default!; // GraveShift

    public string Name => "textshader";

    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        if (!node.Value.TryGetString(out var text)
            || !node.Attributes.TryGetValue("shader", out var shaderParameter)
            || !shaderParameter.TryGetString(out var shader))
        {
            control = null;
            return false;
        }

        if (!_proto.TryIndex(shader, out ShaderPrototype? shaderProto))
        {
            control = null;
            return false;
        }

        var label = new ShaderLabel(shaderProto.InstanceUnique());
        label.Text = text;

        var font = FontTag.DefaultFont;
        var size = FontTag.DefaultSize;

        if (node.Attributes.TryGetValue("font", out var fontParameter) &&
            fontParameter.TryGetString(out var f))
            font = f;

        if (node.Attributes.TryGetValue("size", out var sizeParameter))
            size = (int) (sizeParameter.LongValue ?? size);

        // GraveShift - font prototypes are obsolete. An unknown font still gives the default one.
        label.FontOverride = _tagManager.GetFont(font, size);

        control = label;
        return true;
    }
}
