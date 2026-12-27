// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Robust.Shared.Enums;
using Robust.Shared.GameObjects.Components.Localization;

namespace Content.Goobstation.Shared.Humanoid;

public sealed partial class SharedGoobHumanoidAppearanceSystem : EntitySystem
{
    [Dependency] private SharedHumanoidAppearanceSystem _humanoidAppearanceSystem = default!;
    [Dependency] private GrammarSystem _grammar = default!;
    [Dependency] private IdentitySystem _identity = default!;

    public void SwapSex(EntityUid uid, HumanoidAppearanceComponent? humanoid = null)
    {
        if (!Resolve(uid, ref humanoid)
            || !_humanoidAppearanceSystem.TryGetTraits(uid, out var traits) // GraveShift
            || traits.Sex == Sex.Unsexed)
            return;

        var newSex = traits.Sex;
        var newGender = traits.Gender;
        switch (traits.Sex)
        {
            case Sex.Unsexed:
            default: break;
            case Sex.Male: newGender = Gender.Female; newSex = Sex.Female; break;
            case Sex.Female: newGender = Gender.Male; newSex = Sex.Male; break;
        }

        _humanoidAppearanceSystem.SetSex(uid, newSex);
        _humanoidAppearanceSystem.SetGender(uid, newGender);

        if (TryComp<GrammarComponent>(uid, out var grammar))
            _grammar.SetGender((uid, grammar), newGender);

        _identity.QueueIdentityUpdate(uid);
    }
}
