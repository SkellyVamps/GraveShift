// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._ES.Interaction.ForcedFacing;
using Content.Shared.CombatMode;
using Content.Shared.MouseRotator;
using Content.Shared.Movement.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.ForcedFacing;

/// <summary>
/// Deleting a mob that is in combat mode, or is being made to face something, must not add components to it
/// while it is being deleted. A Debug build asserts on that, which took a server down at a round restart.
/// </summary>
/// <remarks>
/// A Release build has no such assert, so the test does not wait for an exception: it listens for the
/// component being added to an entity that is already terminating.
/// </remarks>
[TestOf(typeof(ESForcedFacingSystem))]
public sealed class ForcedFacingDeletionTest : GameTest
{
    private static readonly EntProtoId Human = "MobHuman";

    [SidedDependency(Side.Server)] private SharedCombatModeSystem _combat = default!;
    [SidedDependency(Side.Server)] private ESForcedFacingSystem _forcedFacing = default!;

    [Test]
    [Description("A mob in combat mode with an active forced facing is deleted without anything being added to it on the way out.")]
    public async Task DeletingFacingMobAddsNothing([Values] bool queued)
    {
        var map = await Pair.CreateTestMap();
        var added = new List<string>();

        void OnAdded(AddedComponentEventArgs args)
        {
            var uid = args.BaseArgs.Owner;
            if (SEntMan.TryGetComponent(uid, out MetaDataComponent meta) && meta.EntityLifeStage >= EntityLifeStage.Terminating)
                added.Add($"{args.BaseArgs.Component.GetType().Name} on {SEntMan.ToPrettyString(uid)}");
        }

        EntityUid mob = default;
        await Server.WaitAssertion(() =>
        {
            mob = SSpawnAtPosition(Human, map.GridCoords);

            // Combat mode gives the mob its mouse rotator, as for a player who toggles it.
            _combat.SetInCombatMode(mob, true);
            Assert.That(SEntMan.HasComponent<MouseRotatorComponent>(mob), Is.True, "Combat mode gave no mouse rotator.");

            // And the mob is being made to face something, as while a do-after or a facing window is open.
            SEntMan.EnsureComponent<ESForcedFacingComponent>(mob);
            _forcedFacing.RefreshNoRotateOnMove(mob);
            Assert.That(SEntMan.HasComponent<NoRotateOnMoveComponent>(mob), Is.True);
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            SEntMan.ComponentAdded += OnAdded;
            try
            {
                if (queued)
                    SEntMan.QueueDeleteEntity(mob);
                else
                    Assert.DoesNotThrow(() => SEntMan.DeleteEntity(mob));
            }
            finally
            {
                if (!queued)
                    SEntMan.ComponentAdded -= OnAdded;
            }
        });

        if (queued)
        {
            await RunTicksSync(3);
            await Server.WaitPost(() => SEntMan.ComponentAdded -= OnAdded);
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(mob), Is.False, "The mob was not deleted.");
            Assert.That(added, Is.Empty, "Components were added to an entity while it was being deleted.");
        });
    }

    [Test]
    [Description("Asked to refresh an entity that is being deleted or is gone, the system does nothing.")]
    public async Task RefreshOnDeletedEntityDoesNothing()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var mob = SSpawnAtPosition(Human, map.GridCoords);
            SEntMan.DeleteEntity(mob);
            Assert.DoesNotThrow(() => _forcedFacing.RefreshNoRotateOnMove(mob));
            Assert.DoesNotThrow(() => _forcedFacing.RefreshNoRotateOnMove(EntityUid.Invalid));
        });
    }
}
