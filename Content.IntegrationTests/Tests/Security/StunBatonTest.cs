#nullable enable
using System;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Security;

[TestFixture]
public sealed class StunBatonTests : InteractionTest
{
    private static readonly EntProtoId StunBatonProtoId = "Stunbaton";
    private static readonly EntProtoId HumanProtoId = "MobHuman";

    // If you are rebalancing stun batons you will have to change this number.
    private const int NumberOfHitsToStun = 3; // GraveShift - only used by the harmbaton test now

    [SidedDependency(Side.Server)] private readonly SharedBatterySystem _battery = default!;

    // GraveShift - official's MeleeBatteryHitsLeftComponent gives the charge per hit, Goob's
    // StaminaDamageOnHitRequiresChargeComponent.LightAttackChargeMultiplier makes light attacks use more charges.
    private (float ChargePerUse, int UsesPerLightAttack) GetBatonChargeUse(NetEntity baton)
    {
        var chargePerUse = Comp<MeleeBatteryHitsLeftComponent>(baton).HitPowerCost;
        var usesPerLightAttack = TryComp<StaminaDamageOnHitRequiresChargeComponent>(baton, out var requiresCharge)
            ? (int) MathF.Round(requiresCharge.LightAttackChargeMultiplier)
            : 1;

        return (chargePerUse, usesPerLightAttack);
    }

    // GraveShift - Goob's stun baton works differently from official's: a light attack deals
    // LightAttackDamageMultiplier times the stamina damage, uses LightAttackChargeMultiplier charges,
    // and knocks the target down after a short delay (DelayedKnockdownOnHit) instead of after several hits.
    [Test]
    [Description("Checks that an activated stun baton stuns the target")]
    public async Task StunBatonTest()
    {
        // Prevent the test mob from suffocating.
        await AddAtmosphere();
        await AddGravity(); // GraveShift - official cancels knockdowns while weightless

        // Spawn a stun baton in the player's hands and turn it on.
        var baton = await PlaceInHands(StunBatonProtoId, enableToggleable: true);
        var sBaton = ToServer(baton);
        var staminaOnHit = Comp<StaminaDamageOnHitComponent>(baton);
        var batonStaminaDamage = staminaOnHit.Damage * staminaOnHit.LightAttackDamageMultiplier;
        var (chargeUsePerHit, usesPerHit) = GetBatonChargeUse(baton);
        var batonIntialCharges = _battery.GetRemainingUses(sBaton, chargeUsePerHit);
        var batonMaxCharges = _battery.GetMaxUses(sBaton, chargeUsePerHit);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(batonMaxCharges, Is.GreaterThan(0), "Stun baton had no charges.");
            Assert.That(batonIntialCharges, Is.EqualTo(batonMaxCharges), "Stun baton was not fully charged when spawned.");
        }

        // Spawn a target mob.
        await SpawnTarget(HumanProtoId);
        var standingStateComp = Comp<StandingStateComponent>();
        var staminaComp = Comp<StaminaComponent>();
        Entity<DamageableComponent> mob = (STarget.Value, Comp<DamageableComponent>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(HasComp<KnockedDownComponent>(), Is.False, "Target mob spawned knocked down.");
            Assert.That(standingStateComp.Standing, Is.True, "Target mob was not standing when spawned.");
            Assert.That(mob.Comp.TotalDamage, Is.EqualTo(FixedPoint2.Zero), "Target mob spawned with damage.");
            Assert.That(staminaComp.StaminaDamage, Is.Zero, "Target mob spawned with stamina damage.");
        }

