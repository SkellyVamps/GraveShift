#nullable enable
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Power.EntitySystems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Chemistry;

[TestOf(typeof(RiggableSystem))]
public sealed class RiggableTest : InteractionTest
{
    private const string TestPlasmaSyringe = "TestPlasmaSyringe";
    private const string TestMilkSyringe = "TestMilkSyringe";
    private static readonly EntProtoId HumanProtoId = "MobHuman";
    private static readonly EntProtoId BatteryProto = "PowerCellSmall";
    private static readonly EntProtoId FlashlightProto = "EmptyFlashlightLantern";
    private static readonly EntProtoId StunbatonProto = "Stunbaton";
    private static readonly ProtoId<ReagentPrototype> PlasmaReagent = "Plasma";
    private static readonly ProtoId<ReagentPrototype> MilkReagent = "Milk";


    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: entity
  parent: PrefilledSyringe
  id: {TestPlasmaSyringe}
  components:
  - type: Solution
    solution:
      reagents:
      - ReagentId: {PlasmaReagent}
        Quantity: 15

- type: entity
  parent: PrefilledSyringe
  id: {TestMilkSyringe}
  components:
  - type: Solution
    solution:
      reagents:
      - ReagentId: {MilkReagent}
        Quantity: 15
";

    [Test]
    [TestCase(TestPlasmaSyringe, ExpectedResult = true)]
    [TestCase(TestMilkSyringe, ExpectedResult = false)]
    [Description("Gives the player a power cell, injects it with different solutions and tests the rigged cell in a flashlight")]
    public async Task<bool> RigBatteryTest(string syringe)
    {
        await AddAtmosphere();
        await SpawnTarget(HumanProtoId);

        var mob = SEntity<DamageableComponent>(STarget.Value);
        Assert.That(mob.Comp.TotalDamage, Is.EqualTo(FixedPoint2.Zero),
            "Player spawned with damage.");

        var battery = await SpawnTarget(BatteryProto);

        // Rig the cell
        await PlaceInHands(syringe);
        await Interact();

        // Put it into a flashlight
        await Pickup(battery);
        await SpawnTarget(FlashlightProto);
        await Interact();
        await RunTicks(5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.Null,
                "Battery did not get inserted into the flashlight.");
            Assert.That(mob.Comp.TotalDamage, Is.EqualTo(FixedPoint2.Zero),
                "Player received damage before flashlight activation.");
        }

        // Turn the flashlight on and observe the result
        await Activate();
        await RunTicks(5);

        if (mob.Comp.TotalDamage > FixedPoint2.Zero)
        {
            // Flashlight exploded
            AssertDeleted(battery);
            return true;
        }
        else
        {
            // Nothing happened
            return false;
        }
    }

    [Test]
    [Description("Gives the player an activated stunbaton and tests that it explodes immediately on plasma injection")]
    public async Task RigActivatedTest()
    {
        await AddAtmosphere();
        await SpawnTarget(HumanProtoId);

        var mob = SEntity<DamageableComponent>(STarget.Value);
        Assert.That(mob.Comp.TotalDamage, Is.EqualTo(FixedPoint2.Zero),
            "Player spawned with damage.");

        // GraveShift - PlaceInHands deletes the held item, so the old version deleted the baton and injected
        // the plasma into the target mob instead. Put the baton on the floor next to the mob and inject it there.
        var baton = await SpawnTarget(StunbatonProto);
        await Server.WaitPost(() => Assert.That(SEntMan.System<Content.Shared.Item.ItemToggle.ItemToggleSystem>().TryActivate(ToServer(baton))));
        await RunTicks(1);

        Assert.That(Comp<ItemToggleComponent>(baton).Activated, Is.True, "Stunbaton did not activate");

        // Rig the baton
        await PlaceInHands(TestPlasmaSyringe);
        await Interact();

        await RunTicks(5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mob.Comp.TotalDamage, Is.GreaterThan(FixedPoint2.Zero), "Rigged stunbaton did not explode?");
            AssertDeleted(baton);
        }
    }
}
