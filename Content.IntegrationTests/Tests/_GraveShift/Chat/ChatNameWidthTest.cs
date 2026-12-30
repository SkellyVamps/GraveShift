// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Numerics;
using Content.Client.UserInterface.Controls;
using Content.Goobstation.UIKit.UserInterface.Controls;
using Content.IntegrationTests.Fixtures;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._GraveShift.Chat;

/// <summary>
/// The words after a clickable name or an icon in the chat box have to start right behind it. A width that is no number
/// makes the rest of the line disappear.
/// </summary>
[TestFixture, TestOf(typeof(CustomRichTextEntry))]
public sealed class ChatNameWidthTest : GameTest
{
    [Test]
    public async Task TextGoesOnBehindANameOrAnIcon()
    {
        await Client.WaitAssertion(() =>
        {
            // Text has no width in tests, there are no fonts.
            var name = new TextLinkLabel { Text = "Urist McHands", MinWidth = 90 };
            name.Measure(Vector2Helpers.Infinity);
            var icon = new TextureRect { SetWidth = 20, SetHeight = 20 };
            icon.Measure(Vector2Helpers.Infinity);
            var sprite = new StaticSpriteView { SetWidth = 32, SetHeight = 32, Visible = false };
            sprite.Measure(Vector2Helpers.Infinity);

            Assert.Multiple(() =>
            {
                Assert.That(Advance(name), Is.EqualTo(90f));
                Assert.That(Advance(icon), Is.EqualTo(20f));
                Assert.That(Advance(sprite), Is.EqualTo(32f));
            });
        });
    }

    private static float Advance(Control control) => CustomRichTextEntry.GetControlAdvance(control, 1f);
}
