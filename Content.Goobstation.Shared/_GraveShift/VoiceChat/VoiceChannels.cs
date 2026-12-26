// SPDX-License-Identifier: AGPL-3.0-or-later
// Partly ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT

using System.Diagnostics.CodeAnalysis;
using Content.Shared.Radio;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// How a voice channel looks: a radio channel, or a voice-only channel inside one, which takes its colour.
/// </summary>
public readonly record struct VoiceChannelInfo(string Name, Color Color, SpriteSpecifier? Icon, bool VoiceOnly);

/// <summary>
/// Looks up voice channels. A voice channel is a plain string: the id of a radio channel or of a
/// <see cref="VoiceChannelPrototype"/>, or <see cref="Dead"/>.
/// </summary>
public static class VoiceChannels
{
    /// <summary>
    /// Longest channel id a client may send.
    /// </summary>
    public const int MaxIdLength = 64;

    /// <summary>
    /// The channel of the station AI and its cyborgs. The AI has nobody beside it, so this is where it talks without a key.
    /// </summary>
    public const string Silicon = "Binary";

    /// <summary>
    /// The channel of the dead, for voice alone. It is not a radio channel and no prototype, so that nothing which goes
    /// through radio channels can find it: only ghosts are ever given it.
    /// </summary>
    public const string Dead = "VoiceDead";

    private static readonly SpriteSpecifier DeadIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/Mobs/Ghosts/ghost_human.rsi"), "icon");

    private const char Separator = '+';

    /// <summary>
    /// The radio channel <paramref name="id"/> is sent over: itself, or the one a voice-only channel belongs to.
    /// <see cref="Dead"/> has none.
    /// </summary>
    public static bool TryGetRadioChannel(IPrototypeManager prototype, string? id, [NotNullWhen(true)] out RadioChannelPrototype? channel)
    {
        channel = null;
        if (string.IsNullOrEmpty(id))
            return false;

        return prototype.TryIndex<VoiceChannelPrototype>(id, out var voice)
            ? prototype.TryIndex(voice.Parent, out channel)
            : prototype.TryIndex<RadioChannelPrototype>(id, out channel);
    }

    public static bool IsVoiceOnly(IPrototypeManager prototype, string id)
    {
        return id == Dead || prototype.HasIndex<VoiceChannelPrototype>(id);
    }

    public static bool TryGetInfo(IPrototypeManager prototype, string? id, out VoiceChannelInfo info)
    {
        info = default;
        if (id == Dead)
        {
            info = new VoiceChannelInfo(Loc.GetString("voice-channel-dead"), Color.MediumPurple, DeadIcon, true);
            return true;
        }

        if (!TryGetRadioChannel(prototype, id, out var radio))
            return false;

        var icon = GetRadioIcon(prototype, radio.ID);
        if (!prototype.TryIndex<VoiceChannelPrototype>(id!, out var voice))
        {
            info = new VoiceChannelInfo(radio.LocalizedName, radio.Color, icon, false);
            return true;
        }

        info = new VoiceChannelInfo(voice.LocalizedName, radio.Color, GetJobIcon(prototype, voice.Icon) ?? icon, true);
        return true;
    }

    /// <summary>
    /// As <see cref="TryGetInfo"/>, but an unknown channel gets its id as the name.
    /// </summary>
    public static VoiceChannelInfo GetInfo(IPrototypeManager prototype, string id)
    {
        return TryGetInfo(prototype, id, out var info) ? info : new VoiceChannelInfo(id, Color.LightGray, null, false);
    }

    /// <summary>
    /// Several channels in one text, for what is sent on more than one at once. One channel is just its id.
    /// </summary>
    public static string Join(IEnumerable<string> channels)
    {
        return string.Join(Separator, channels);
    }

    /// <summary>
    /// The first channel in a text made by <see cref="Join"/>.
    /// </summary>
    public static string? GetFirst(string? text)
    {
        return text?.Split(Separator)[0];
    }

    /// <summary>
    /// The names of the channels in a text made by <see cref="Join"/>, or false if none of them is known.
    /// </summary>
    public static bool TryGetNames(IPrototypeManager prototype, string? text, out string names)
    {
        var known = new List<string>();
        foreach (var id in (text ?? string.Empty).Split(Separator))
        {
            if (TryGetInfo(prototype, id, out var info))
                known.Add(info.Name);
        }

        names = string.Join(" + ", known);
        return known.Count > 0;
    }

    /// <summary>
    /// Fills <paramref name="channels"/> with each radio channel followed by its voice-only channels in their order.
    /// </summary>
    public static void AddWithVoiceOnly(
        IPrototypeManager prototype,
        IEnumerable<ProtoId<RadioChannelPrototype>> radioChannels,
        List<string> channels)
    {
        var inside = new List<VoiceChannelPrototype>();
        foreach (var radio in radioChannels)
        {
            if (!channels.Contains(radio.Id))
                channels.Add(radio.Id);

            inside.Clear();
            foreach (var voice in prototype.EnumeratePrototypes<VoiceChannelPrototype>())
            {
                if (voice.Parent == radio && !channels.Contains(voice.ID))
                    inside.Add(voice);
            }

            inside.Sort((a, b) =>
            {
                var order = a.Order.CompareTo(b.Order);
                return order != 0 ? order : string.CompareOrdinal(a.ID, b.ID);
            });

            foreach (var voice in inside)
            {
                channels.Add(voice.ID);
            }
        }
    }

    /// <summary>
    /// Reads an ear setting. A value that means nothing is both ears.
    /// </summary>
    public static VoiceEar ToEar(int value)
    {
        return value is >= (int) VoiceEar.Left and <= (int) VoiceEar.Off ? (VoiceEar) value : VoiceEar.Both;
    }

    private static SpriteSpecifier? GetRadioIcon(IPrototypeManager prototype, string radioChannel)
    {
        return prototype.TryIndex<VoiceRadioIconPrototype>(radioChannel, out var icon)
            ? GetJobIcon(prototype, icon.Icon) ?? icon.Sprite
            : null;
    }

    private static SpriteSpecifier? GetJobIcon(IPrototypeManager prototype, ProtoId<JobIconPrototype>? id)
    {
        return prototype.TryIndex(id, out var icon) ? icon.Icon : null;
    }
}
