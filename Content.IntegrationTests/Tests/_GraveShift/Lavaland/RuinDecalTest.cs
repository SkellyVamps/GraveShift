// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Lavaland.Procedural.Systems;
using Content.Shared._Lavaland.Procedural.Prototypes;
using Content.Shared.Decals;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Lavaland;

/// <summary>
/// The floor markings of a ruin have to come along when the ruin becomes a part of the planet.
/// </summary>
[TestFixture, TestOf(typeof(LavalandSystem))]
public sealed class RuinDecalTest : GameTest
{
    private static readonly ProtoId<LavalandGridRuinPrototype>[] Ruins = ["Graveyard", "RougeAI", "Hunter"];

    [SidedDependency(Side.Server)] private ChunkEntitySystem _chunks = default!;
    [SidedDependency(Side.Server)] private LavalandSystem _lavaland = default!;
    [SidedDependency(Side.Server)] private MapLoaderSystem _loader = default!;
    [SidedDependency(Side.Server)] private SharedMapSystem _maps = default!;

    [Test, TestCaseSource(nameof(Ruins))]
    public async Task DecalsMoveToThePlanet(ProtoId<LavalandGridRuinPrototype> ruinId)
    {
        await Server.WaitAssertion(() =>
        {
            var offset = new Vector2i(70, -45);
            _maps.CreateMap(out var loading);
            var planet = _maps.CreateMap(out _);
            var planetGrid = SEntMan.AddComponent<MapGridComponent>(planet);

            var ruin = SProtoMan.Index(ruinId);
            Assert.That(ruin.PatchToPlanet, Is.True);
            Assert.That(_loader.TryLoadGrid(loading, ruin.Path, out var grid), Is.True);

            var before = Decals(grid!.Value);
            Assert.That(before, Is.Not.Empty);

            _lavaland.PatchToPlanet(grid.Value, (planet, planetGrid), offset);

            Assert.That(SEntMan.Deleted(grid.Value), Is.True);
            Assert.That(Decals(planet), Is.EquivalentTo(before.Select(decal => decal with { Position = decal.Position + offset })));

            _maps.DeleteMap(loading);
            SEntMan.DeleteEntity(planet);
        });
    }

    private List<Marking> Decals(EntityUid grid)
    {
        var result = new List<Marking>();
        foreach (var chunk in _chunks.GetChunks(grid))
        {
            if (SEntMan.TryGetComponent<DecalChunkComponent>(chunk, out var decals))
            {
                result.AddRange(decals.Decals.Values.Select(decal =>
                    new Marking(decal.Id, decal.Coordinates, decal.Color, decal.Angle, decal.ZIndex, decal.Cleanable)));
            }
        }

        return result;
    }

    private sealed record Marking(string Id, Vector2 Position, Color? Color, Angle Angle, int ZIndex, bool Cleanable);
}
