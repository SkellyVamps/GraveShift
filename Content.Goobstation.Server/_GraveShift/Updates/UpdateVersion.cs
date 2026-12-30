// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using System.Text.RegularExpressions;

namespace Content.Goobstation.Server._GraveShift.Updates;

/// <summary>
/// The name of one of our releases, "graveshift-41". It is kept as a number, so whatever has this type can go into a path, an address,
/// an order or a command line. Text from outside only becomes one through <see cref="TryParse"/>.
/// </summary>
public readonly partial record struct UpdateVersion : IComparable<UpdateVersion>
{
    // The scripts allow the same, and also zeros in front, which no release of ours has.
    [GeneratedRegex(@"\Agraveshift-([1-9][0-9]{0,8})\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();

    public int Number { get; }

    public UpdateVersion(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(number, 999_999_999);
        Number = number;
    }

    /// <summary>
    /// Reads a name. Nothing is cleaned: a space or a line break is enough to make it wrong.
    /// </summary>
    public static bool TryParse(string? text, out UpdateVersion version)
    {
        version = default;
        if (text == null || Pattern().Match(text) is not { Success: true } match)
            return false;

        version = new UpdateVersion(int.Parse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture));
        return true;
    }

    /// <inheritdoc cref="TryParse"/>
    public static UpdateVersion? Read(string? text) => TryParse(text, out var version) ? version : null;

    public int CompareTo(UpdateVersion other) => Number.CompareTo(other.Number);

    public static bool operator >(UpdateVersion a, UpdateVersion b) => a.Number > b.Number;
    public static bool operator <(UpdateVersion a, UpdateVersion b) => a.Number < b.Number;
    public static bool operator >=(UpdateVersion a, UpdateVersion b) => a.Number >= b.Number;
    public static bool operator <=(UpdateVersion a, UpdateVersion b) => a.Number <= b.Number;

    public override string ToString() => $"graveshift-{Number.ToString(CultureInfo.InvariantCulture)}";
}
