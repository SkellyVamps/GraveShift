// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Sheetlets;
using Content.Goobstation.Client.Lobby;
using Content.Goobstation.UIKit.UserInterface.Lobby;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Maths;
using Robust.Shared.Reflection;

namespace Content.IntegrationTests.Tests._GraveShift.Stylesheets;

/// <summary>
/// Style rules that are equally specific have to win in the same way at each start of the client.
/// </summary>
[TestOf(typeof(BaseStylesheet))]
public sealed class SheetletOrderTest : GameTest
{
    [SidedDependency(Side.Client)] private IReflectionManager _reflection = default!;
    [SidedDependency(Side.Client)] private IStylesheetManager _styles = default!;
    [SidedDependency(Side.Client)] private IUserInterfaceManager _ui = default!;

    [Test]
    public async Task TheOrderDoesNotDependOnReflection()
    {
        await Client.WaitAssertion(() =>
        {
            var found = _reflection.FindTypesWithAttribute<CommonSheetletAttribute>().OrderBy(type => type.Name).ToList();
            var ordered = BaseStylesheet.OrderSheetlets(found).ToList();

            Assert.That(ordered, Has.Count.EqualTo(found.Count));
            Assert.That(BaseStylesheet.OrderSheetlets(Enumerable.Reverse(found)), Is.EqualTo(ordered));
            Assert.That(ordered.IndexOf(typeof(HullSheetlet)), Is.GreaterThan(ordered.IndexOf(typeof(ButtonSheetlet<>))));
        });
    }

    [Test]
    public async Task TheLobbyButtonsKeepTheirOwnColour()
    {
        await Client.WaitAssertion(() =>
        {
            foreach (var style in new[] { HullStyleClasses.Plate, HullStyleClasses.Tab, HullStyleClasses.ReadyArt, HullStyleClasses.SaveArt })
            {
                var button = new Button { Text = "x", Stylesheet = _styles.SheetNanotrasen };
                button.AddStyleClass(style);
                _ui.RootControl.AddChild(button);
                try
                {
                    button.ForceRunStyleUpdate();
                    Assert.That(button.TryGetStyleProperty<Color>(Control.StylePropertyModulateSelf, out var colour), Is.True, style);
                    Assert.That(colour, Is.EqualTo(Color.White), style);
                }
                finally
                {
                    button.Orphan();
                }
            }
        });
    }
}
