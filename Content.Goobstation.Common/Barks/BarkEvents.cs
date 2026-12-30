using Robust.Shared.Serialization;

namespace Content.Goobstation.Common.Barks;

[Serializable, NetSerializable]
public sealed class PlayBarkEvent(NetEntity sourceUid, string message, bool whisper, string? voice = null) : EntityEventArgs // GraveShift - voice
{
    public NetEntity SourceUid { get; } = sourceUid;
    public string Message { get; } = message;
    public bool Whisper { get; } = whisper;

    /// <summary>
    /// GraveShift - the bark to play. Sent for everybody, so that it does not tell who is disguised.
    /// </summary>
    public string? Voice { get; } = voice;
}

[Serializable, NetSerializable]
public sealed class PreviewBarkEvent(string barkProtoID) : EntityEventArgs
{
    public string BarkProtoID { get; } = barkProtoID;
}
