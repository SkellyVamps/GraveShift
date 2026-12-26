// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.Components;
using Content.Shared.Doors.Components;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// Air tight structures stop voice unless they say otherwise, so every door and window has to say how it lets
/// voice through.
/// </summary>
[TestOf(typeof(VoiceAcousticBarrierComponent))]
public sealed class VoiceAcousticPrototypeTest : GameTest
{
    // Secret doors pass for walls, and must not give themselves away.
    private static readonly HashSet<string> SoundsLikeAWall = new() { "SolidSecretDoor", "ReinforcedSecretDoor" };

    private const string BlastDoor = "BlastDoor";

    [Test]
    public async Task EveryAirtightDoorAndWindowHasABarrier()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = SEntMan.ComponentFactory;
            var missing = new List<string>();
            var doors = 0;
            var windows = 0;

            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (Pair.IsTestPrototype(proto) || !proto.TryComp<AirtightComponent>(out _, factory))
                    continue;

                var door = proto.TryComp<DoorComponent>(out _, factory);
                // Some windows lack the tag, so the ID counts too.
                var window = proto.ID.Contains("Window");
                if (proto.TryComp<TagComponent>(out var tags, factory))
                {
                    IReadOnlySet<ProtoId<TagPrototype>> read = tags.Tags;
                    window |= read.Contains("Window");
                }
                var barrier = proto.TryComp<VoiceAcousticBarrierComponent>(out _, factory);

                if (SoundsLikeAWall.Contains(proto.ID))
                {
                    Assert.That(barrier, Is.False, $"{proto.ID} should sound like a wall.");
                    continue;
                }

                if (!door && !window)
                    continue;

                if (door)
                    doors++;
                else
                    windows++;

                if (!barrier)
                    missing.Add(proto.ID);
            }

            Assert.That(missing, Is.Empty, "These doors and windows stop voice like a wall.");
            // Guards against the search itself finding nothing.
            Assert.That(doors, Is.GreaterThan(100));
            Assert.That(windows, Is.GreaterThan(20));

            foreach (var wall in new[] { "WallSolid", "WallReinforced" })
            {
                var proto = SProtoMan.Index<EntityPrototype>(wall);
                Assert.That(proto.TryComp<VoiceAcousticBarrierComponent>(out _, factory), Is.False, wall);
            }

            var blast = SProtoMan.Index<EntityPrototype>(BlastDoor);
            Assert.That(blast.TryComp<VoiceAcousticBarrierComponent>(out var blocks, factory), Is.True);
            Assert.That(blocks!.Blocks, Is.True, "A blast door lets voice through.");
        });
    }
}
