// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.CartridgeLoader.Cartridges;
using Content.Client.UserInterface.Controls;
using Content.Shared.Access.Components;
using Robust.Client.UserInterface.Controls;

namespace Content.Goobstation.Client._GraveShift.AccessLogs;

/// <summary>
/// Who used one device, the latest first. Looks like the log probe's list.
/// </summary>
public sealed class AiAccessLogWindow : FancyWindow
{
    public readonly Label DeviceLabel = new() { StyleClasses = { "LabelHeading" }, HorizontalAlignment = HAlignment.Center };
    public readonly Label EmptyLabel = new() { Text = Loc.GetString("ai-access-log-empty"), Margin = new Thickness(8) };
    public readonly BoxContainer Entries = new() { Orientation = BoxContainer.LayoutOrientation.Vertical };

    public AiAccessLogWindow()
    {
        Title = Loc.GetString("ai-access-log-title");
        SetSize = new Vector2(560, 460);

        var root = new BoxContainer { Orientation = BoxContainer.LayoutOrientation.Vertical, Margin = new Thickness(8) };
        root.AddChild(DeviceLabel);
        root.AddChild(new Label
        {
            Text = Loc.GetString("ai-access-log-hint"),
            StyleClasses = { "LabelSubText" },
            HorizontalAlignment = HAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8),
        });
        root.AddChild(EmptyLabel);

        var scroll = new ScrollContainer { VerticalExpand = true, HScrollEnabled = false };
        scroll.AddChild(Entries);
        root.AddChild(scroll);
        ContentsContainer.AddChild(root);
    }

    public void Show(string device, List<AccessRecord> records)
    {
        DeviceLabel.Text = device;
        EmptyLabel.Visible = records.Count == 0;
        Entries.RemoveAllChildren();

        var number = 1;
        foreach (var record in records)
        {
            var time = TimeSpan.FromSeconds(Math.Truncate(record.AccessTime.TotalSeconds)).ToString();
            Entries.AddChild(new LogProbeUiEntry(number++, time, record.Accessor));
        }
    }
}
