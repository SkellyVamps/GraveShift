// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Fluids.Components;
using Content.Shared.Forensics.Components;
using Content.Shared.Forensics.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Forensics;

/// <summary>
/// Checks that DNA evidence keeps the time it was left: in copied blood, in bled puddles, on forensics components and
/// in the text the forensic scanner shows.
/// </summary>
[TestFixture, TestOf(typeof(ForensicsSystem)), TestOf(typeof(SharedForensicScannerSystem)), TestOf(typeof(DnaData))]
public sealed class DnaFreshnessTest : GameTest
{
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId Item = "Crowbar";
    private static readonly ProtoId<ReagentPrototype> Blood = "Blood";

    private const string Dna = "ACGTACGTACGTACGT";
    private const string OtherDna = "TTTTGGGGCCCCAAAA";

    [SidedDependency(Side.Server)] private ForensicsSystem _forensics = default!;
    [SidedDependency(Side.Server)] private BloodstreamSystem _bloodstream = default!;

    private static List<TimeSpan> SpillTimes(Solution solution)
    {
        return solution.Contents
            .SelectMany(reagent => reagent.Reagent.EnsureReagentData())
            .OfType<DnaData>()
            .Select(data => data.Freshness)
            .ToList();
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("Copying or splitting a solution keeps the spill time of the blood in it.")]
    public void CopiedBloodKeepsItsSpillTime()
    {
        var spilledAt = TimeSpan.FromSeconds(90);
        var solution = new Solution();
        solution.AddReagent(new ReagentId(Blood, [new DnaData { DNA = Dna, Freshness = spilledAt }]), 10);

        Assert.That(SpillTimes(solution), Is.EqualTo(new[] { spilledAt }), "Adding the blood lost its spill time.");
        Assert.That(SpillTimes(solution.Clone()), Is.EqualTo(new[] { spilledAt }), "A copy lost the spill time.");

        var part = solution.SplitSolution(4);
        Assert.That(SpillTimes(part), Is.EqualTo(new[] { spilledAt }), "The part split off lost the spill time.");
        Assert.That(SpillTimes(solution), Is.EqualTo(new[] { spilledAt }), "The remainder lost the spill time.");

        var rest = solution.SplitSolution(solution.Volume);
        Assert.That(SpillTimes(rest), Is.EqualTo(new[] { spilledAt }), "Taking everything lost the spill time.");
    }

    [Test]
    [Description("A puddle left by bleeding carries the bleeder's DNA with the time it was spilled.")]
    public async Task BledPuddleIsStamped()
    {
        await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var human = SSpawnAtPosition(Human, TestMap.GridCoords);
            var dna = SComp<DnaComponent>(human).DNA;
            Assert.That(dna, Is.Not.Null);

            var now = SGameTiming.CurTime;
            Assert.That(now, Is.GreaterThan(TimeSpan.Zero));
            Assert.That(_bloodstream.TryBleedOut(human, 5), Is.True);

            var found = new List<(string, TimeSpan)>();
            var puddles = SEntMan.EntityQueryEnumerator<PuddleComponent, TransformComponent>();
            while (puddles.MoveNext(out var uid, out _, out var xform))
            {
                if (xform.MapID == TestMap.MapId)
                    found.AddRange(_forensics.GetSolutionsDNA(uid));
            }

            Assert.That(found, Does.Contain((dna!, now)), "The puddle does not hold the bleeder's DNA stamped with the spill time.");
        });
    }

    [Test]
    [Description("A forensics component keeps one entry per DNA string, with the newest time; an unknown time becomes now.")]
    public async Task OneEntryPerDna()
    {
        await Server.WaitAssertion(() =>
        {
            var item = SSpawn(Item);
            var comp = SEntMan.EnsureComponent<ForensicsComponent>(item);
            comp.DNAs.Clear();

            _forensics.AddDna(comp, Dna, TimeSpan.FromSeconds(10));
            _forensics.AddDna(comp, Dna, TimeSpan.FromSeconds(5));
            Assert.That(comp.DNAs, Is.EquivalentTo(new[] { (Dna, TimeSpan.FromSeconds(10)) }), "An older time replaced a newer one.");

            _forensics.AddDna(comp, Dna, TimeSpan.FromSeconds(20));
            Assert.That(comp.DNAs, Is.EquivalentTo(new[] { (Dna, TimeSpan.FromSeconds(20)) }), "A newer time did not replace the older one.");

            var now = SGameTiming.CurTime;
            Assert.That(now, Is.GreaterThan(TimeSpan.Zero));
            _forensics.AddDna(comp, OtherDna);
            Assert.That(comp.DNAs,
                Is.EquivalentTo(new[] { (Dna, TimeSpan.FromSeconds(20)), (OtherDna, now) }),
                "DNA with no known time was not stamped with the current time.");
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("The scanner shows whole seconds or whole minutes since the DNA was left, and no age when it is not known.")]
    public void ScannerLineShowsTheAge()
    {
        var leftAt = TimeSpan.FromMinutes(3);

        Assert.That(SharedForensicScannerSystem.FormatDnaLine(Dna, TimeSpan.Zero, TimeSpan.FromHours(2)), Is.EqualTo(Dna));

        var seconds = SharedForensicScannerSystem.FormatDnaLine(Dna, leftAt, leftAt + TimeSpan.FromSeconds(42));
        Assert.That(seconds, Is.EqualTo($"{Dna} 42 seconds ago"));

        // 125 minutes: the old text showed "5 minutes ago" because it used the minutes hand of the clock.
        var minutes = SharedForensicScannerSystem.FormatDnaLine(Dna, leftAt, leftAt + TimeSpan.FromMinutes(125));
        Assert.That(minutes, Is.EqualTo($"{Dna} 125 minutes ago"));

        // A client clock slightly behind the server must not show a negative age.
        var early = SharedForensicScannerSystem.FormatDnaLine(Dna, leftAt, leftAt - TimeSpan.FromSeconds(1));
        Assert.That(early, Is.EqualTo($"{Dna} 0 seconds ago"));
    }
}
