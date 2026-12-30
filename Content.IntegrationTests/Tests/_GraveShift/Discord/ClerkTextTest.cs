// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.Discord.Core;

namespace Content.IntegrationTests.Tests._GraveShift.Discord;

/// <summary>
/// Text on its way between Discord and the game.
/// </summary>
[TestFixture]
[TestOf(typeof(ClerkText))]
public sealed class ClerkTextTest
{
    private static readonly Dictionary<ulong, string> Names = new()
    {
        [1] = "Alice",
        [2] = "Staff",
        [3] = "general",
        [4] = "<@1>",
    };

    [TestCase("Hello <@1>, <@!1>, <@&2> in <#3>", "Hello @Alice, @Alice, @Staff in #general")]
    [TestCase("<@4> <@99>", "@<@1> @?", Description = "A name brings in no mention, and an unknown one stays readable.")]
    [TestCase("<:sad_cat:123><a:dance:456>", ":sad_cat::dance:")]
    [TestCase(" one\r\ntwo\nthree\tfour ", "one two three four")]
    [TestCase("[color=red]\\x", "[color=red]\\x", Description = "Escaping is the work of the last step.")]
    [TestCase("1234567890123", "1234567890")]
    [TestCase("123456789\U0001F600", "123456789", Description = "A double sign is not cut in half.")]
    public void ToGame(string text, string expected)
    {
        Assert.That(ClerkText.ToGame(text, Names, expected.StartsWith("123456789") ? 10 : 1000), Is.EqualTo(expected));
    }

    [Test]
    [Description("Nothing turns the writing around, hides or beeps.")]
    public void RemovesInvisibleSigns()
    {
        const string text = "a\u202Eb\u200Bc\u0007d\u2066e";
        Assert.That(ClerkText.ToGame(text, Names, 1000), Is.EqualTo("abcde"));
        Assert.That(ClerkText.ToDiscord(text), Is.EqualTo("abcde"));
    }

    [TestCase("Just a name, 5 of 9.", "Just a name, 5 of 9.")]
    [TestCase("**bold** _it_ ~~no~~ `code` ||spoiler||", @"\*\*bold\*\* \_it\_ \~\~no\~\~ \`code\` \|\|spoiler\|\|")]
    [TestCase("@everyone <@1> <@&1>", @"\@everyone \<\@1\> \<\@&1\>")]
    [TestCase("[text](https://example.com)", @"\[text\]\(https\:\/\/example.com\)")]
    [TestCase("# big\n- list\n1. one\n> quote", "\\# big\n\\- list\n1\\. one\n\\> quote")]
    [TestCase("a-b 1.5", "a-b 1.5")]
    [TestCase(@"\*", @"\\\*")]
    public void ToDiscord(string text, string expected)
    {
        Assert.That(ClerkText.ToDiscord(text), Is.EqualTo(expected));
    }

    [Test]
    public void CutKeepsSignsWhole()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(ClerkText.Cut("12345", 5), Is.EqualTo("12345"));
            Assert.That(ClerkText.Cut("123456", 5), Is.EqualTo("1234…"));
            Assert.That(ClerkText.Cut(@"123\*56", 5), Is.EqualTo("123…"), "The backslash belongs to the star.");
            Assert.That(ClerkText.Cut(@"12\\56", 5), Is.EqualTo(@"12\\…"), "This one is an escaped backslash.");
            Assert.That(ClerkText.Cut("123\U0001F60056", 5), Is.EqualTo("123…"));
        }
    }

    [Test]
    public void OneLineHasNoBreaks()
    {
        Assert.That(ClerkText.OneLine(" one\r\ntwo\nthree\tfour\u2028five\u0085six\vseven\u202E\n"), Is.EqualTo("one two three four five sixseven"));
    }

    [Test]
    public void SplitLosesNothing()
    {
        var texts = new[]
        {
            string.Join(' ', Enumerable.Range(0, 200)),
            string.Join('\n', Enumerable.Repeat("a line with words", 30)),
            string.Concat(Enumerable.Repeat(@"\*", 100)),
            string.Concat(Enumerable.Repeat("\U0001F600", 100)),
        };
        foreach (var text in texts)
        {
            var pieces = ClerkText.Split(text, 25);
            Assert.That(string.Concat(pieces), Is.EqualTo(text));
            Assert.That(pieces, Has.All.Length.LessThanOrEqualTo(25));
            foreach (var piece in pieces)
            {
                Assert.That(char.IsLowSurrogate(piece[0]), Is.False);
                Assert.That(piece.Reverse().TakeWhile(c => c == '\\').Count() % 2, Is.Zero, "An escaped sign was split.");
            }
        }

        Assert.That(ClerkText.Split(texts[1], 25)[0], Is.EqualTo("a line with words\n"), "Line breaks come first.");
        Assert.That(ClerkText.Split(" \n "), Is.Empty);
    }
}
