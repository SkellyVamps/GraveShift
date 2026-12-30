// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Weapons.Melee;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The client knows the same limbs as the server when it joins late, when somebody comes back into sight, and after a
/// wrong guess of its own.
/// </summary>
public sealed class LimbSightTest : LimbGameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [SidedDependency(Side.Client)] private readonly SharedBodySystem _clientBodies = default!;
    [SidedDependency(Side.Client)] private readonly SharedHandsSystem _clientHands = default!;
    [SidedDependency(Side.Client)] private readonly SharedMeleeWeaponSystem _clientMelee = default!;
    [SidedDependency(Side.Client)] private readonly SpriteSystem _clientSprites = default!;
    [SidedDependency(Side.Server)] private readonly SharedMeleeWeaponSystem _melee = default!;

    [Test]
    public async Task JoinedLate()
    {
        await Prepare();
        await Client.ExecuteCommand("disconnect");
        await Pair.ReallyBeIdle();
        var (whole, hurt, arm) = await SpawnBoth();
        await JoinAgain();
        await Check(whole, "whole");
        await Check(hurt, "without an arm");
        await CheckArm(arm);
    }

    [Test]
    public async Task OutOfSightAndBack()
    {
        var (whole, hurt, arm) = await SpawnBoth();
        await RunUntilSynced();
        await RunTicksSync(5);
        await Check(whole, "new");
        var item = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            item = SEntMan.SpawnAtPosition(Item, Coords);
            Assert.That(Hands.TryPickupAnyHand(whole, item));
        });
        await RunTicksSync(5);

        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(whole, Coords.Offset(new Vector2(500, 0))));
        await RunTicksSync(30);
        await Server.WaitPost(() =>
        {
            Wounds.AmputateWoundableSafely(Bodies.GetParentPartOrNull(Limb(whole, TargetBodyPart.LeftLeg))!.Value, Limb(whole, TargetBodyPart.LeftLeg), amputateChildrenSafely: true);
        });
        await RunTicksSync(5);
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(whole, Coords));
        await RunTicksSync(30);
        await Check(whole, "back in sight");
        await Client.WaitAssertion(() => Assert.That(_clientHands.EnumerateHeld(ToClientUid(whole)), Is.EqualTo(new[] { ToClientUid(item) })));
        await CheckArm(arm);
        await Check(hurt, "without an arm");
    }

    [Test]
    public async Task WrongGuessIsUndone()
    {
        var (whole, hurt, arm) = await SpawnBoth();
        await RunUntilSynced();
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CGameTiming.InPrediction, Is.True);
            var body = ToClientUid(whole);
            var limb = _clientBodies.GetBodyChildrenOfType(body, BodyPartType.Arm).First().Id;
            var place = _clientBodies.GetParentPartAndSlotOrNull(limb)!.Value;
            Assert.That(_clientBodies.DetachPart(place.Parent, place.Slot, limb), Is.True, "take off");
            Assert.That(_clientBodies.GetBodyChildren(body).Count(), Is.EqualTo(9));
        });
        await RunTicksSync(10);
        await Check(whole, "arm taken off by a guess");

        await Client.WaitAssertion(() =>
        {
            var chest = _clientBodies.GetRootPartOrNull(ToClientUid(hurt))!.Value;
            Assert.That(_clientBodies.AttachPart(chest, "left arm", ToClientUid(arm)), Is.True, "put on");
            Assert.That(_clientBodies.GetBodyChildren(ToClientUid(hurt)).Count(), Is.EqualTo(11));
        });
        await RunTicksSync(10);
        await Check(hurt, "arm put on by a guess");
        await CheckArm(arm);
    }

    [Test]
    [Description("The client counts on the strength of an augment too, also when it joins late.")]
    public async Task AugmentsWork()
    {
        var (body, _, _) = await SpawnBoth();
        var weapon = EntityUid.Invalid;
        var strength = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            strength = Install("AugmentStrength", TargetBodyPart.LeftArm);
            var power = Install("AugmentPowerCellSlot", TargetBodyPart.Chest);
            Assert.That(SEntMan.System<ItemSlotsSystem>().TryInsert(power, "cell_slot", SEntMan.SpawnAtPosition("PowerCellMedium", Coords), null));
            weapon = Hold(body, HandLocation.Right);
        });
        await RunTicksSync(5);
        await CheckDamage("switched off", false);
        await Server.WaitAssertion(() => Assert.That(SEntMan.System<ItemToggleSystem>().TryActivate(strength)));
        await RunTicksSync(5);
        await CheckDamage("switched on", true);
        await Client.ExecuteCommand("disconnect");
        await Pair.ReallyBeIdle();
        await JoinAgain();
        await CheckDamage("joined late", true);
        await Server.WaitAssertion(() => Assert.That(Bodies.RemoveOrgan(strength)));
        await RunTicksSync(5);
        await CheckDamage("taken out", false);

        EntityUid Install(string prototype, TargetBodyPart target)
        {
            var augment = SEntMan.SpawnAtPosition(prototype, Coords);
            var slot = BodyLayoutAccess.OwnSlot(SEntMan, augment);
            Assert.That(Bodies.TryCreateOrganSlot(Limb(body, target), slot, out _));
            Assert.That(Bodies.InsertOrgan(Limb(body, target), augment, slot));
            return augment;
        }

        async Task CheckDamage(string context, bool stronger)
        {
            var expected = FixedPoint2.Zero;
            await Server.WaitAssertion(() =>
            {
                expected = _melee.GetDamage(weapon, body).GetTotal();
                Assert.That(expected, stronger ? Is.GreaterThan(_melee.GetDamage(weapon, weapon).GetTotal()) : Is.EqualTo(_melee.GetDamage(weapon, weapon).GetTotal()), context);
            });
            await Client.WaitAssertion(() => Assert.That(_clientMelee.GetDamage(ToClientUid(weapon), ToClientUid(body)).GetTotal(), Is.EqualTo(expected), context));
        }
    }

    [Test]
    [Description("The blood of a hand or foot is drawn on the arm or leg it hangs on, on the body and on a severed arm or leg.")]
    public async Task BloodOfHandsAndFeet()
    {
        var (body, _, _) = await SpawnBoth();
        await RunTicksSync(5);
        await Server.WaitPost(() =>
        {
            Hit(body, TargetBodyPart.RightHand, "Slash", 14);
            Hit(body, TargetBodyPart.LeftFoot, "Slash", 14);
        });
        await RunTicksSync(5);
        await Bleed();

        await OffAndOn(TargetBodyPart.RightHand, "RArm", false);
        await OffAndOn(TargetBodyPart.LeftFoot, "LLeg", false);
        await OffAndOn(TargetBodyPart.RightArm, "RArm", true);
        await OffAndOn(TargetBodyPart.LeftLeg, "LLeg", true);

        // Bleeding stops very soon by itself and changes the picture each time.
        async Task Bleed()
        {
            await Server.WaitPost(() =>
            {
                var query = SEntMan.AllEntityQueryEnumerator<BleedInflicterComponent>();
                while (query.MoveNext(out var uid, out var wound))
                {
                    wound.IsBleeding = true;
                    wound.BleedingAmountRaw = 5;
                    wound.Scaling = 1;
                    wound.ScalingStartsAt = TimeSpan.FromHours(5);
                    wound.ScalingFinishesAt = TimeSpan.FromHours(6);
                    SEntMan.Dirty(uid, wound);
                }
            });
            await RunTicksSync(5);
        }

        async Task OffAndOn(TargetBodyPart target, string layer, bool shownOnLimb)
        {
            var limb = EntityUid.Invalid;
            var parent = EntityUid.Invalid;
            var slot = "";
            await Server.WaitAssertion(() =>
            {
                limb = Limb(body, target);
                (parent, slot) = Bodies.GetParentPartAndSlotOrNull(limb)!.Value;
                Assert.That(Bodies.DetachPart(parent, slot, limb));
            });
            await RunTicksSync(5);
            await Bleed();
            if (shownOnLimb)
                await CheckBlood(limb, layer, $"{target} off");
            await Server.WaitAssertion(() => Assert.That(Bodies.AttachPart(parent, slot, limb)));
            await RunTicksSync(5);
            await CheckBlood(body, layer, $"{target} back on");
        }

        async Task CheckBlood(EntityUid shownOn, string layer, string context)
        {
            await Client.WaitAssertion(() =>
            {
                var sprite = (ToClientUid(shownOn), CEntMan.GetComponent<SpriteComponent>(ToClientUid(shownOn)));
                Assert.That(_clientSprites.LayerMapTryGet(sprite, $"{layer}Bleeding", out var index, false), $"{context}: {layer}");
                Assert.That(_clientSprites.TryGetLayer(sprite, index, out var found, false) && found.Visible, $"{context}: {layer}");
            });
        }
    }

    private async Task<(EntityUid Whole, EntityUid Hurt, EntityUid Arm)> SpawnBoth()
    {
        if (Coords == default)
            await Prepare();
        EntityUid whole = default, hurt = default, arm = default;
        await Server.WaitPost(() =>
        {
            if (ServerSession is { AttachedEntity: null } session)
                Server.PlayerMan.SetAttachedEntity(session, SEntMan.SpawnAtPosition("MobObserver", Coords));
            else if (ServerSession?.AttachedEntity is { } own)
                SEntMan.System<SharedTransformSystem>().SetCoordinates(own, Coords);
            whole = SpawnMob(Human);
            hurt = SpawnMob(Human);
            arm = Limb(hurt, TargetBodyPart.LeftArm);
            var place = Bodies.GetParentPartAndSlotOrNull(arm)!.Value;
            Assert.That(Bodies.DetachPart(place.Parent, place.Slot, arm)); // with its hand
        });
        return (whole, hurt, arm);
    }

    private async Task JoinAgain()
    {
        await Client.Connect(Server);
        await Pair.ReallyBeIdle();
        // On a busy computer joining takes longer than that.
        await RunUntilSynced();
        await RunTicksSync(15);
    }

    private async Task Check(EntityUid body, string context)
    {
        await Client.WaitAssertion(() => Assert.Multiple(() =>
        {
            var client = ToClientUid(body);
            var limbs = Bodies.GetBodyChildren(body).Select(limb => limb.Id).ToList();
            Assert.That(_clientBodies.GetBodyChildren(client).Select(limb => limb.Id), Is.EqualTo(limbs.Select(ToClientUid)), $"{context}: limbs");
            Assert.That(_clientBodies.GetBodyOrgans(client).Select(o => o.Id), Is.EqualTo(Bodies.GetBodyOrgans(body).Select(o => ToClientUid(o.Id))), $"{context}: organs");
            Assert.That(_clientHands.EnumerateHands(client), Is.EqualTo(Hands.EnumerateHands(body)), $"{context}: hands");
            foreach (var limb in limbs)
            {
                Assert.That(LimbTestAccess.BodyOf(CEntMan, ToClientUid(limb)), Is.EqualTo(client), $"{context}: body");
                Assert.That(LimbTestAccess.WoundChildren(CEntMan, ToClientUid(limb)), Is.EquivalentTo(LimbTestAccess.WoundChildren(SEntMan, limb).Select(ToClientUid)), $"{context}: wounds");
            }
        }));
    }

    private async Task CheckArm(EntityUid arm)
    {
        await Client.WaitAssertion(() =>
        {
            Assert.That(LimbTestAccess.BodyOf(CEntMan, ToClientUid(arm)), Is.Null);
            Assert.That(_clientBodies.GetBodyPartChildren(ToClientUid(arm)).Select(l => l.Id), Is.EqualTo(Bodies.GetBodyPartChildren(arm).Select(l => ToClientUid(l.Id))));
        });
    }
}
