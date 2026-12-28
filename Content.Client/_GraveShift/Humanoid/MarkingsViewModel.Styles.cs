// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;

namespace Content.Client.Humanoid;

// Hair and beard, of which a character has one each and a new one keeps the colour of the one before. And the order of the lists.
public sealed partial class MarkingsViewModel
{
    private static readonly MarkingCategories[] Styles = { MarkingCategories.Hair, MarkingCategories.FacialHair };

    private readonly Dictionary<MarkingCategories, List<Color>> _styleColors = new();

    /// <summary>
    /// For a window that turns to another character: the next hair doesn't get the colour of this one.
    /// </summary>
    public void ForgetStyleColors()
    {
        _styleColors.Clear();
    }

    /// <summary>
    /// The colours of the hair and beard before they change, so that they are still there after somebody was bald.
    /// </summary>
    private void RememberStyleColors()
    {
        foreach (var style in Styles)
        {
            if (GetWornStyle(style) is { MarkingColors.Count: > 0 } worn)
                _styleColors[style] = worn.MarkingColors.ToList();
        }
    }

    /// <summary>
    /// Raised when the lists should put what the character wears first again.
    /// </summary>
    public event Action? OrderOutdated;

    /// <summary>
    /// For a window that shows another character or was opened again. Not after each click, or the markings would jump around.
    /// </summary>
    public void PutWornFirst()
    {
        OrderOutdated?.Invoke();
    }

    private Marking? GetWornStyle(MarkingCategories style)
    {
        foreach (var marking in _markings.Values.SelectMany(layers => layers.Values).SelectMany(markings => markings))
        {
            if (_marking.TryGetMarking(marking, out var prototype) && prototype.MarkingCategory == style)
                return marking;
        }

        return null;
    }

    /// <summary>
    /// The colours for new hair or a new beard: those of the last one, else those of the other of both, else black. Null for all other markings.
    /// </summary>
    private List<Color>? GetStyleColors(MarkingPrototype marking)
    {
        if (!Styles.Contains(marking.MarkingCategory))
            return null;

        RememberStyleColors();
        if (!_styleColors.TryGetValue(marking.MarkingCategory, out var colors))
            colors = _styleColors.Values.FirstOrDefault() ?? new() { Color.Black };

        return Enumerable.Range(0, marking.Sprites.Count).Select(i => colors[Math.Min(i, colors.Count - 1)]).ToList();
    }

    /// <summary>
    /// Puts hair or a beard in the place of the one before. False if there is none, or if it is another kind of marking.
    /// </summary>
    private bool TryReplaceStyle(List<Marking> markings, Marking marking)
    {
        if (!_marking.TryGetMarking(marking, out var prototype) || !Styles.Contains(prototype.MarkingCategory))
            return false;

        var index = markings.FindIndex(other => _marking.TryGetMarking(other, out var worn) && worn.MarkingCategory == prototype.MarkingCategory);
        if (index < 0)
            return false;

        markings[index] = marking;
        return true;
    }
}
