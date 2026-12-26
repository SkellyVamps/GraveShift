// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Does what the character editor does: asks for previews and learns what became of them. On the server it notes
/// what the real editor asked for.
/// </summary>
public sealed partial class CharacterVoicePreviewListenerSystem : EntitySystem
{
    public event Action<TimeSpan>? Started;
    public event Action<CharacterVoicePreviewEnd>? Ended;

    // On the server
    public event Action<CharacterVoicePreviewRequestEvent>? Requested;
    public event Action? StopRequested;

    public override void Initialize()
    {
        SubscribeNetworkEvent<CharacterVoicePreviewStartedEvent>(ev => Started?.Invoke(ev.Duration));
        SubscribeNetworkEvent<CharacterVoicePreviewEndedEvent>(ev => Ended?.Invoke(ev.Reason));
        SubscribeNetworkEvent<CharacterVoicePreviewRequestEvent>(ev => Requested?.Invoke(ev));
        SubscribeNetworkEvent<CharacterVoicePreviewStopEvent>(_ => StopRequested?.Invoke());
    }

    public void Send(EntityEventArgs message)
    {
        RaiseNetworkEvent(message);
    }
}
