// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Explosion.EntitySystems;
using Content.Server.Power.Components;
using Content.Server.Power.EntitySystems; // GraveShift
using Content.Shared.Power.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Random;

namespace Content.Goobstation.Server.WeaponRandomExplode
{
    public sealed partial class WeaponRandomExplodeSystem : EntitySystem
    {
        [Dependency] private IRobustRandom _random = default!;
        [Dependency] private ExplosionSystem _explosionSystem = default!;
        [Dependency] private BatterySystem _battery = default!; // GraveShift

        public override void Initialize()
        {
            base.Initialize();

            SubscribeLocalEvent<WeaponRandomExplodeComponent, ShotAttemptedEvent>(OnShot);
        }

        private void OnShot(EntityUid uid, WeaponRandomExplodeComponent component, ShotAttemptedEvent args)
        {
            if (component.explosionChance <= 0)
                return;

            TryComp<BatteryComponent>(uid, out var battery);
            // GraveShift start - current charge
            if (battery == null)
                return;

            var charge = _battery.GetBatteryCharge((uid, battery));
            if (charge <= 0)
                return;
            // GraveShift end

            if (_random.Prob(component.explosionChance))
            {
                var intensity = 1;
                if (component.multiplyByCharge > 0)
                {
                    intensity = Convert.ToInt32(component.multiplyByCharge * (charge / 100));
                }

                _explosionSystem.QueueExplosion(
                    (EntityUid) uid,
                    typeId: "Default",
                    totalIntensity: intensity,
                    slope: 5,
                    maxTileIntensity: 10);
                QueueDel(uid);
            }
        }
    }
}
