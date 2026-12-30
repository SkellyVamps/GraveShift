// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.Skills;
using Content.Goobstation.Common.Effects;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Electrocution;
using Content.Shared.Emag.Components;
using Content.Shared.Emag.Systems;
using Content.Shared.Explosion.EntitySystems;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Goobstation.Server._GraveShift.Skills;

/// <summary>
/// What can go wrong when someone Unfamiliar with Wirecraft cuts or pulses a wire.
/// </summary>
public enum WireMishap : byte
{
    None,

    /// <summary>
    /// The door bolts. Something without bolts gives a shock instead.
    /// </summary>
    Bolt,

    /// <summary>
    /// A small explosion that breaks no floor.
    /// </summary>
    Blast,

    /// <summary>
    /// The thing acts as if someone had used an emag on it.
    /// </summary>
    Emag,
}

// Hacking mishaps. The chances come from the finished numbers, which are 0 for everyone without an active penalty.
public sealed partial class CrewSkillsSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedDoorSystem _doors = default!;
    [Dependency] private SharedElectrocutionSystem _electrocution = default!;
    [Dependency] private SharedExplosionSystem _explosions = default!;
    [Dependency] private SparksSystem _sparks = default!;
    [Dependency] private TagSystem _tags = default!;

    private static readonly ProtoId<CrewSkillPrototype> WirecraftSkill = "Wirecraft";
    private static readonly ProtoId<CrewSkillEffectPrototype> WireCutBolt = "WireCutBolt";
    private static readonly ProtoId<CrewSkillEffectPrototype> WireCutBlast = "WireCutBlast";
    private static readonly ProtoId<CrewSkillEffectPrototype> WireCutEmag = "WireCutEmag";
    private static readonly ProtoId<CrewSkillEffectPrototype> WirePulseBolt = "WirePulseBolt";

    // The tag an emag looks for, see EmagComponent.
    private static readonly ProtoId<TagPrototype> EmagImmuneTag = "EmagImmune";

    // The shock of an electrified door: 7.5 damage for 5 seconds in ElectrifiedComponent, and shocks count in whole numbers.
    private const int ShockDamage = 8;
    private static readonly TimeSpan ShockTime = TimeSpan.FromSeconds(5);

    private const float BlastSlope = 1f;

    /// <summary>
    /// The shortest time between two cuts of one person that can cause an explosion or act like an emag. Hacking has no
    /// delay, so a modified client could otherwise cut hundreds of times at once: the explosions would add up to a large
    /// one, and the emag would be almost certain. By hand nobody cuts faster than this.
    /// </summary>
    public static readonly TimeSpan RareMishapInterval = TimeSpan.FromSeconds(0.25);

    private float _blast;
    private float _blastMax;

    /// <summary>
    /// Test hook: gives the roll of a cut, from 0 up to 1, instead of chance.
    /// </summary>
    public Func<float>? MishapRollForTest;

    private void InitializeMishaps()
    {
        SubscribeLocalEvent<CrewSkillsComponent, WireHackedEvent>(OnWireHacked);

        Subs.CVar(_cfg, CrewSkillCVars.MishapBlast, value => _blast = float.IsFinite(value) ? value : 0f, true);
        Subs.CVar(_cfg, CrewSkillCVars.MishapBlastMax, value => _blastMax = float.IsFinite(value) ? value : 0f, true);
    }

    /// <summary>
    /// The result of the one roll for a cut. The results exclude each other. The rare ones come first, so that they keep
    /// their chance when a high strength setting makes the sum larger than 1.
    /// </summary>
    /// <param name="roll">From 0 up to, but not including, 1.</param>
    public static WireMishap RollCut(float roll, float bolt, float blast, float emag)
    {
        if (roll < emag)
            return WireMishap.Emag;

        if (roll < emag + blast)
            return WireMishap.Blast;

        return roll < emag + blast + bolt ? WireMishap.Bolt : WireMishap.None;
    }

    private void OnWireHacked(Entity<CrewSkillsComponent> ent, ref WireHackedEvent args)
    {
        // Cutting the wrong wire of a bomb leaves nothing to go wrong.
        if (TerminatingOrDeleted(ent) || TerminatingOrDeleted(args.Target) || EntityManager.IsQueuedForDeletion(args.Target))
            return;

        WireMishap mishap;
        if (args.Cut)
        {
            var bolt = GetFactor(ent, WireCutBolt);
            var blast = GetFactor(ent, WireCutBlast);
            var emag = GetFactor(ent, WireCutEmag);
            if (!(bolt + blast + emag > 0f))
                return;

            // A cut right after another one can still bolt or shock, with the same chance as ever.
            if (_timing.CurTime < ent.Comp.NextRareMishap)
                blast = emag = 0f;
            else
                ent.Comp.NextRareMishap = _timing.CurTime + RareMishapInterval;

            mishap = RollCut(MishapRollForTest?.Invoke() ?? _random.NextFloat(), bolt, blast, emag);
        }
        else
        {
            mishap = GetFactor(ent, WirePulseBolt) > 0f ? WireMishap.Bolt : WireMishap.None;
        }

        var result = mishap switch
        {
            WireMishap.Bolt => BoltOrShock(ent, args.Target),
            WireMishap.Blast => Blast(ent, args.Target),
            WireMishap.Emag => ActEmagged(ent, args.Target),
            _ => null,
        };

        if (result == null)
            return;

        var action = args.Cut ? "cutting" : "pulsing";
        var impact = mishap == WireMishap.Bolt ? LogImpact.Medium : LogImpact.High;
        _adminLog.Add(LogType.GraveShiftSkills, impact,
            $"{ToPrettyString(ent.Owner):player} had a mishap {action} a wire of {ToPrettyString(args.Target):target}: {result}");
        OnPenaltyFelt(ent, WirecraftSkill);
    }

    /// <returns>What happened, for the admin log.</returns>
    private string BoltOrShock(EntityUid user, EntityUid target)
    {
        if (TryComp<DoorBoltComponent>(target, out var bolts))
        {
            // "Always" also holds for a door without power.
            return _doors.TrySetBoltDown((target, bolts), true, user, requirePower: false)
                ? "it bolted"
                : "it was bolted already";
        }

        return _electrocution.TryDoElectrocution(user, target, ShockDamage, ShockTime, true)
            ? "it gave them a shock"
            : "it gave a shock that did not reach them";
    }

    /// <returns>What happened, for the admin log. Null when the settings switch the explosion off.</returns>
    private string? Blast(EntityUid user, EntityUid target)
    {
        if (!(_blast > 0f) || !(_blastMax > 0f))
            return null;

        // It must not break the floor or open the room to space.
        _explosions.QueueExplosion(target,
            SharedExplosionSystem.DefaultExplosionPrototypeId,
            _blast,
            BlastSlope,
            _blastMax,
            maxTileBreak: 0,
            canCreateVacuum: false,
            user: user);
        return "a small explosion";
    }

    /// <summary>
    /// What <see cref="EmagSystem"/> does, without an emag: first as the sequencer for machines, then as the one for
    /// doors if the first did nothing.
    /// </summary>
    /// <returns>What happened, for the admin log.</returns>
    private string ActEmagged(EntityUid user, EntityUid target)
    {
        if (_tags.HasTag(target, EmagImmuneTag))
            return "it would have acted as if emagged, but it is immune";

        foreach (var type in new[] { EmagType.Interaction, EmagType.Access })
        {
            var ev = new GotEmaggedEvent(user, type);
            RaiseLocalEvent(target, ref ev);
            if (!ev.Handled)
                continue;

            _sparks.DoSparks(Transform(target).Coordinates);

            if (!ev.Repeatable)
            {
                var emagged = EnsureComp<EmaggedComponent>(target);
                emagged.EmagType |= type;
                Dirty(target, emagged);
            }

            return $"it acts as if emagged ({type})";
        }

        // Not proof that nothing follows: the console of the emergency shuttle only starts a delayed action on the person.
        return "it was treated as if emagged, which did nothing to it at once";
    }
}
