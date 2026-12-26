// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common.Weapons.Ranged;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Antag;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Item;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// How far shots stray at each level of Marksmanship, and which guns the skill leaves alone.
/// </summary>
[TestOf(typeof(SharedCrewSkillsSystem))]
public sealed class CrewSkillGunTest : CrewSkillGameTest
{
    private const string Pistol = "WeaponPistolMk58";
    private const string PistolBullet = "BulletPistol";
    private const string Buckshot = "PelletShotgunSpread";
    private const string Mech = "MechRipley";

    /// <summary>
    /// Two shots of one gun in one tick have the same luck, so this is only for rounding.
    /// </summary>
    private const double Close = 0.0001;

    [SidedDependency(Side.Server)] private IGameTiming _timing = default!;
    [SidedDependency(Side.Server)] private SharedGunSystem _guns = default!;
    [SidedDependency(Side.Server)] private VehicleSystem _vehicles = default!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private ServerAntagSelectionSystem _antag = default!;

    private EntityUid _mind;
    private EntityUid _user;

    private async Task UsePenalties()
    {
        await IgnoreSmallCrew();
        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
    }

    /// <summary>
    /// Someone in a human body, in a round where penalties apply.
    /// </summary>
    private async Task MakeShooter()
    {
        await UsePenalties();
        (_, _mind) = await Join("Visitor");
        await Look(true);
        await Server.WaitAssertion(() =>
        {
            // The species of a test player is random. A human gives the same result every time.
            _user = SSpawnAtPosition("MobHuman", SEntMan.GetComponent<TransformComponent>(Body(_mind)).Coordinates);
            Minds.TransferTo(_mind, _user);
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(_user), Is.True);
        });
    }

    private void SetLevel(CrewSkillLevel level)
    {
        Skills.AdminSetLevel(_mind, Marksmanship, level, "test");
    }

    /// <summary>
    /// What everything on a shooter makes of the angle of an aim.
    /// </summary>
    private static float Aim(IEntityManager entities, EntityUid shooter, EntityUid gun, double angle = 1)
    {
        entities.GetComponent<GunComponent>(gun).CurrentAngle = Angle.FromDegrees(angle);
        var ev = new GetRecoilModifiersEvent { Gun = gun, User = shooter };
        entities.EventBus.RaiseLocalEvent(shooter, ev);
        return ev.Modifier;
    }

    /// <summary>
    /// What everything on a shooter makes of the width of a fan of pellets.
    /// </summary>
    private static double Fan(IEntityManager entities, EntityUid shooter, EntityUid gun)
    {
        var ev = new GunGetAmmoSpreadEvent(Angle.FromDegrees(10), gun, shooter);
        entities.EventBus.RaiseLocalEvent(shooter, ref ev);
        return ev.Spread.Degrees / 10;
    }

    /// <summary>
    /// Fires a gun as it is after sustained fire. Returns how far each projectile strays from the aim, in degrees.
    /// </summary>
    private List<double> Shoot(EntityUid gun, EntityUid? shooter, string ammo)
    {
        var comp = SEntMan.GetComponent<GunComponent>(gun);
        comp.CurrentAngle = comp.MaxAngleModified;
        comp.LastFire = _timing.CurTime;

        var before = Projectiles().Select(shot => shot.Uid).ToHashSet();
        var from = SEntMan.GetComponent<TransformComponent>(gun).Coordinates;
        // Far away, because stations lie at large coordinates: rounding those would show in the angle to a near target.
        var to = from.Offset(new System.Numerics.Vector2(100f, 0f));
        var aim = (_transform.ToMapCoordinates(to).Position - _transform.ToMapCoordinates(from).Position).ToAngle();
        var bullet = SSpawnAtPosition(ammo, from);
        _guns.Shoot((gun, comp), bullet, from, to, out _, shooter);

        var shots = Projectiles().Where(shot => !before.Contains(shot.Uid)).ToList();
        Assert.That(shots, Is.Not.Empty, $"{SEntMan.ToPrettyString(gun)} did not shoot.");
        var strays = shots.Select(shot => Angle.ShortestDistance(aim, shot.Velocity.ToAngle()).Degrees).ToList();

        foreach (var (uid, _) in shots)
        {
            SDeleteNow(uid);
        }

        return strays;
    }

    private List<(EntityUid Uid, System.Numerics.Vector2 Velocity)> Projectiles()
    {
        var found = new List<(EntityUid, System.Numerics.Vector2)>();
        var query = SEntMan.EntityQueryEnumerator<ProjectileComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out _, out var physics))
        {
            found.Add((uid, physics.LinearVelocity));
        }

        return found;
    }

    private double Width(EntityUid gun, EntityUid? shooter)
    {
        var strays = Shoot(gun, shooter, Buckshot);
        Assert.That(strays, Has.Count.GreaterThan(1), "Buckshot is one projectile, so this proves nothing.");
        return strays.Max() - strays.Min();
    }

    [Test]
    [Description("Real shots of a pistol, a rifle and a sniper rifle: 30% wider when Unfamiliar, and the same as for someone without skills at every other level.")]
    public async Task MeasuredAim()
    {
        await MakeShooter();
        await Server.WaitAssertion(() =>
        {
            var creature = SpawnBody("MobHuman");
            var total = 0d;

            using (Assert.EnterMultipleScope())
            {
                foreach (var (prototype, ammo) in new[]
                         {
                             (Pistol, PistolBullet), ("WeaponRifleAk", "BulletLightRifle"), ("WeaponSniperMosin", "BulletLightRifle"),
                         })
                {
                    // Each gun has its own luck. With several of them one straight shot does no harm.
                    for (var i = 0; i < 5; i++)
                    {
                        var gun = SpawnBody(prototype);
                        var today = Shoot(gun, creature, ammo).Single();
                        var most = SEntMan.GetComponent<GunComponent>(gun).MaxAngleModified.Degrees / 2;
                        Assert.That(Math.Abs(today), Is.AtMost(most + Close), $"{prototype} strays further than its prototype says.");
                        total += Math.Abs(today);

                        foreach (var level in Enum.GetValues<CrewSkillLevel>())
                        {
                            SetLevel(level);
                            var expected = level == CrewSkillLevel.Unfamiliar ? today * 1.3 : today;
                            Assert.That(Shoot(gun, _user, ammo).Single(), Is.EqualTo(expected).Within(Close), $"{prototype}, {level}");
                        }

                        SDeleteNow(gun);
                    }
                }

                Assert.That(total, Is.GreaterThan(1), "No shot strayed, so this proves nothing.");
            }
        });
    }

    [Test]
    [Description("Real buckshot: the fan is 30% wider when Unfamiliar, once, on top of what the gun does to it. Aiming does not change it.")]
    [TestCase("WeaponShotgunDoubleBarreled", 9)]
    [TestCase("WeaponShotgunSawn", 21)]
    public async Task MeasuredPellets(string prototype, double today)
    {
        await MakeShooter();
        await Server.WaitAssertion(() =>
        {
            var gun = SpawnBody(prototype);

            using (Assert.EnterMultipleScope())
            {
                foreach (var level in Enum.GetValues<CrewSkillLevel>())
                {
                    SetLevel(level);
                    var expected = level == CrewSkillLevel.Unfamiliar ? today * 1.3 : today;
                    Assert.That(Width(gun, _user), Is.EqualTo(expected).Within(0.001), $"{level}");
                }

                Assert.That(Width(gun, SpawnBody("MobHuman")), Is.EqualTo(today).Within(0.001), "Someone without skills");
                Assert.That(Width(gun, null), Is.EqualTo(today).Within(0.001), "Nobody");
                Assert.That(Width(gun, gun), Is.EqualTo(today).Within(0.001), "A gun that shoots by itself counts its own spread twice.");
            }
        });
    }

    [Test]
    [Description("A mech shoots as well as its pilot, and an empty one as before.")]
    public async Task MechGuns()
    {
        await MakeShooter();
        await Server.WaitAssertion(() =>
        {
            var mech = SpawnBody(Mech);
            var rifle = SpawnBody("WeaponMechCombatUltraRifle");
            var shotgun = SpawnBody("WeaponMechCombatShotgun");
            var drill = SpawnBody("WeaponMechIndustrialKineticAccelerator");
            SetLevel(CrewSkillLevel.Unfamiliar);

            var straight = Shoot(rifle, mech, PistolBullet).Single();
            var narrow = Width(shotgun, mech);
            Assert.That(_vehicles.TryEnter(mech, _user), Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Aim(SEntMan, mech, rifle), Is.EqualTo(1.3f).Within(0.0001f));
                Assert.That(Shoot(rifle, mech, PistolBullet).Single(), Is.EqualTo(straight * 1.3).Within(Close));
                Assert.That(Width(shotgun, mech), Is.EqualTo(narrow * 1.3).Within(0.001));
                Assert.That(Aim(SEntMan, mech, drill), Is.EqualTo(1f), "The mining gun of a mech has a penalty.");

                foreach (var level in new[] { CrewSkillLevel.Familiar, CrewSkillLevel.Skilled, CrewSkillLevel.Expert })
                {
                    SetLevel(level);
                    Assert.That(Aim(SEntMan, mech, rifle), Is.EqualTo(1f), $"{level}");
                    Assert.That(Fan(SEntMan, mech, shotgun), Is.EqualTo(1).Within(Close), $"{level}");
                }

                SetLevel(CrewSkillLevel.Unfamiliar);
                Assert.That(_vehicles.TryExit(mech), Is.True);
                Assert.That(Aim(SEntMan, mech, rifle), Is.EqualTo(1f), "The pilot left.");
                Assert.That(Fan(SEntMan, mech, shotgun), Is.EqualTo(1).Within(Close), "The pilot left.");
            }
        });
    }

    [Test]
    [Description("Tools, toys, wands and the nail gun have no penalty and give no message. Neither have the guns of ships, turrets and creatures.")]
    public async Task NotRealGuns()
    {
        await MakeShooter();
        await Server.WaitAssertion(() =>
        {
            SetLevel(CrewSkillLevel.Unfamiliar);

            using (Assert.EnterMultipleScope())
            {
                foreach (var prototype in new[]
                         {
                             "WeaponProtoKineticAccelerator", "WeaponProtoKineticShotgun", "WeaponPlasmaCutter", "WeaponSuperPlasmaCutter",
                             "WeaponPistolCHIMP", "WeaponParticleDecelerator", "WeaponGrapplingGun", "SyringeGun", "RapidSyringeGun",
                             "WeaponWaterPistol", "RevolverCapGun", "WeaponRifleFoam", "WeaponSprayNozzle", "FirefighterNozzle",
                             "LauncherCreamPie", "WeaponStaffHealing", "WeaponWandFireball", "HolyClaymore", "WeaponNailgun",
                         })
                {
                    var gun = SpawnBody(prototype);
                    Assert.That(SEntMan.HasComponent<CrewSkillToolGunComponent>(gun), Is.True, $"{prototype} is not marked.");
                    AssertNoPenalty(gun, prototype);
                }

                // The upgrade that makes one shoot adds the gun later.
                Assert.That(SEntMan.HasComponent<CrewSkillToolGunComponent>(SpawnBody("WeaponCrusher")), Is.True);

                // A glockroach can be picked up and is an item, the others are not.
                foreach (var (prototype, item) in new[] { ("ShuttleGunDuster", false), ("WeaponTurretSyndicate", false), ("MobGlockroach", true) })
                {
                    var gun = SpawnBody(prototype);
                    Assert.That(SEntMan.HasComponent<ItemComponent>(gun), Is.EqualTo(item), prototype);
                    AssertNoPenalty(gun, prototype);
                    Assert.That(Aim(SEntMan, gun, gun), Is.EqualTo(1f), $"{prototype} by itself");
                    SDeleteNow(gun);
                }

                var pistol = SpawnBody(Pistol);
                Assert.That(Aim(SEntMan, _user, pistol, 0), Is.EqualTo(1f), "A gun that does not stray at all");
                Assert.That(Skills.NotifyPenalty(_user, Marksmanship), Is.True, "The player was told about a penalty that did not matter.");

                foreach (var prototype in new[] { Pistol, "WeaponDisabler", "WeaponShotgunSawn" })
                {
                    var gun = SpawnBody(prototype);
                    Assert.That(Aim(SEntMan, _user, gun), Is.EqualTo(1.3f).Within(0.0001f), prototype);
                    Assert.That(Fan(SEntMan, _user, gun), Is.EqualTo(1.3).Within(Close), prototype);
                }
            }
        });
    }

    [Test]
    [Description("Bows stray 30% further when Unfamiliar, like guns, and as before at every other level.")]
    [TestCase("BowImprovised")]
    [TestCase("BowHardlight")]
    public async Task Bows(string prototype)
    {
        await MakeShooter();
        await Server.WaitAssertion(() =>
        {
            var bow = SpawnBody(prototype);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.HasComponent<CrewSkillToolGunComponent>(bow), Is.False, "The bow is marked as a tool.");

                foreach (var level in Enum.GetValues<CrewSkillLevel>())
                {
                    SetLevel(level);
                    if (level != CrewSkillLevel.Unfamiliar)
                    {
                        AssertNoPenalty(bow, $"{level}");
                        continue;
                    }

                    Assert.That(Aim(SEntMan, _user, bow), Is.EqualTo(1.3f).Within(0.0001f));
                    Assert.That(Fan(SEntMan, _user, bow), Is.EqualTo(1.3).Within(Close));
                }
            }
        });
    }

    private void AssertNoPenalty(EntityUid gun, string what)
    {
        Assert.That(Aim(SEntMan, _user, gun), Is.EqualTo(1f), what);
        Assert.That(Fan(SEntMan, _user, gun), Is.EqualTo(1).Within(Close), what);
    }

    [Test]
    [Description("A shot with a penalty tells the player, one without does not.")]
    public async Task PlayerIsTold()
    {
        await MakeShooter();
        await Server.WaitAssertion(() =>
        {
            var gun = SpawnBody(Pistol);
            SetLevel(CrewSkillLevel.Unfamiliar);
            Assert.That(Skills.HasPenalty(_user, Marksmanship), Is.True);
            Shoot(gun, _user, PistolBullet);
            // Whoever was told just now is not told again.
            Assert.That(Skills.NotifyPenalty(_user, Marksmanship), Is.False, "The player was not told.");
        });
    }

    [Test]
    [Description("The cap gun that fires real bullets is a real gun, although it is based on the toy.")]
    public async Task FakeCapGun()
    {
        await MakeShooter();
        await Server.WaitAssertion(() =>
        {
            var gun = SpawnBody("RevolverCapGunFake");
            SetLevel(CrewSkillLevel.Unfamiliar);

            using (Assert.EnterMultipleScope())
            {
                AssertNoPenalty(SpawnBody("RevolverCapGun"), "The toy");
                Assert.That(Aim(SEntMan, _user, gun), Is.EqualTo(1.3f).Within(0.0001f));
                Assert.That(Fan(SEntMan, _user, gun), Is.EqualTo(1.3).Within(Close));
                Assert.That(Skills.NotifyPenalty(_user, Marksmanship), Is.False, "The player was not told.");
            }

            SetLevel(CrewSkillLevel.Familiar);
            AssertNoPenalty(gun, "Familiar");
        });
    }

    [Test]
    [Description("A chosen antagonist shoots without a penalty, whatever their job.")]
    public async Task ChosenAntagonist()
    {
        await UsePenalties();
        var (session, mind) = await Join(Passenger);
        await Look(true);
        var gun = EntityUid.Invalid;
        var before = 0f;
        var fan = 0d;

        await Server.WaitAssertion(() =>
        {
            gun = SpawnBody(Pistol);
            before = Aim(SEntMan, Body(mind), gun);
            fan = Fan(SEntMan, Body(mind), gun);
            _antag.ForceMakeAntag<TraitorRuleComponent>(session, "Traitor");
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Skills.HasHiddenTraining(mind), Is.True, "Not chosen, so this proves nothing.");
            using (Assert.EnterMultipleScope())
            {
                // The arms of some species change the aim too.
                Assert.That(before / Aim(SEntMan, Body(mind), gun), Is.EqualTo(1.3f).Within(0.0001f));
                Assert.That(fan / Fan(SEntMan, Body(mind), gun), Is.EqualTo(1.3).Within(Close));
            }
        });
    }

    [Test]
    [Description("The player's own client works out the same spread as the server, on foot and in a mech.")]
    public async Task ClientAgrees()
    {
        await UsePenalties();
        _mind = await JoinAs(ServerSession!, "Visitor");
        await Look(true);
        var pistol = EntityUid.Invalid;
        var cutter = EntityUid.Invalid;
        var mech = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            _user = Body(_mind);
            pistol = SpawnBody(Pistol);
            cutter = SpawnBody("WeaponPlasmaCutter");
            mech = SpawnBody(Mech);
        });

        await Compare(_user, 1.3f);
        await Server.WaitAssertion(() => Assert.That(_vehicles.TryEnter(mech, _user), Is.True));
        await Compare(mech, 1.3f);
        return;

        async Task Compare(EntityUid shooter, float unfamiliar)
        {
            var normal = 0f;
            foreach (var level in new[] { CrewSkillLevel.Familiar, CrewSkillLevel.Unfamiliar, CrewSkillLevel.Expert })
            {
                var expected = level == CrewSkillLevel.Unfamiliar ? unfamiliar : 1f;
                var aim = 0f;
                await Server.WaitAssertion(() =>
                {
                    SetLevel(level);
                    aim = Aim(SEntMan, shooter, pistol);
                    if (level == CrewSkillLevel.Familiar)
                        normal = aim;

                    Assert.That(aim, Is.EqualTo(expected * normal).Within(0.0001f), $"{level}");
                    Assert.That(Fan(SEntMan, shooter, pistol), Is.EqualTo(expected).Within(Close), $"{level}");
                });
                await RunTicksSync(10);

                await Client.WaitAssertion(() =>
                {
                    var user = ToClientUid(shooter);
                    using (Assert.EnterMultipleScope())
                    {
                        Assert.That(Aim(CEntMan, user, ToClientUid(pistol)), Is.EqualTo(aim).Within(0.0001f), $"The client disagrees at {level}.");
                        Assert.That(Fan(CEntMan, user, ToClientUid(pistol)), Is.EqualTo(expected).Within(Close), $"The client disagrees at {level}.");
                        Assert.That(Aim(CEntMan, user, ToClientUid(cutter)), Is.EqualTo(normal).Within(0.0001f), "The client gives a tool a penalty.");
                    }
                });
            }
        }
    }
}
