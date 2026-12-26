// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.VoiceChat;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// Where the moving bars of someone who talks are drawn. New sound starts at the right edge for the right ear, at the
/// left edge for the left ear, and in the middle, to both sides, for both ears.
/// </summary>
public static class VoiceBarLayout
{
    public readonly record struct Span(float Left, float Right)
    {
        public bool Empty => Right <= Left;
    }

    /// <summary>
    /// The place of one column. The second span is only used for both ears.
    /// </summary>
    /// <param name="ear">The ear the voice is heard in.</param>
    /// <param name="near">How far the newer side of the column has moved from where the bars start.</param>
    /// <param name="far">The same for its older side.</param>
    /// <param name="width">The width there is to draw in.</param>
    public static (Span First, Span Second) GetColumn(VoiceEar ear, float near, float far, float width)
    {
        switch (ear)
        {
            case VoiceEar.Right:
                return (Clamp(width - far, width - near, width), default);
            case VoiceEar.Left:
                return (Clamp(near, far, width), default);
            default:
                var center = width / 2f;
                return (Clamp(center - far, center - near, width), Clamp(center + near, center + far, width));
        }
    }

    private static Span Clamp(float left, float right, float width)
    {
        return new Span(Math.Clamp(left, 0f, width), Math.Clamp(right, 0f, width));
    }
}
