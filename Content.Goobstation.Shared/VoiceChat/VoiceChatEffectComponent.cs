using Robust.Shared.Serialization; // GraveShift

namespace Content.Goobstation.Shared.VoiceChat;

[Serializable, NetSerializable] // GraveShift - part of the voice disguise state
public enum VoiceEffect : byte
{
    None,
    Robot,
    Alien,
    Deep,
    High,
    Radio,
    Muffled,
    Abductor,
    Whisper,
}

[RegisterComponent]
public sealed partial class VoiceChatEffectComponent : Component
{
    [DataField]
    public VoiceEffect Effect = VoiceEffect.None;
}
