// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Chemistry.EntitySystems;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Printed organs hold less nutriment than real ones. They must still have every solution of the real ones, or lungs couldn't hold air.
/// </summary>
public sealed class PrintedOrgansTest : GameTest
{
    [TestCase("BioSynthHeart", "OrganHumanHeart")]
    [TestCase("BioSynthLiver", "OrganHumanLiver")]
    [TestCase("BioSynthLungs", "OrganHumanLungs")]
    [TestCase("BioSynthEyes", "OrganHumanEyes")]
    public async Task TheyHaveTheSolutionsOfRealOnes(string printed, string real)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var solutions = Server.EntMan.System<SharedSolutionContainerSystem>();
            string[] Names(string proto)
                => solutions.EnumerateSolutions(Server.EntMan.SpawnAtPosition(proto, map.GridCoords)).Select(s => s.Name!).Order().ToArray();

            Assert.That(Names(printed), Is.EqualTo(Names(real)));
        });
    }
}
