// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body; // GraveShift
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings; // GraveShift
using Content.Shared.Preferences;

namespace Content.Server.Humanoid.Systems;

public sealed partial class RandomHumanoidAppearanceSystem : EntitySystem
{
    [Dependency] private HumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private MarkingManager _markings = default!; // GraveShift

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RandomHumanoidAppearanceComponent, MapInitEvent>(OnMapInit, after: [typeof(SharedVisualBodySystem)]); // GraveShift - after the first looks
    }

    private void OnMapInit(EntityUid uid, RandomHumanoidAppearanceComponent component, MapInitEvent args)
    {
        // If we have an initial profile/base layer set, do not randomize this humanoid.
        if (!TryComp(uid, out HumanoidAppearanceComponent? humanoid) || !string.IsNullOrEmpty(humanoid.Initial))
        {
            return;
        }

        // GraveShift
        if (!_humanoid.TryGetSpecies(uid, out var species))
            return;

        var profile = HumanoidCharacterProfile.RandomWithSpecies(species); // GraveShift
        //If we have a specified hair style, change it to this
        if(component.Hair != null)
            // GraveShift start
            profile = profile.WithCharacterAppearance(_markings.Looks.WithStyle(profile.Appearance,
                species,
                HumanoidVisualLayers.Hair,
                component.Hair,
                profile.Appearance.GetMarkingColor(HumanoidVisualLayers.Hair) ?? Color.Black));
            // GraveShift end

        _humanoid.LoadProfile(uid, profile, humanoid);

        if (component.RandomizeName)
            _metaData.SetEntityName(uid, profile.Name);
    }
}
