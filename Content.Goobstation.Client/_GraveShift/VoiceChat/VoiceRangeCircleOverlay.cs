// SPDX-License-Identifier: MIT
// Ported from SkellyVamps/space-station-14 (branch claude/quirky-ritchie-a91d6f)

using Content.Goobstation.Client.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Shared._GraveShift.VoiceChat;
using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.StationAi;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

/// <summary>
/// A circle around the player's own character showing how far their voice carries in person: always while
/// whispering (stronger while actually speaking), and for a moment after switching between the talking modes.
/// </summary>
public sealed partial class VoiceRangeCircleOverlay : Overlay
{
    /// <summary>
    /// How long the circle takes to fade out after a switch.
    /// </summary>
    private static readonly TimeSpan ShowTime = TimeSpan.FromSeconds(2.5);

    private const float IdleWhisperAlpha = 0.65f;
    private const float FillAlpha = 0.12f;

    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private VoiceChatManager _voice = default!;

    private readonly VoiceChatSystem _system;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public VoiceRangeCircleOverlay(VoiceChatSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_cfg.GetCVar(GoobCVars.VoiceChatEnabled) ||
            !_cfg.GetCVar(GoobCVars.VoiceChatRangeCircle) ||
            _player.LocalEntity is not { } local ||
            !_entity.TryGetComponent(local, out TransformComponent? xform) ||
            xform.MapID != args.MapId ||
            _entity.System<MobStateSystem>().IsIncapacitated(local) ||
            // The station AI speaks from a camera, not from where it is.
            _entity.HasComponent<StationAiHeldComponent>(local))
        {
            return;
        }

        var self = _system.Self;
        var speaking = self.Activity > 0f && (self.Flags & VoiceSelfFlags.Blocked) == 0;

        // A megaphone always shouts, so the chosen mode's circle would show the wrong distance.
        if (speaking && (self.Flags & VoiceSelfFlags.Megaphone) != 0)
            return;

        var mode = _voice.TalkMode;
        var sinceChange = _timing.RealTime - _voice.TalkModeChangedAt;

        float alpha;
        if (mode == VoiceTalkMode.Whisper)
            alpha = speaking ? 1f : IdleWhisperAlpha;
        else if (_voice.TalkModeChangedAt != TimeSpan.Zero && sinceChange < ShowTime)
            alpha = 1f - (float) (sinceChange / ShowTime);
        else
            return;

        var radius = VoiceTalkModes.GetRange(mode,
            _cfg.GetCVar(GoobCVars.VoiceChatWhisperRange),
            _cfg.GetCVar(GoobCVars.VoiceChatRange),
            _cfg.GetCVar(GoobCVars.VoiceChatShoutRange));
        if (radius <= 0f)
            return;

        var handle = args.WorldHandle;
        var center = _entity.System<SharedTransformSystem>().GetMapCoordinates(local, xform).Position;
        var color = VoiceTalkModes.GetColor(mode);

        // Only a whisper's circle is small enough to fill; talking and shouting reach past most of the screen.
        if (mode == VoiceTalkMode.Whisper)
            handle.DrawCircle(center, radius, color.WithAlpha(FillAlpha * alpha));

        // A doubled edge with a dark line inside, so it reads against dark and light floors.
        handle.DrawCircle(center, radius, color.WithAlpha(alpha), false);
        handle.DrawCircle(center, radius - 1f / EyeManager.PixelsPerMeter, color.WithAlpha(alpha * 0.8f), false);
        handle.DrawCircle(center, radius - 2f / EyeManager.PixelsPerMeter, Color.Black.WithAlpha(alpha * 0.5f), false);
    }
}
