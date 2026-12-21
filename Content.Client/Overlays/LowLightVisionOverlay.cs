// SPDX-License-Identifier: MIT

using Content.Shared.CCVar;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client.Overlays;

/// <summary>
/// Fullscreen overlay that applies the night-vision shader to the rendered screen.
/// </summary>
public sealed partial class LowLightVisionOverlay : Overlay
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IConfigurationManager _configManager = default!;

    private static readonly ProtoId<ShaderPrototype> Shader = "LowLightVision";
    private readonly ShaderInstance _lowLightVisionShader;

    public Color OverlayColor { get; private set; } = Color.White;
    public Color LightingColor { get; private set; } = Color.White;
    public float NoiseAmount { get; private set; }
    public float NoiseMultiplier { get; private set; }

    public bool DisableNoise = false;

    public override OverlaySpace Space => OverlaySpace.BeforeLighting | OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public LowLightVisionOverlay()
    {
        IoCManager.InjectDependencies(this);
        _lowLightVisionShader = _prototypeManager.Index(Shader).InstanceUnique();
        _configManager.OnValueChanged(CCVars.DisableNightVisionNoise, OnLowLightVisionNoiseChanged, invokeImmediately: true);
    }

    private void OnLowLightVisionNoiseChanged(bool toggle)
    {
        DisableNoise = toggle;
    }

    public void SetParameters(Color overlayColor, Color lightingColor, float noiseAmount, float noiseMultiplier)
    {
        OverlayColor = overlayColor;
        LightingColor = lightingColor;
        NoiseAmount = noiseAmount;
        NoiseMultiplier = noiseMultiplier;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var handle = args.WorldHandle;
        var isSpace = args.Space == OverlaySpace.WorldSpace;

        if (isSpace)
        {
            _lowLightVisionShader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            _lowLightVisionShader.SetParameter("noise_amount", !DisableNoise ? NoiseAmount : 0);
            _lowLightVisionShader.SetParameter("noise_multiplier", !DisableNoise ? NoiseMultiplier : 0);
            handle.UseShader(_lowLightVisionShader);
        }

        var drawingColor = isSpace ? OverlayColor : LightingColor;
        handle.DrawRect(args.WorldBounds, drawingColor);

        if (isSpace)
            handle.UseShader(null);
    }
}
