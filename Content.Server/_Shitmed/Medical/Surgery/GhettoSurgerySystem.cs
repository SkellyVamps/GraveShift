// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._Shitmed.Medical.Surgery.Tools;
using Content.Shared.Tools;
using Content.Shared.Tools.Components;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Shitmed.Medical.Surgery;

/// <summary>
/// Makes all sharp things usable for incisions and sawing through bones, though worse than any other kind of ghetto analogue.
/// GraveShift: official removed SharpComponent, so a "sharp thing" is now any tool with the Slicing quality.
/// </summary>
public sealed partial class GhettoSurgerySystem : EntitySystem
{
    [Dependency] private SharedToolSystem _tool = default!;

    private static readonly ProtoId<ToolQualityPrototype> SlicingQuality = "Slicing";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ToolComponent, MapInitEvent>(OnToolInit);
        SubscribeLocalEvent<GhettoSurgeryToolComponent, ComponentShutdown>(OnGhettoShutdown);
    }

    private void OnToolInit(Entity<ToolComponent> ent, ref MapInitEvent args)
    {
        if (!_tool.HasQuality(ent, SlicingQuality, ent.Comp))
            return;

        var ghetto = EnsureComp<GhettoSurgeryToolComponent>(ent);

        if (EnsureComp<SurgeryToolComponent>(ent, out var tool))
        {
            ghetto.HadSurgeryTool = true;
        }
        else
        {
            tool.StartSound = new SoundPathSpecifier("/Audio/_Shitmed/Medical/Surgery/scalpel1.ogg");
            tool.EndSound = new SoundPathSpecifier("/Audio/_Shitmed/Medical/Surgery/scalpel2.ogg");
            Dirty(ent.Owner, tool);
        }

        if (EnsureComp<ScalpelComponent>(ent, out var scalpel))
        {
            ghetto.HadScalpel = true;
        }
        else
        {
            scalpel.Speed = 0.3f;
            Dirty(ent.Owner, scalpel);
        }

        if (EnsureComp<BoneSawComponent>(ent, out var saw))
        {
            ghetto.HadBoneSaw = true;
        }
        else
        {
            saw.Speed = 0.2f;
            Dirty(ent.Owner, saw);
        }
    }

    private void OnGhettoShutdown(Entity<GhettoSurgeryToolComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        if (!ent.Comp.HadSurgeryTool)
            RemComp<SurgeryToolComponent>(ent);

        if (!ent.Comp.HadScalpel)
            RemComp<ScalpelComponent>(ent);

        if (!ent.Comp.HadBoneSaw)
            RemComp<BoneSawComponent>(ent);
    }
}
