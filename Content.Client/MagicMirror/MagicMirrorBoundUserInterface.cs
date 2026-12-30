// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq; // GraveShift
using Content.Client.Humanoid;
using Content.Shared.Humanoid; // GraveShift
using Content.Shared.Humanoid.Markings; // GraveShift
using Content.Shared.MagicMirror;
using Robust.Client.UserInterface;

namespace Content.Client.MagicMirror;

public sealed class MagicMirrorBoundUserInterface : BoundUserInterface
{
    [ViewVariables]
    private MagicMirrorWindow? _window;

    private readonly MarkingsViewModel _markingsModel = new();

    public MagicMirrorBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
    }

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<MagicMirrorWindow>();

        _window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;

        _window.MarkingsPicker.SetModel(_markingsModel);

        // GraveShift start - official's window sends every click, ours everything in one go
        _markingsModel.MarkingsChanged += (_, _) => UpdateButtons();
        _window.Apply.OnPressed += _ =>
        {
            if (_state != null)
                SendPredictedMessage(new MagicMirrorSelectMessage(HumanoidCharacterAppearance.CopyMarkings(_markingsModel.Markings), _state.Target));
        };
        _window.Reset.OnPressed += _ =>
        {
            if (_state != null)
                Load(_state);
        };
        // GraveShift end
    }

    // GraveShift start
    private MagicMirrorUiState? _state;

    private bool HasUnsent()
    {
        return _state != null && !MarkingManager.MarkingsAreEqual(_markingsModel.Markings, _state.AppliedMarkings);
    }

    private void UpdateButtons()
    {
        _window?.SetUnsent(HasUnsent());
    }

    private static bool OffersTheSame(MagicMirrorUiState? before, MagicMirrorUiState now)
    {
        return before != null
            && before.Target == now.Target
            && before.OrganProfileData.Count == now.OrganProfileData.Count
            && before.OrganMarkingData.Count == now.OrganMarkingData.Count
            && now.OrganProfileData.All(organ => before.OrganProfileData.TryGetValue(organ.Key, out var profile) && profile == organ.Value)
            && now.OrganMarkingData.All(organ => before.OrganMarkingData.TryGetValue(organ.Key, out var data)
                && data.Group == organ.Value.Group
                && data.Layers.SetEquals(organ.Value.Layers));
    }

    private void Load(MagicMirrorUiState data)
    {
        if (_state?.Target != data.Target)
            _markingsModel.ForgetStyleColors();

        // Both build the tabs anew. Without need that would lead back to the first one after each "Apply".
        if (!OffersTheSame(_state, data))
        {
            _markingsModel.OrganProfileData = data.OrganProfileData;
            _markingsModel.OrganData = data.OrganMarkingData;
        }

        _state = data;
        _markingsModel.Markings = data.AppliedMarkings;
        UpdateButtons();
    }
    // GraveShift end

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is not MagicMirrorUiState data)
            return;

        // GraveShift start - keep what was chosen for the same body and isn't on it yet
        if (_state?.Target == data.Target && HasUnsent() && !MarkingManager.MarkingsAreEqual(_state.AppliedMarkings, data.AppliedMarkings))
        {
            // Applied, or changed by somebody else. The server has the last word either way.
            Load(data);
            return;
        }

        if (_state?.Target != data.Target || !HasUnsent())
            Load(data);
        // GraveShift end
    }
}
