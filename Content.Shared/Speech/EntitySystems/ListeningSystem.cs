// SPDX-License-Identifier: MIT

using System.Text;
using Content.Shared.Chat;
using Content.Shared.Speech.Components;
using Robust.Shared.Random;

namespace Content.Shared.Speech.EntitySystems;

/// <summary>
/// This system redirects local chat messages to listening entities (e.g., radio microphones).
/// </summary>
public sealed partial class ListeningSystem : EntitySystem
{
    [Dependency] private SharedTransformSystem _xforms = default!;
    [Dependency] private IRobustRandom _random = default!; // Einstein Engines - Language

    /// <summary>
    /// Einstein Engines - Language: same as ChatSystem.DefaultObfuscationFactor (server), which shared code cannot reference.
    /// Percentage of symbols in a whispered message that can be seen even by "far" listeners.
    /// </summary>
    private const float ObfuscationFactor = 0.2f;

    [SubscribeLocalEvent]
    private void OnSpeak(EntitySpokeEvent ev)
    {
        PingListeners(ev.Source, ev.Message, ev.IsWhisper); // Einstein Engines - Languages
    }

    /// <summary>
    /// Sends a speech message to entities listening within range.
    /// </summary>
    public void PingListeners(EntityUid source, string message, bool isWhisper) // Einstein Engines - Language
    {
        // TODO whispering / audio volume? Microphone sensitivity?
        // for now, whispering just arbitrarily reduces the listener's max range.

        var sourceXform = Transform(source);
        var sourcePos = _xforms.GetWorldPosition(sourceXform);

        var attemptEv = new ListenAttemptEvent(source);
        var ev = new ListenEvent(message, source);
        var obfuscatedEv = !isWhisper ? null : new ListenEvent(ObfuscateMessageReadability(message), source); // Einstein Engines - Language
        var query = EntityQueryEnumerator<ActiveListenerComponent, TransformComponent>();

        while(query.MoveNext(out var listenerUid, out var listener, out var xform))
        {
            if (xform.MapID != sourceXform.MapID)
                continue;

            // range checks
            // TODO proper speech occlusion
            var distance = (sourcePos - _xforms.GetWorldPosition(xform)).LengthSquared();
            if (distance > listener.Range * listener.Range)
                continue;

            RaiseLocalEvent(listenerUid, attemptEv);
            if (attemptEv.Cancelled)
            {
                attemptEv.Uncancel();
                continue;
            }

            if (obfuscatedEv != null && distance > SharedChatSystem.WhisperClearRange)
                RaiseLocalEvent(listenerUid, obfuscatedEv);
            else
                RaiseLocalEvent(listenerUid, ev);
        }
    }

    /// <summary>
    /// Einstein Engines - Language: copy of ChatSystem.ObfuscateMessageReadability, since this system moved to shared.
    /// </summary>
    private string ObfuscateMessageReadability(string message, float chance = ObfuscationFactor)
    {
        var modifiedMessage = new StringBuilder(message);

        for (var i = 0; i < message.Length; i++)
        {
            if (char.IsWhiteSpace(modifiedMessage[i]))
                continue;

            if (_random.Prob(1 - chance))
                modifiedMessage[i] = '~';
        }

        return modifiedMessage.ToString();
    }
}
