using Content.Shared.Chat;
using Content.Shared.Speech;

namespace Content.Server.Chat.Systems;

public sealed partial class ChatSystem
{
    private SpeechVerbPrototype GetSpeechVerbWithOverride(EntityUid source, string message)
    {
        var nameEv = new TransformSpeakerNameEvent(source, Name(source));
        RaiseLocalEvent(source, nameEv);

        return GetSpeechVerb(source, message, nameEv); // GraveShift - knows the voice disguiser
    }
}
