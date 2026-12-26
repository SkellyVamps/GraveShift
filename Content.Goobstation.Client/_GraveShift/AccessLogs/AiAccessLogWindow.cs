// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.CartridgeLoader.Cartridges;
using Content.Client.UserInterface.Controls;
using Content.Goobstation.Shared._GraveShift.AccessLogs;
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
    public readonly OptionButton FaxButton = new() { HorizontalExpand = true };
    public readonly Button SendButton = new() { Text = Loc.GetString("ai-access-log-fax-send") };

    /// <summary>
    /// The player wants the log on paper at this fax machine.
    /// </summary>
    public event Action<NetEntity>? FaxPressed;

    // Kept while the window is open, so that several logs can go to the same department.
    private NetEntity? _chosen;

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

        var fax = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Margin = new Thickness(0, 8, 0, 0),
        };
        fax.AddChild(new Label { Text = Loc.GetString("ai-access-log-fax-to") });
        fax.AddChild(FaxButton);
        fax.AddChild(SendButton);
        root.AddChild(fax);
        ContentsContainer.AddChild(root);

        FaxButton.OnItemSelected += args =>
        {
            FaxButton.SelectId(args.Id);
            _chosen = (NetEntity?) FaxButton.SelectedMetadata;
        };
        SendButton.OnPressed += _ =>
        {
            if (FaxButton.SelectedMetadata is NetEntity machine)
                FaxPressed?.Invoke(machine);
        };
    }

    public void Show(string device, List<AccessRecord> records, List<AiFaxDestination> faxes)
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

        ShowFaxes(faxes);
        SendButton.Disabled = records.Count == 0 || faxes.Count == 0;
    }

    private void ShowFaxes(List<AiFaxDestination> faxes)
    {
        FaxButton.Clear();
        FaxButton.Disabled = faxes.Count == 0;
        if (faxes.Count == 0)
        {
            FaxButton.AddItem(Loc.GetString("ai-access-log-fax-none"), 0);
            return;
        }

        for (var i = 0; i < faxes.Count; i++)
        {
            FaxButton.AddItem(faxes[i].Name, i);
            FaxButton.SetItemMetadata(i, faxes[i].Machine);
            if (faxes[i].Machine == _chosen)
                FaxButton.SelectId(i);
        }
    }
}
