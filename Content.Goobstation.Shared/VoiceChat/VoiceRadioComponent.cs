using Content.Shared.Radio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared.VoiceChat;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VoiceRadioComponent : Component
{
    public override bool SendOnlyToOwner => true;

    [AutoNetworkedField]
    public List<ProtoId<RadioChannelPrototype>> Channels = new();

    // GraveShift - a radio channel or a voice-only channel inside one: always the primary or secondary channel
    [AutoNetworkedField]
    public string? Active;

    [AutoNetworkedField]
    public List<ProtoId<RadioChannelPrototype>> Receive = new();
}

[Serializable, NetSerializable]
public sealed class VoiceRadioSelectEvent(string? channel) : EntityEventArgs // GraveShift - was only a radio channel
{
    public readonly string? Channel = channel; // GraveShift
}
