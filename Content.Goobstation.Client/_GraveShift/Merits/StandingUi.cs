// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Goobstation.Client._GraveShift.Merits;

/// <summary>
/// The colours and small building blocks the service record and the crew ledger share.
/// </summary>
public static class StandingUi
{
    /// <summary>
    /// An award, a net gain, a counter at the maximum.
    /// </summary>
    public static readonly Color Good = Color.FromHex("#6cd66c");

    /// <summary>
    /// A deduction, a net loss.
    /// </summary>
    public static readonly Color Bad = Color.FromHex("#e3655b");

    /// <summary>
    /// An entry that no longer counts.
    /// </summary>
    public static readonly Color Dim = Color.FromHex("#8a8a8a");

    /// <summary>
    /// The frame of the crew ledger, which sets it apart from the service record.
    /// </summary>
    public const string LedgerFrame = "#d9a13b";

    public static readonly Color Ledger = Color.FromHex(LedgerFrame);

    public static readonly Color PanelBack = Color.FromHex("#1b1c20");
    public static readonly Color PanelBorder = Color.FromHex("#4a4d57");

    /// <summary>
    /// A flat box with a border, as the header block, the tiles and the dialogs are drawn in.
    /// </summary>
    public static StyleBoxFlat Box(Color background, Color border, float thickness = 1, float margin = 6)
    {
        var box = new StyleBoxFlat
        {
            BackgroundColor = background,
            BorderColor = border,
            BorderThickness = new Thickness(thickness),
        };
        box.SetContentMarginOverride(StyleBox.Margin.All, margin);
        return box;
    }

    /// <summary>
    /// An amount with its sign: +3, -2, 0.
    /// </summary>
    public static string Signed(int amount)
    {
        return amount > 0 ? $"+{amount}" : amount.ToString();
    }

    /// <summary>
    /// The colour of a signed amount; null for 0.
    /// </summary>
    public static Color? SignColor(int amount)
    {
        return amount > 0 ? Good : amount < 0 ? Bad : null;
    }

    /// <summary>
    /// A small picture at a fixed size, for a job icon or a badge.
    /// </summary>
    public static TextureRect Picture(Texture? texture, float size)
    {
        return new TextureRect
        {
            Texture = texture,
            Stretch = TextureRect.StretchMode.KeepAspectCentered,
            SetSize = new System.Numerics.Vector2(size, size),
            VerticalAlignment = Control.VAlignment.Center,
        };
    }

    /// <summary>
    /// A heading of a section.
    /// </summary>
    public static Label Heading(string text)
    {
        return new Label
        {
            Text = text,
            StyleClasses = { "LabelHeading" },
            Margin = new Thickness(0, 8, 0, 2),
        };
    }
}
