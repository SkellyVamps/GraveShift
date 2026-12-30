using Content.Shared.Body; // GraveShift
using Content.Shared.Humanoid.Markings; // GraveShift
using Robust.Shared.GameObjects.Components.Localization;

namespace Content.Shared.Humanoid;

public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>
    ///     Clones a humanoid's appearance to a target mob like <see cref="CloneAppearance"/>, but the target
    ///     keeps its own species; skin/markings the species can't have are dropped.
    /// </summary>
    /// <param name="source">Source entity to fetch the original appearance from.</param>
    /// <param name="target">Target entity to apply the source entity's appearance to.</param>
    /// <param name="sourceHumanoid">Source entity's humanoid component.</param>
    /// <param name="targetHumanoid">Target entity's humanoid component.</param>
    public void CloneSpeciesAppearance(EntityUid source, EntityUid target, HumanoidAppearanceComponent? sourceHumanoid = null,
        HumanoidAppearanceComponent? targetHumanoid = null)
    {
        if (!Resolve(source, ref sourceHumanoid, false) || !Resolve(target, ref targetHumanoid, false))
            return;

        // GraveShift start
        if (!TryGetTraits(source, out var from) || !TryGetTraits(target, out var to) || !_proto.TryIndex(to.Species, out var species))
            return;

        targetHumanoid.Height = sourceHumanoid.Height;
        targetHumanoid.Width = sourceHumanoid.Width;
        _profile.SetAge(target, from.Age);
        _profile.SetGender(target, from.Gender);
        ChangeSex(target, to.Sex, from.Sex);
        SetEmoteVoice(target, from.EmoteVoice, false, targetHumanoid);

        TryGetColors(source, out var skin, out var eyes);
        if (_proto.Resolve(species.SkinColoration, out var coloration))
            skin = coloration.Strategy.EnsureVerified(skin);
        ChangeOrgans(target, _ => new OrganProfileData { Sex = from.Sex, SkinColor = skin, EyeColor = eyes });

        _layout.ToOrgans(target, _markingManager.Looks.FitWorn(new(eyes, skin, _layout.GetMarkings(source)), to.Species, from.Sex));
        // GraveShift end

        SetBarkVoice(target, sourceHumanoid.BarkVoice, targetHumanoid);

        if (TryComp<GrammarComponent>(target, out var grammar))
            _grammarSystem.SetGender((target, grammar), from.Gender); // GraveShift

        _identity.QueueIdentityUpdate(target);
        Dirty(target, targetHumanoid);
        RaiseMarkingsChanged(target);
        _characterVoice.Copy(source, target); // GraveShift
    }

    protected void RaiseMarkingsChanged(EntityUid uid)
    {
        var ev = new HumanoidMarkingsChangedEvent();
        RaiseLocalEvent(uid, ref ev);
    }
}

[ByRefEvent]
public record struct HumanoidMarkingsChangedEvent;
