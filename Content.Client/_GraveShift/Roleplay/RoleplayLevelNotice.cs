// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Client.Guidebook.Richtext;
using Content.Client.UserInterface.Systems.Info;
using Content.Shared._GraveShift.Roleplay;
using JetBrains.Annotations;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._GraveShift.Roleplay;

/// <summary>
/// Tag for the rules that says which roleplay level applies now. With <c>About="MediumRule"</c> it belongs to a rule that
/// only applies at medium roleplay, and says whether it does now. Follows the level while it is shown.
/// </summary>
[UsedImplicitly]
public sealed class RoleplayLevelNotice : BoxContainer, IDocumentTag
{
    private readonly RichTextLabel _label = new() { HorizontalExpand = true };
    private readonly InfoUIController _info;
    private bool _aboutMediumRule;

    public RoleplayLevelNotice()
    {
        _info = UserInterfaceManager.GetUIController<InfoUIController>();
        HorizontalExpand = true;
        AddChild(_label);
    }

    public bool TryParseTag(Dictionary<string, string> args, [NotNullWhen(true)] out Control? control)
    {
        control = this;

        if (args.TryGetValue("About", out var about))
        {
            if (about != "MediumRule")
                return false;

            _aboutMediumRule = true;
        }

        // The rule's own line is a list item, so its notice is set in below the text of that item.
        Margin = _aboutMediumRule ? new Thickness(20, 0, 0, 15) : new Thickness(0, 5, 0, 15);
        Refresh();
        return true;
    }

    protected override void EnteredTree()
    {
        base.EnteredTree();
        _info.RoleplayLevelChanged += Refresh;
        Refresh();
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        _info.RoleplayLevelChanged -= Refresh;
    }

    private void Refresh()
    {
        Visible = _info.RoleplayLevel != null;
        if (_info.RoleplayLevel is not { } level)
            return;

        var markup = _aboutMediumRule
            ? RoleplayLevelText.MediumRuleNotice(level)
            : RoleplayLevelText.RulesNotice(level);

        // White like the rest of the rules.
        _label.SetMessage(FormattedMessage.FromMarkupOrThrow(markup), Color.White);
    }
}
