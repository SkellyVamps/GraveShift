// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Client.Popups;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Zombies;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Zombies;

/// <summary>
/// The message that everybody around sees when somebody turns into a zombie.
/// </summary>
[TestOf(typeof(ZombieSystem))]
public sealed class ZombieMessageTest : GameTest
{
    private const string Human = "MobHuman";

    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly MetaDataSystem _meta = default!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = default!;

    public override PoolSettings PoolSettings => new() { Connected = true };

    [Test]
    [Description("It says the name that others knew, also of somebody who hides their face.")]
    [TestCase(false)]
    [TestCase(true)]
    public async Task TheMessageSaysWho(bool masked)
    {
        var map = await Pair.CreateTestMap();
        EntityUid victim = default;
        await Server.WaitAssertion(() =>
        {
            Server.PlayerMan.SetAttachedEntity(ServerSession!, SSpawnAtPosition(Human, map.GridCoords), true);
            victim = SSpawnAtPosition(Human, map.GridCoords);
            _meta.SetEntityName(victim, "Urist McBitten");
            if (masked)
                Assert.That(_inventory.TryEquip(victim, SSpawnAtPosition("ClothingMaskGas", map.GridCoords), "mask", silent: true, force: true));
        });
        await RunTicksSync(5);

        var name = string.Empty;
        await Server.WaitAssertion(() =>
        {
            name = Identity.Name(victim, SEntMan);
            Assert.That(name == "Urist McBitten", Is.EqualTo(!masked), name);
            _zombies.ZombifyEntity(victim);
        });
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var shown = CEntMan.System<PopupSystem>().WorldLabels.Select(label => label.Text).ToList();
            Assert.That(shown, Has.Some.Contains($"{name} turned into a zombie!").IgnoreCase);
        });
        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, null, true));
    }
}
