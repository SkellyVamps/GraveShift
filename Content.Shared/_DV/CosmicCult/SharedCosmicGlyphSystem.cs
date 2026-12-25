using Content.Shared._DV.CosmicCult.Components;
using Content.Shared.Examine;
using Robust.Shared.Timing;

namespace Content.Shared._DV.CosmicCult;

public abstract class SharedCosmicGlyphSystem : EntitySystem
{
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly SharedCosmicCultSystem _cosmicCult = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CosmicGlyphComponent, ExaminedEvent>(OnExamine);
    }

    private void OnExamine(Entity<CosmicGlyphComponent> uid, ref ExaminedEvent args)
    {
        if (_cosmicCult.EntityIsCultist(args.Examiner))
        {
            args.PushMarkup(Loc.GetString("cosmic-examine-glyph-cultcount", ("COUNT", GetRequiredCultists(uid, args.Examiner))));
        }
    }

    /// <summary>
    /// GraveShift - how many cultists the glyph needs to be started by this cultist: fewer for a leader who is alone.
    /// Both starting and examining the glyph ask this.
    /// </summary>
    public int GetRequiredCultists(Entity<CosmicGlyphComponent> glyph, EntityUid user)
    {
        var required = glyph.Comp.RequiredCultists;
        if (TryComp<LoneCosmicCultLeadComponent>(user, out var lead))
            required = Math.Max(required - lead.CultAbilityDeduction, 1);

        return required;
    }

    public void EraseGlyph(EntityUid ent)
    {
        if (!TryComp<CosmicGlyphComponent>(ent, out var comp)) return;
        _appearance.SetData(ent, GlyphVisuals.Status, GlyphStatus.Despawning);
        comp.State = GlyphStatus.Despawning;
        comp.Timer = _timing.CurTime + comp.DespawnTime;
    }
}
