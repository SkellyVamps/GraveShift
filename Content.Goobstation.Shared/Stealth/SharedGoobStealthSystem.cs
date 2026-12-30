// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Stealth.Components;
using Content.Shared.Stealth;
using Content.Shared.Ninja.Components;
using Content.Shared.Ninja.Systems;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Throwing;
using Content.Goobstation.Shared.Slasher.Components;
using Content.Shared.Damage.Systems;

namespace Content.Goobstation.Shared.Stealth;

/// <summary>
/// This handles goobstations additions to stealth system
/// </summary>
public sealed partial class SharedGoobStealthSystem : EntitySystem
{
    [Dependency] private StealthSystem _stealth = default!;
    [Dependency] private SharedNinjaSuitSystem _suit = default!;

    // GraveShift - official's stealth refactor: the cloaked entity carries InStealthComponent (the StealthComponent
    // provider may be on clothing), so the reveal checks run on it. Its RevealOn* flags are cached from the providers.
    public override void Initialize()
    {
        SubscribeLocalEvent<InStealthComponent, MeleeAttackEvent> (OnMeleeAttack);
        SubscribeLocalEvent<InStealthComponent, SelfBeforeGunShotEvent> (OnGunShootAttack);
        SubscribeLocalEvent<InStealthComponent, BeforeDamageChangedEvent>(OnTakeDamage);
        SubscribeLocalEvent<InStealthComponent, BeforeThrowEvent>(OnThrow);
        SubscribeLocalEvent<SlasherIncorporealComponent, MoveEvent>(OnSlasherMove);
    }

    private void OnSlasherMove(EntityUid uid, SlasherIncorporealComponent comp, ref MoveEvent args)
    {
        // Failsafe to stop incorporeal slashers from gaining visibility from movement (Singularity pull)
        if (!comp.IsIncorporeal)
            return;

        if (!TryComp<InStealthComponent>(uid, out var stealth))
            return;

        // Keep stealth at minimum visibility when incorporeal.
        var currentVisibility = _stealth.GetVisibility(uid, stealth);
        if (currentVisibility > stealth.Data.MinVisibility)
            _stealth.SetVisibility(uid, stealth.Data.MinVisibility, stealth);
    }

    private void OnTakeDamage(Entity<InStealthComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (!ent.Comp.RevealOnDamage)
            return;

        if (!args.Damage.AnyPositive()) // being healed does not reveal
            return;

        if (args.Damage.GetTotal() <= ent.Comp.Threshold) //damage needs to be above threshold
            return;

        _stealth.ModifyVisibility(ent.Owner, ent.Comp.Data.MaxVisibility, ent.Comp);
        TryRevealNinja(ent.Owner);
    }

    private void OnMeleeAttack(Entity<InStealthComponent> ent, ref MeleeAttackEvent args)
    {
        if (!ent.Comp.RevealOnAttack)
            return;

        _stealth.ModifyVisibility(ent.Owner, ent.Comp.Data.MaxVisibility, ent.Comp);
        TryRevealNinja(ent.Owner);
    }

    private void OnGunShootAttack(Entity<InStealthComponent> ent, ref SelfBeforeGunShotEvent args)
    {
        if (!ent.Comp.RevealOnAttack)
            return;

        _stealth.ModifyVisibility(ent.Owner, ent.Comp.Data.MaxVisibility, ent.Comp);
        TryRevealNinja(ent.Owner);
    }

    private void OnThrow(Entity<InStealthComponent> ent, ref BeforeThrowEvent args)
    {
        if (!ent.Comp.RevealOnAttack)
            return;

        if (ent.Owner != args.PlayerUid)
            return;

        // Some goida stuff. If a slasher attempts to throw an item it stops them from throwing it BUTTTTT THEY STILL GET REVEALED, so here we are.
        // Slasher
        if (TryComp<SlasherIncorporealComponent>(ent.Owner, out var slasher) && slasher.IsIncorporeal)
            return;

        _stealth.ModifyVisibility(ent.Owner, ent.Comp.Data.MaxVisibility, ent.Comp);
        TryRevealNinja(ent.Owner);
    }

    public void TryRevealNinja(EntityUid uid)
    {
        if (!TryComp(uid, out SpaceNinjaComponent? ninja))
            return;

        if (ninja.Suit is { } suit
            && TryComp<NinjaSuitComponent>(suit, out var suitComp))
            _suit.RevealNinja((suit, suitComp), uid, true);
    }
}
