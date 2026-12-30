using Content.Client.Interactable.Components;
using Content.Client.Graphics;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client.Stealth;

public sealed partial class ClientStealthSystem : StealthSystem
{
    private static readonly ProtoId<ShaderPrototype> Shader = "Stealth";

    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private ShaderInstance _shader = default!;

    public override void Initialize()
    {
        base.Initialize();

        _shader = ProtoMan.Index(Shader).InstanceUnique();
    }

    // Goobstation - for stealth to return to harpy after flight ends
    // used for any system that forces a different shader on something while also having stealth from cobra gland
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<InStealthComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var stealth, out var sprite))
        {
            if (!_sprite.HasPostShader((uid, sprite), ContentPostShaderIds.Stealth))
                SetShader((uid, stealth, sprite), true);
        }
    }

    private void SetShader(Entity<InStealthComponent?, SpriteComponent?> ent, bool enabled)
    {
        if (!Resolve(ent, ref ent.Comp1, ref ent.Comp2, false))
            return;

        _sprite.SetColor((ent, ent.Comp2), Color.White);
        if (enabled && !_sprite.HasPostShader(ent.Owner, ContentPostShaderIds.Stealth))
        {
            _sprite.SetPostShader((ent, ent.Comp2), new SpriteComponent.PostShaderArgs(ContentPostShaderIds.Stealth, _shader)
            {
                GetScreenTexture = true,
                RaiseShaderEvent = true,
                Before = ContentPostShaderIds.BeforeOutlines,
            });
        }
        else if (!enabled)
        {
            _sprite.RemovePostShader((ent, ent.Comp2), ContentPostShaderIds.Stealth);
        }

        if (enabled)
        {
            if (HasComp<InteractionOutlineComponent>(ent))
                ent.Comp1.HadOutline |= RemCompDeferred<InteractionOutlineComponent>(ent);
        }
        else if (ent.Comp1.HadOutline && !TerminatingOrDeleted(ent))
        {
            EnsureComp<InteractionOutlineComponent>(ent);
            ent.Comp1.HadOutline = false;
        }
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<InStealthComponent> ent, ref ComponentStartup args)
    {
        SetShader((ent, ent.Comp, null), true);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<InStealthComponent> ent, ref ComponentShutdown args)
    {
        if (args.LifeStage != EntityLifeStage.Terminating)
            SetShader((ent, ent.Comp, null), false);
    }

    [SubscribeLocalEvent]
    private void OnShaderRender(Entity<InStealthComponent> ent, ref BeforePostShaderRenderEvent args)
    {
        // Goobstation - only handle our own post shader
        if (args.Id != ContentPostShaderIds.Stealth)
            return;

        // Distortion effect uses screen coordinates. If a player moves, the entities appear to move on screen. this
        // makes the distortion very noticeable.

        // So we need to use relative screen coordinates. The reference frame we use is the parent's position on screen.
        // this ensures that if the Stealth is not moving relative to the parent, its relative screen position remains
        // unchanged.
        var parent = Transform(ent).ParentUid;
        if (!parent.IsValid())
            return; // should never happen, but lets not kill the client.
        var parentXform = Transform(parent);
        var reference = args.Viewport.WorldToLocal(_transformSystem.GetWorldPosition(parentXform));
        reference.X = -reference.X;
        var visibility = GetVisibility(ent, ent.Comp);

        // Goobstation - Proper invisibility: changes -1 to -1.5
        // actual visual visibility effect is limited to -1.5 to 1.
        visibility = Math.Clamp(visibility, -1.5f, 1f);

        _shader.SetParameter("reference", reference);
        _shader.SetParameter("visibility", visibility);
        _shader.SetParameter("shimmer_frequency", ent.Comp.Data.ShimmerFrequency);
        _shader.SetParameter("distortion_multiplier", ent.Comp.Data.DistortionMultiplier);

        visibility = MathF.Max(0, visibility);

        var color = new Color(
            ent.Comp.Data.Tint.R * visibility,
            ent.Comp.Data.Tint.G * visibility,
            ent.Comp.Data.Tint.B * visibility,
            1);

        _sprite.SetColor((ent, args.Sprite), color);
    }
}
