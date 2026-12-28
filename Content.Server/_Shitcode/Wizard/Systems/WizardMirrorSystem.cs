// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.VoiceChat; // GraveShift
using Content.Shared.Chat.Prototypes; // GraveShift
using Content.Goobstation.Shared.SlaughterDemon;
using Content.Server.Humanoid;
using Content.Server.Mind;
using Content.Server.Polymorph.Components;
using Content.Server.Polymorph.Systems;
using Content.Server.Popups;
using Content.Shared._Goobstation.Wizard.BindSoul;
using Content.Shared._Goobstation.Wizard.MagicMirror;
using Content.Shared._Shitmed.Humanoid.Events;
using Content.Shared.Guardian.Components; // GraveShift
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.IdentityManagement;
using Content.Shared.Polymorph;
using Content.Shared.Preferences;
using Robust.Shared.GameObjects.Components.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server._Goobstation.Wizard.Systems;

public sealed class WizardMirrorSystem : SharedWizardMirrorSystem
{
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private readonly GrammarSystem _grammar = default!;
    [Dependency] private readonly PolymorphSystem _polymorph = default!;
    [Dependency] private readonly MetaDataSystem _meta = default!;
    [Dependency] private readonly PopupSystem _popup = default!;
    [Dependency] private readonly MindSystem _mind = default!;
    [Dependency] private readonly VoiceCharacterBodySystem _characterVoice = default!; // GraveShift

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<WizardMirrorComponent>(WizardMirrorUiKey.Key,
            subs =>
            {
                subs.Event<BoundUIClosedEvent>(OnUiClosed);
                subs.Event<WizardMirrorMessage>(OnMessage);
            });
    }

    private void OnMessage(Entity<WizardMirrorComponent> ent, ref WizardMirrorMessage args)
    {
        if (!TryComp(ent.Comp.Target, out HumanoidAppearanceComponent? humanoid))
            return;

        ForceLoadProfile(ent.Comp.Target.Value, ent.Comp, args.Profile, humanoid);
    }

    private void OnUiClosed(Entity<WizardMirrorComponent> ent, ref BoundUIClosedEvent args)
    {
        ent.Comp.Target = null;
        Dirty(ent);
    }

    private void ForceLoadProfile(EntityUid target,
        WizardMirrorComponent component,
        HumanoidCharacterProfile profile,
        HumanoidAppearanceComponent humanoid)
    {
        // GraveShift - before humanoid changes
        if (!_humanoid.TryGetTraits(target, out var traits))
            return;

        var (age, oldSex, oldVoice) = (traits.Age, traits.Sex, traits.EmoteVoice);
        if (traits.Species != profile.Species && component.AllowedSpecies.Contains(profile.Species) &&
            _proto.TryIndex(profile.Species, out var speciesProto))
        {
            if (HasComp<GuardianHostComponent>(target))
            {
                _popup.PopupEntity(Loc.GetString("wizard-mirror-guardian-change-species-fail"), target, target);
                return;
            }

            if (HasComp<BloodCrawlComponent>(target))
            {
                _popup.PopupEntity(Loc.GetString("wizard-mirror-blood-crawl-change-species-fail"), target, target);
                return;
            }

            var config = new PolymorphConfiguration
            {
                Entity = speciesProto.Prototype,
                TransferName = true,
                TransferDamage = true,
                Forced = true,
                Inventory = PolymorphInventoryChange.Transfer,
                RevertOnCrit = false,
                RevertOnDeath = false,
                ComponentsToTransfer = new()
                {
                    new("LanguageKnowledge"),
                    new("LanguageSpeaker"),
                    new("Grammar"),
                    new("Wizard", mirror: true),
                    new("Apprentice", mirror: true),
                    new("UniversalLanguageSpeaker", mirror: true),
                    new("TowerOfBabel", mirror: true),
                    new("CanEnchant", mirror: true),
                    new("CanPerformCombo"),
                    new("MartialArtsKnowledge"),
                    new("NinjutsuSneakAttack"),
                    new("NpcFactionMember"),
                },
            };
            var newUid = _polymorph.PolymorphEntity(target, config);
            if (newUid != null)
            {
                RemCompDeferred<PolymorphedEntityComponent>(newUid.Value);
                humanoid = EnsureComp<HumanoidAppearanceComponent>(newUid.Value);
                _characterVoice.Copy(target, newUid.Value); // GraveShift - before target changes
                target = newUid.Value;
                _humanoid.SetSpecies(target, profile.Species, false, humanoid);
            }
        }

        _meta.SetEntityName(target, profile.Name);
        _humanoid.SetSex(target, profile.Sex, false, humanoid);
        _humanoid.SetEmoteVoice(target, profile.Sex == oldSex ? oldVoice : (ProtoId<EmoteSoundsPrototype>?) null, false, humanoid); // GraveShift - a new sex has its usual voice

        // GraveShift - eyes, skin, hair and markings
        _humanoid.LoadLooksInAnyColor(target, profile, humanoid);
        _humanoid.SetAgeGenderSex(target, age, profile.Gender);

        if (TryComp<GrammarComponent>(target, out var grammar))
            _grammar.SetGender((target, grammar), profile.Gender);
        var identity = Identity.Entity(target, EntityManager);
        if (TryComp(identity, out GrammarComponent? identityGrammar))
            _grammar.SetGender((identity, identityGrammar), profile.Gender);

        if (_mind.TryGetMind(target, out var mind, out _) && TryComp(mind, out SoulBoundComponent? soulBound))
        {
            soulBound.Name = profile.Name;
            soulBound.Age = age;
            soulBound.Gender = profile.Gender;
            soulBound.Sex = profile.Sex;
            Dirty(mind, soulBound);
        }

        RaiseLocalEvent(target, new ProfileLoadFinishedEvent());
        Dirty(target, humanoid);
    }
}
