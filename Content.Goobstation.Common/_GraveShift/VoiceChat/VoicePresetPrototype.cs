// SPDX-License-Identifier: AGPL-3.0-or-later
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f), MIT License,
// Copyright (c) 2017-2026 Space Wizards Federation, text in LICENSES/MIT.txt. Changed for GraveShift.

using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;

namespace Content.Goobstation.Common._GraveShift.VoiceChat;

/// <summary>
/// A ready-made character voice. Characters keep the numbers and not the id, so a changed or removed one breaks none.
/// </summary>
[Prototype]
public sealed partial class VoicePresetPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public LocId Name;

    /// <summary>
    /// The place in the list of the character editor, lowest first.
    /// </summary>
    [DataField(required: true)]
    public int Order;

    [DataField(required: true)]
    public VoiceProfile Profile;

    /// <summary>
    /// The ready-made voice with exactly these numbers, if there is one.
    /// </summary>
    public static VoicePresetPrototype? Find(IPrototypeManager prototypes, VoiceProfile voice)
    {
        foreach (var preset in prototypes.EnumeratePrototypes<VoicePresetPrototype>())
        {
            if (preset.Profile == voice)
                return preset;
        }

        return null;
    }
}
