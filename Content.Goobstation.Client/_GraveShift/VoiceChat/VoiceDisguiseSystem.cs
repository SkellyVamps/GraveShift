// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Actions;
using Content.Client.UserInterface.Systems.Actions;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.Actions.Components;
using Content.Shared.Input;
using Content.Shared.Speech;
using Content.Shared.StatusIcon;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared.Input.Binding;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// The player's side of the voice disguiser: the action button and the key that switch it, the test, and the requests of
/// the voice panel. The server decides everything; this shows what it last said.
/// </summary>
/// <remarks>
/// The action is made here and not on the server. An action of the server sits inside the body, where other clients could
/// find it.
/// </remarks>
public sealed partial class VoiceDisguiseSystem : EntitySystem
{
    [Dependency] private IClientNetManager _net = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;
    [Dependency] private ActionsSystem _actions = default!;
    [Dependency] private VoiceChannelsMenuSystem _menu = default!;

    public static readonly EntProtoId ActionPrototype = "ActionVoiceDisguise";

    /// <summary>
    /// How long a press counts as the newest wish, until the server's answer has surely arrived.
    /// </summary>
    private static readonly TimeSpan AnswerTime = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Where the button was on the action bar of each body, so that it goes back there with the next disguiser.
    /// </summary>
    private readonly Dictionary<EntityUid, int> _positions = new();

    private EntityUid? _action;
    private EntityUid _actionBody;
    private bool _asked;
    private TimeSpan _askedUntil;
    private bool _testRequested;

    /// <summary>
    /// The action button, while there is one.
    /// </summary>
    public EntityUid? Action => _action;

    /// <summary>
    /// The server has said that only the player hears themselves now.
    /// </summary>
    public bool Testing { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<VoiceDisguiseComponent, VoiceDisguiseActionEvent>(OnAction);
        SubscribeNetworkEvent<VoiceDisguiseTestEvent>(OnTest);
        SubscribeNetworkEvent<VoiceDisguiseOpenEvent>(_ => _menu.OpenWindow());

        _input.SetInputCommand(ContentKeyFunctions.VoiceToggleDisguise, InputCmdHandler.FromDelegate(_ => Toggle()));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _input.SetInputCommand(ContentKeyFunctions.VoiceToggleDisguise, null);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        UpdateAction();
    }

    /// <summary>
    /// The voice disguise of the player's body, or null for a body that never had one.
    /// </summary>
    public VoiceDisguiseComponent? GetDisguise()
    {
        return TryComp<VoiceDisguiseComponent>(_player.LocalEntity, out var disguise) ? disguise : null;
    }

    /// <summary>
    /// The body has a voice of its own, such as a cyborg's, which no disguise replaces.
    /// </summary>
    public bool HasOwnVoice()
    {
        return TryComp<VoiceChatEffectComponent>(_player.LocalEntity, out var builtIn) && builtIn.Effect != VoiceEffect.None;
    }

    #region Requests

    /// <summary>
    /// Asks for the other position of the switch. Does nothing without a disguiser.
    /// </summary>
    public void Toggle()
    {
        if (GetDisguise() is not { Available: true } disguise)
            return;

        // A second press can come before the answer to the first.
        var now = _timing.RealTime;
        _asked = !(now < _askedUntil ? _asked : disguise.On);
        _askedUntil = now + AnswerTime;
        RaiseNetworkEvent(new VoiceDisguiseToggleEvent(_asked));
    }

    public void SetVoice(VoiceEffect voice)
    {
        RaiseNetworkEvent(new VoiceDisguiseSetVoiceEvent(voice));
    }

    public void SetName(string name)
    {
        RaiseNetworkEvent(new VoiceDisguiseSetNameEvent(name));
    }

    public void SetStyle(bool hideAccent, ProtoId<SpeechVerbPrototype>? speechVerb, ProtoId<JobIconPrototype>? jobIcon)
    {
        RaiseNetworkEvent(new VoiceDisguiseSetStyleEvent(hideAccent, speechVerb, jobIcon));
    }

    /// <summary>
    /// Asks for the test. It runs once <see cref="Testing"/> is true; until then others hear the player as usual.
    /// </summary>
    public void StartTest()
    {
        _testRequested = true;
        RaiseNetworkEvent(new VoiceDisguiseTestEvent(true));
    }

    public void StopTest()
    {
        if (!Testing && !_testRequested)
            return;

        _testRequested = false;

        // The panel also closes when the connection ends.
        if (_net.IsConnected)
            RaiseNetworkEvent(new VoiceDisguiseTestEvent(false));
    }

    private void OnTest(VoiceDisguiseTestEvent ev)
    {
        Testing = ev.Testing;
        _testRequested = false;
    }

    #endregion

    #region Action

    private void OnAction(Entity<VoiceDisguiseComponent> ent, ref VoiceDisguiseActionEvent args)
    {
        if (args.Handled || ent.Owner != _player.LocalEntity)
            return;

        args.Handled = true;
        Toggle();
    }

    // Compared every frame and not when the state arrives, because actions cannot be added while a state is being applied.
    private void UpdateAction()
    {
        var disguise = GetDisguise();
        var available = disguise is { Available: true };
        if (_action != null && (!available || _actionBody != _player.LocalEntity || TerminatingOrDeleted(_action.Value)))
            RemoveAction();

        if (!available || _player.LocalEntity is not { } body || !HasComp<ActionsComponent>(body))
            return;

        var bar = _ui.GetUIController<ActionUIController>();
        if (_action == null)
        {
            var added = Spawn(ActionPrototype);
            if (!_actions.AddActionDirect(body, added))
            {
                Del(added);
                return;
            }

            _action = added;
            _actionBody = body;
            if (_positions.TryGetValue(body, out var previous))
                bar.MoveAction(added, previous);
        }

        _actions.SetToggled(_action.Value, disguise!.On);

        var position = bar.GetActionPosition(_action.Value);
        if (position >= 0)
            _positions[body] = position;
    }

    private void RemoveAction()
    {
        _askedUntil = TimeSpan.Zero;
        if (_action is not { } action)
            return;

        _action = null;
        if (TerminatingOrDeleted(action))
            return;

        _actions.RemoveAction(action);
        Del(action);
    }

    #endregion
}
