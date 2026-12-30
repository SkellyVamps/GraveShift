// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Chat.UI;
using Content.Client.UserInterface.Controls;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CCVar;
using Content.Shared.Chat;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Chat;

/// <summary>
/// The name above a speech bubble comes as a link. It has to be shown, and it must not catch clicks meant for the game.
/// </summary>
[TestFixture, TestOf(typeof(FancyTextSpeechBubble))]
public sealed class SpeechBubbleNameTest : GameTest
{
    [Test]
    public async Task TheBubbleShowsTheNameOfTheSpeaker()
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(Client.ResolveDependency<IConfigurationManager>().GetCVar(CCVars.ChatEnableFancyBubbles), Is.True);

            const string wrapped = "[BubbleHeader][textlink=\"Urist McHands\" entity=\"1\"][/BubbleHeader] says, "
                                   + "[BubbleContent]hello [textlink=\"fake\" link=\"fake\"][/BubbleContent]";
            var message = new ChatMessage(ChatChannel.Local, "hello", wrapped, NetEntity.Invalid, null);
            var bubble = new FancyTextSpeechBubble(message, EntityUid.Invalid, "sayBox");

            var links = Descendants(bubble).OfType<TextLinkLabel>().ToArray();
            Assert.That(links.Select(link => link.Text), Is.EqualTo(new[] { "Urist McHands" }));
            Assert.That(links[0].Visible, Is.True);
            Assert.That(links[0].MouseFilter, Is.EqualTo(Control.MouseFilterMode.Ignore));
        });
    }

    /// <summary>
    /// The colour of Runechat depends on this name. Without it, it would show the colour of whoever hides behind a voice mask.
    /// </summary>
    [TestCase("[textlink=\"Urist McHands\" entity=\"1\"]")]
    [TestCase("[bold]Urist McHands[/bold]")]
    public void RunechatKnowsTheNameThatWasSent(string header)
    {
        var message = new ChatMessage(ChatChannel.Local, "hello", $"[BubbleHeader]{header}[/BubbleHeader] says", NetEntity.Invalid, null);
        Assert.That(RunechatSpeechBubble.GetSpeakerName(message), Is.EqualTo("Urist McHands"));
    }

    private static IEnumerable<Control> Descendants(Control control)
        => control.Children.SelectMany(child => Descendants(child).Prepend(child));
}
