// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Server._GraveShift.Discord.Ahelp;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Which parts of a message from staff on Discord only staff may read.
/// </summary>
[TestFixture]
[TestOf(typeof(AhelpLines))]
public sealed class AhelpLinesTest
{
    // In the expected text, "S:" is for staff and "P:" for the player, and "|" stands between parts.
    [TestCase("hello", "P:hello")]
    [TestCase("  hello\r\nthere\n\n", "P:hello\nthere")]
    [TestCase("// secret", "S:secret")]
    [TestCase("//secret", "S:secret")]
    [TestCase("   // secret", "S:secret")]
    [TestCase("> // secret", "S:secret")]
    [TestCase(">>> //secret", "S:secret")]
    [TestCase("\u200B//secret", "S:secret")]
    [TestCase("/\u200B/ secret", "S:secret")]
    [TestCase("// first\nhello", "S:first|P:hello")]
    [TestCase("hello\n// last", "P:hello|S:last")]
    [TestCase("one\n// two\n// three\nfour", "P:one|S:two\nthree|P:four")]
    [TestCase("// see https://example.com // here", "S:see https://example.com // here")]
    [TestCase("see https://example.com/a//b", "P:see https://example.com/a//b")]
    [TestCase("1/2 and/or", "P:1/2 and/or")]
    [TestCase("> a quote", "P:> a quote")]
    [TestCase("", "")]
    [TestCase(" \n\u200B\n", "")]
    public void Splits(string text, string expected)
    {
        var parts = AhelpLines.Split(text);
        Assert.That(parts, Is.Not.Null);
        Assert.That(string.Join('|', parts!.Select(p => (p.AdminOnly ? "S:" : "P:") + p.Text)), Is.EqualTo(expected));
    }

    [TestCase("hello // secret")]
    [TestCase("hello //secret")]
    [TestCase("hello// secret")]
    [TestCase("hello//")]
    [TestCase("**// secret**")]
    [TestCase("||//secret||")]
    [TestCase("- // secret")]
    [TestCase("hello /\u200B/ secret")]
    [TestCase("//")]
    [TestCase("// one\n//\nsecret")]
    [TestCase("fine\nhello // secret\nfine")]
    public void Refuses(string text)
    {
        Assert.That(AhelpLines.Split(text), Is.Null);
    }
}
