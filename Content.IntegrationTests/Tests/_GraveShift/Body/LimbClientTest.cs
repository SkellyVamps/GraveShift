// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Systems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The game of each player has to know the same limbs, hands and links between wounds as the server. The middle of the body
/// as the wounds see it (their root) is left out: today every limb of a new body is its own root there.
/// </summary>
[TestOf(typeof(SharedBodySystem))]
public sealed class LimbClientTest : LimbGameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    [SidedDependency(Side.Client)] private readonly SharedBodySystem _clientBodies = default!;
    [SidedDependency(Side.Client)] private readonly SharedHandsSystem _clientHands = default!;
    [SidedDependency(Side.Client)] private readonly StandingStateSystem _clientStanding = default!;

    [Test]
    [Description("New, with limbs off, and with them back on.")]
    public async Task SameOnTheClient()
    {
        await Prepare();
        EntityUid body = default;
        await Server.WaitPost(() => body = SpawnMob(Human));
        await AssertSame(body, "new");

        foreach (var target in new[] { TargetBodyPart.LeftArm, TargetBodyPart.RightHand, TargetBodyPart.RightLeg, TargetBodyPart.Groin, TargetBodyPart.Head })
        {
            (EntityUid Part, (EntityUid Parent, string Slot) Place)[] branch = [];
            await Server.WaitPost(() =>
            {
                var limb = Limb(body, target);
                branch = Branch(limb).Select(part => (part, Bodies.GetParentPartAndSlotOrNull(part)!.Value)).ToArray();
                Wounds.AmputateWoundableSafely(branch[0].Place.Parent, limb, amputateChildrenSafely: true);
            });
            await AssertSame(body, $"{target} off");
            await Server.WaitAssertion(() =>
            {
                foreach (var (part, place) in branch)
                {
                    Assert.That(Bodies.AttachPart(place.Parent, place.Slot, part), Is.True, $"{target}");
                }
            });
            await AssertSame(body, $"{target} back on");
        }
    }

    private async Task AssertSame(EntityUid body, string context)
    {
        await RunUntilSynced();
        await RunTicksSync(5);
        Assert.Multiple(() =>
        {
            var clientBody = ToClientUid(body);
            var limbs = Bodies.GetBodyChildren(body).Select(limb => limb.Id).ToList();
            Assert.That(_clientBodies.GetBodyChildren(clientBody).Select(limb => limb.Id), Is.EqualTo(limbs.Select(ToClientUid)), $"{context}: limbs");
            foreach (var limb in limbs)
            {
                var name = $"{context}: {SEntMan.ToPrettyString(limb)}";
                var clientLimb = ToClientUid(limb);
                Assert.That(LimbTestAccess.BodyOf(CEntMan, clientLimb), Is.EqualTo(clientBody), $"{name}: body");
                Assert.That(LimbTestAccess.WoundParent(CEntMan, clientLimb), Is.EqualTo(ToClient(LimbTestAccess.WoundParent(SEntMan, limb))), $"{name}: parent");
                Assert.That(LimbTestAccess.WoundChildren(CEntMan, clientLimb), Is.EquivalentTo(LimbTestAccess.WoundChildren(SEntMan, limb).Select(ToClientUid)), $"{name}: children");
            }

            Assert.That(_clientHands.EnumerateHands(clientBody), Is.EqualTo(Hands.EnumerateHands(body)), $"{context}: hands");
            Assert.That(_clientStanding.IsDown(clientBody), Is.EqualTo(Standing.IsDown(body)), $"{context}: lying");
            Assert.That(LimbTestAccess.SpeedOf(CEntMan, clientBody), Is.EqualTo(LimbTestAccess.SpeedOf(SEntMan, body)), $"{context}: speed");
        });
    }

    private EntityUid? ToClient(EntityUid? uid)
    {
        return uid == null ? null : ToClientUid(uid.Value);
    }
}
