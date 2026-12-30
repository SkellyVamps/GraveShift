// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Resources;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._Shitcode.Stylesheets;

/// <summary>
/// Style classes that Goob/fork UIs still use and that only existed in the legacy StyleNano stylesheet.
/// </summary>
public static class GoobStyleClass
{
    public const string PanelBackgroundBaseDark = "PanelBackgroundBaseDark";
    public const string PanelBackgroundBaseLight = "PanelBackgroundBaseLight"; // Goob Station
    public const string PanelBackgroundLight = "PanelBackgroundLight";
    public const string LegacyChatSelectorOptionButton = "chatSelectorOptionButton";
    public const string SecretButton = "SecretButton"; // Goobstation - EsColorPicker
    public const string SyndicateLogo = "SyndicateLogo"; // Goobstation - EsColorPicker
}

/// <summary>
/// GraveShift - official deleted StyleNano/StyleBase/StyleSpace (#46088).
/// These are the Goob, Shitmed and fork style rules from StyleNano that fork XAML/C# still uses
/// and that no official sheetlet provides, ported onto the sheetlet system.
/// </summary>
[CommonSheetlet]
public sealed class GoobLegacySheetlet : Sheetlet<PalettedStylesheet>
{
    private const string TargetDollPath = "/Textures/_Shitmed/Interface/Targeting/Doll";

    public override StyleRule[] GetRules(PalettedStylesheet sheet, object config)
    {
        var chatChannelButton = new StyleBoxTexture
        {
            Texture = ResCache.GetTexture("/Textures/Interface/Nano/rounded_button.svg.96dpi.png"),
        };
        chatChannelButton.SetPatchMargin(StyleBox.Margin.All, 5);
        chatChannelButton.SetPadding(StyleBox.Margin.All, 2);

        var rules = new List<StyleRule>
        {
            // Dividers made out of a PanelContainer. Official UIs use the Separator control (see SeparatorSheetlet),
            // a lot of fork XAML still uses <PanelContainer StyleClasses="LowDivider"/>.
            E<PanelContainer>().Class(StyleClass.HighDivider)
                .Panel(new StyleBoxFlat
                {
                    BackgroundColor = sheet.HighlightPalette.Base,
                    ContentMarginBottomOverride = 2,
                    ContentMarginLeftOverride = 2,
                }),
            E<PanelContainer>().Class(StyleClass.LowDivider)
                .Panel(new StyleBoxFlat
                {
                    BackgroundColor = sheet.SecondaryPalette.TextDark,
                    ContentMarginBottomOverride = 2,
                    ContentMarginLeftOverride = 2,
                }),

            // Flat panel backgrounds (round end player cards, NanoChat lookup rows).
            E<PanelContainer>().Class(GoobStyleClass.PanelBackgroundBaseDark)
                .Panel(new StyleBoxFlat(Color.FromHex("#1F1F23"))),
            E<PanelContainer>().Class(GoobStyleClass.PanelBackgroundBaseLight) // Goob Station
                .Panel(new StyleBoxFlat(Color.FromHex("#2d2d39"))),
            E<PanelContainer>().Class(GoobStyleClass.PanelBackgroundLight)
                .Panel(new StyleBoxFlat(Color.FromHex("#2F2F3B"))),

            // Buttons that borrow the old chat channel selector look (AI camera warp menu, AI remote device menu).
            E<Button>().Class(GoobStyleClass.LegacyChatSelectorOptionButton)
                .Box(chatChannelButton),

            // Goobstation-EsColorPicker-Start
            E<Button>().Class(GoobStyleClass.SecretButton)
                .Modulate(Color.Transparent),
            E<Button>().Class(GoobStyleClass.SecretButton).PseudoNormal()
                .Modulate(Color.Transparent),
            E<Button>().Class(GoobStyleClass.SecretButton).PseudoHovered()
                .Modulate(Color.Transparent),
            E<Button>().Class(GoobStyleClass.SecretButton).PseudoPressed()
                .Modulate(Color.Transparent),

            E<TextureRect>().Class(GoobStyleClass.SyndicateLogo)
                .Prop(TextureRect.StylePropertyTexture, ResCache.GetTexture("/Textures/_Goobstation/Interface/syndicate_logo_white.svg.96dpi.png"))
                .Modulate(Color.FromHex("#757575")),
            // Goobstation-EsColorPicker-End
        };

        // Shitmed Change Start
        AddTargetDollHover(rules, "TargetDollButtonHead", "head");
        AddTargetDollHover(rules, "TargetDollButtonChest", "torso");
        AddTargetDollHover(rules, "TargetDollButtonGroin", "groin");
        AddTargetDollHover(rules, "TargetDollButtonLeftArm", "leftarm");
        AddTargetDollHover(rules, "TargetDollButtonLeftHand", "lefthand");
        AddTargetDollHover(rules, "TargetDollButtonRightArm", "rightarm");
        AddTargetDollHover(rules, "TargetDollButtonRightHand", "righthand");
        AddTargetDollHover(rules, "TargetDollButtonLeftLeg", "leftleg");
        AddTargetDollHover(rules, "TargetDollButtonLeftFoot", "leftfoot");
        AddTargetDollHover(rules, "TargetDollButtonRightLeg", "rightleg");
        AddTargetDollHover(rules, "TargetDollButtonRightFoot", "rightfoot");
        AddTargetDollHover(rules, "TargetDollButtonEyes", "eyes");
        AddTargetDollHover(rules, "TargetDollButtonMouth", "mouth");
        // Shitmed Change End

        return rules.ToArray();
    }

    private void AddTargetDollHover(List<StyleRule> rules, string styleClass, string part)
    {
        rules.Add(E<TextureButton>().Class(styleClass)
            .Pseudo(TextureButton.StylePseudoClassHover)
            .Prop(TextureButton.StylePropertyTexture, ResCache.GetTexture($"{TargetDollPath}/{part}_hover.png")));
    }
}
