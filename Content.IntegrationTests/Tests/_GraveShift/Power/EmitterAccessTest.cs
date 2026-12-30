// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Access;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Interaction;
using Content.Shared.Lock;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Power;

/// <summary>
/// Emitters and the A.P.E. ask for access each time somebody switches them, and nobody can switch a locked emitter.
/// </summary>
[TestFixture, TestOf(typeof(NetworkPoweredAmmoProviderSystem))]
public sealed class EmitterAccessTest : GameTest
{
    [Test]
    [TestCase("Emitter", false, "Engineering", true)]
    [TestCase("Emitter", false, null, false)]
    [TestCase("Emitter", true, "Engineering", false)]
    [TestCase("MachineAPE", false, "Research", true)]
    [TestCase("MachineAPE", false, null, false)]
    public async Task OnlyAccessSwitchesIt(string machine, bool locked, string? access, bool switches)
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var entMan = Server.EntMan;
            var uid = entMan.SpawnAtPosition(machine, map.GridCoords);
            var user = entMan.SpawnAtPosition("MobHuman", map.GridCoords);
            entMan.System<SharedTransformSystem>().AnchorEntity(uid);
            if (access != null)
            {
                entMan.EnsureComponent<AccessComponent>(user);
                Assert.That(entMan.System<SharedAccessSystem>().TrySetTags(user, new ProtoId<AccessLevelPrototype>[] { access }));
            }

            if (locked)
                entMan.System<LockSystem>().Lock(uid, null);

            var power = entMan.System<PowerStateSystem>();
            Assert.That(power.GetWorkingState(uid), Is.False);
            entMan.EventBus.RaiseLocalEvent(uid, new ActivateInWorldEvent(user, uid, true));
            Assert.That(power.GetWorkingState(uid), Is.EqualTo(switches));
        });
    }
}
