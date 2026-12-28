// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid;

// Single changes, for SharedHumanoidAppearanceSystem. They only write and send the value. Events, the organs and the grammar are
// up to the caller. Everybody else uses the functions of SharedHumanoidAppearanceSystem.
public sealed partial class HumanoidProfileSystem
{
    public void SetSpecies(Entity<HumanoidProfileComponent?> ent, ProtoId<SpeciesPrototype> species)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.Species == species)
            return;

        ent.Comp.Species = species;
        Dirty(ent);
    }

    public void SetSex(Entity<HumanoidProfileComponent?> ent, Sex sex)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.Sex == sex)
            return;

        ent.Comp.Sex = sex;
        Dirty(ent);
    }

    public void SetGender(Entity<HumanoidProfileComponent?> ent, Gender gender)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.Gender == gender)
            return;

        ent.Comp.Gender = gender;
        Dirty(ent);
    }

    public void SetAge(Entity<HumanoidProfileComponent?> ent, int age)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.Age == age)
            return;

        ent.Comp.Age = age;
        Dirty(ent);
    }

    public void SetVoice(Entity<HumanoidProfileComponent?> ent, ProtoId<EmoteSoundsPrototype> voice)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.Voice == voice)
            return;

        ent.Comp.Voice = voice;
        Dirty(ent);
    }
}
