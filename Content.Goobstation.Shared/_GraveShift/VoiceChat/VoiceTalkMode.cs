// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Maths;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// How loud a player has chosen to talk on voice chat. It only changes how far the voice carries in person.
/// </summary>
public enum VoiceTalkMode : byte
{
    Talk = 0,
    Whisper = 1,
    Shout = 2,
}

/// <summary>
/// The rules of the talking modes, shared so the server's routing and the client's display cannot disagree.
/// </summary>
public static class VoiceTalkModes
{
    public static readonly Color WhisperColor = Color.FromHex("#3D7BE0");
    public static readonly Color TalkColor = Color.FromHex("#EDEDED");
    public static readonly Color ShoutColor = Color.FromHex("#F2994A");

    /// <summary>
    /// The mode after this one on the cycle key: Talk, Shout, Whisper, then Talk again.
    /// </summary>
    public static VoiceTalkMode Next(VoiceTalkMode mode)
    {
        return mode switch
        {
            VoiceTalkMode.Talk => VoiceTalkMode.Shout,
            VoiceTalkMode.Shout => VoiceTalkMode.Whisper,
            _ => VoiceTalkMode.Talk,
        };
    }

    public static Color GetColor(VoiceTalkMode mode)
    {
        return mode switch
        {
            VoiceTalkMode.Whisper => WhisperColor,
            VoiceTalkMode.Shout => ShoutColor,
            _ => TalkColor,
        };
    }

    /// <summary>
    /// The distance in tiles a voice carries in person. A whisper never carries further than talking,
    /// and a shout never less far.
    /// </summary>
    /// <param name="mode">The mode in use.</param>
    /// <param name="whisper">The voice.whisper_range setting.</param>
    /// <param name="talk">The voice.range setting.</param>
    /// <param name="shout">The voice.shout_range setting.</param>
    public static float GetRange(VoiceTalkMode mode, float whisper, float talk, float shout)
    {
        return mode switch
        {
            VoiceTalkMode.Whisper => MathF.Min(whisper, talk),
            VoiceTalkMode.Shout => MathF.Max(shout, talk),
            _ => talk,
        };
    }

    /// <summary>
    /// The mode a voice is actually sent in.
    /// </summary>
    /// <param name="selected">The mode the player chose with the key.</param>
    /// <param name="detected">The mode heard from their loudness. Only used while the player is on Talk.</param>
    /// <param name="megaphone">A working megaphone always shouts.</param>
    public static VoiceTalkMode Resolve(VoiceTalkMode selected, VoiceTalkMode detected, bool megaphone)
    {
        if (megaphone)
            return VoiceTalkMode.Shout;

        return selected != VoiceTalkMode.Talk ? selected : detected;
    }
}
