// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Stylesheets;
using Content.Goobstation.Common._GraveShift.NanoChat;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._GraveShift.NanoChat;

/// <summary>
/// The line in NanoChat that shows a call, with the buttons to answer and to end it.
/// </summary>
public sealed class NanoChatCallBar : BoxContainer
{
    private readonly Label _status;
    private readonly Button _accept;
    private readonly Button _end;

    public event Action? OnAccept;
    public event Action? OnEnd;

    public NanoChatCallBar()
    {
        Orientation = LayoutOrientation.Horizontal;
        HorizontalExpand = true;
        Margin = new Thickness(4);
        Visible = false;

        _status = new Label { HorizontalExpand = true, ClipText = true };
        _accept = new Button { Text = Loc.GetString("nanochat-call-accept"), Margin = new Thickness(4, 0, 0, 0) };
        _end = new Button { Margin = new Thickness(4, 0, 0, 0) };
        _accept.AddStyleClass(StyleClass.Positive);
        _end.AddStyleClass(StyleClass.Negative);
        _accept.OnPressed += _ => OnAccept?.Invoke();
        _end.OnPressed += _ => OnEnd?.Invoke();

        AddChild(_status);
        AddChild(_accept);
        AddChild(_end);
    }

    public void Update(NanoChatCallUiState call)
    {
        Visible = call.Phase != NanoChatCallPhase.None;
        if (!Visible)
            return;

        var name = call.OtherName ?? Loc.GetString("nanochat-call-unknown");
        if (!string.IsNullOrEmpty(call.OtherJob))
            name = Loc.GetString("nanochat-call-name-job", ("name", name), ("job", call.OtherJob));

        _status.Text = Loc.GetString(call.Phase switch
        {
            NanoChatCallPhase.Outgoing => "nanochat-call-status-outgoing",
            NanoChatCallPhase.Incoming => "nanochat-call-status-incoming",
            _ => "nanochat-call-status-active",
        }, ("name", name));

        var incoming = call.Phase == NanoChatCallPhase.Incoming;
        _accept.Visible = incoming;
        _end.Text = Loc.GetString(incoming ? "nanochat-call-decline" : "nanochat-call-hang-up");
    }
}
