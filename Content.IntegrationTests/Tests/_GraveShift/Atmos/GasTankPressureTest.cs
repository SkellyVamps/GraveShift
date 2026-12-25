// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Atmos.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Atmos;

/// <summary>
/// A tank filled above its own limit bursts a few seconds after it spawns, on whoever carries it.
/// </summary>
[TestOf(typeof(GasTankComponent))]
public sealed class GasTankPressureTest : GameTest
{
    // Meant to burst: the bombs of administrators and tests.
    private const string Bomb = "MaxCap";

    private const string PlasmamanTank = "DoubleEmergencyPlasmaTankFilled";

    [Test]
    [RunOnSide(Side.Server)]
    [Description("No gas tank starts with more pressure than it withstands.")]
    public void FilledTanksHold()
    {
        var checkedPlasmamanTank = false;
        using (Assert.EnterMultipleScope())
        {
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>().Where(proto => !Pair.IsTestPrototype(proto)))
            {
                if (proto.ID.StartsWith(Bomb, StringComparison.Ordinal)
                    || !proto.TryComp<GasTankComponent>(out var tank, SEntMan.ComponentFactory))
                    continue;

                checkedPlasmamanTank |= proto.ID == PlasmamanTank;
                Assert.That(tank.Air.Pressure, Is.LessThanOrEqualTo(tank.Overpressure), $"{proto.ID} bursts by itself.");
            }
        }

        Assert.That(checkedPlasmamanTank, Is.True, $"{PlasmamanTank} was not checked.");
    }
}