        // Melee attack.
        await SetCombatMode(true);
        await RunSeconds(2); // Weapon cooldown.
        await AttemptLightAttack();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mob.Comp.TotalDamage, Is.EqualTo(FixedPoint2.Zero), "Activated stun baton caused damage.");
            Assert.That(staminaComp.StaminaDamage, Is.EqualTo(batonStaminaDamage), "Target mob did not take the correct amount of stamina damage.");
            Assert.That(_battery.GetRemainingUses(sBaton, chargeUsePerHit), Is.EqualTo(batonMaxCharges - usesPerHit), "Stun baton did not use the right charge when used.");
        }

        // The knockdown lands after a delay.
        await RunSeconds(3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(HasComp<KnockedDownComponent>(), Is.True, "Target mob was not knocked down after the stun baton hit.");
            Assert.That(standingStateComp.Standing, Is.False, "Target mob was not downed after the stun baton hit.");
            Assert.That(mob.Comp.TotalDamage, Is.EqualTo(FixedPoint2.Zero), "Activated stun baton caused damage.");
        }
    }

    [Test]
    [Description("Checks that a deactivated stun baton does not stun the target")]
    public async Task HarmBatonTest()
    {
        // Prevent the test mob from suffocating.
        await AddAtmosphere();
        await AddGravity(); // GraveShift - official cancels knockdowns while weightless

        // Spawn a stun baton in the player's hands without turning it on.
        var baton = await PlaceInHands(StunBatonProtoId, enableToggleable: false);
        var sBaton = ToServer(baton);
        var (chargeUsePerHit, _) = GetBatonChargeUse(baton);
        var batonIntialCharges = _battery.GetRemainingUses(sBaton, chargeUsePerHit);
        var batonMaxCharges = _battery.GetMaxUses(sBaton, chargeUsePerHit);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(batonMaxCharges, Is.GreaterThan(0), "Stun baton had no charges.");
            Assert.That(batonIntialCharges, Is.EqualTo(batonMaxCharges), "Stun baton was not fully charged when spawned.");
        }

        // Spawn a target mob.
        await SpawnTarget(HumanProtoId);
        var standingStateComp = Comp<StandingStateComponent>();
        var staminaComp = Comp<StaminaComponent>();
        Entity<DamageableComponent> mob = (STarget.Value, Comp<DamageableComponent>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(HasComp<KnockedDownComponent>(), Is.False, "Target mob spawned knocked down.");
            Assert.That(HasComp<StunnedComponent>(), Is.False, "Target mob spawned stunned.");
            Assert.That(standingStateComp.Standing, Is.True, "Target mob was not standing when spawned.");
            Assert.That(mob.Comp.TotalDamage, Is.EqualTo(FixedPoint2.Zero), "Target mob spawned with damage.");
            Assert.That(staminaComp.StaminaDamage, Is.Zero, "Target mob spawned with stamina damage.");
        }

        // Attack until the target would be stunned if the baton was activated.
        await SetCombatMode(true);
        for (var i = 0; i < NumberOfHitsToStun; i++)
        {
            await RunSeconds(2); // Weapon cooldown.
            await AttemptLightAttack();
        }

        // Check all components to see if we are stunned now.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(HasComp<KnockedDownComponent>(), Is.False, "Target mob was knocked down from harmbaton attacks.");
            Assert.That(HasComp<StunnedComponent>(), Is.False, "Target mob was stunned from harmbaton attacks.");
            Assert.That(standingStateComp.Standing, Is.True, "Target mob was downed from harmbaton attacks.");
            Assert.That(mob.Comp.TotalDamage, Is.GreaterThan(FixedPoint2.Zero), "Deactivated stun baton did not cause damage.");
            Assert.That(_battery.GetRemainingUses(sBaton, chargeUsePerHit), Is.EqualTo(batonMaxCharges), "Stun baton lost charge while deactivated.");
        }
    }

    [Test]
    [Description("Checks that missing attack with a stun baton does not cost any charge")]
    public async Task StunBatonMissTest()
    {
        // Spawn a stun baton in the player's hands and turn it on.
        var baton = await PlaceInHands(StunBatonProtoId, enableToggleable: true);
        var sBaton = ToServer(baton);
        var batteryComp = Comp<BatteryComponent>(baton);
        var batonIntialCharge = _battery.GetCharge(sBaton);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(batonIntialCharge, Is.GreaterThan(0), "Stun baton had no charge.");
            Assert.That(batonIntialCharge, Is.EqualTo(batteryComp.MaxCharge), "Stun baton was not fully charged when spawned.");
        }

        // Missing melee attack.
        await SetCombatMode(true);
        await RunSeconds(2); // Weapon cooldown.
        await AttemptLightAttackMiss();

        var batonNewCharge = _battery.GetCharge(sBaton);
        Assert.That(batonNewCharge, Is.EqualTo(batonIntialCharge), "Stun baton lost charge when missing an attack.");
    }
}
