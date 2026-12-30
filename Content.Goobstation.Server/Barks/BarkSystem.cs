using System.Linq; // GraveShift
using Content.Goobstation.Common.Barks;
using Content.Goobstation.Common.CCVar;
using Content.Goobstation.Common.Speech;
using Content.Shared.Chat;
using Robust.Shared.Configuration;
using Robust.Shared.Player;
using Robust.Shared.Prototypes; // GraveShift

namespace Content.Goobstation.Server.Barks;

public sealed partial class BarkSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPrototypeManager _prototypes = default!; // GraveShift

    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SpeechSynthesisComponent, EntitySpokeEvent>(OnEntitySpoke);
        Subs.CVar(_cfg, GoobCVars.BarksEnabled, x => _enabled = x, true);
    }

    private void OnEntitySpoke(EntityUid uid, SpeechSynthesisComponent comp, EntitySpokeEvent args)
    {
        var ev = new GetBarkSourceEntityEvent();
        RaiseLocalEvent(uid, ref ev);
        PlayBark(ev.Ent ?? uid, args);
    }

    private void PlayBark(Entity<SpeechSynthesisComponent?> ent, EntitySpokeEvent args)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        if (ent.Comp.VoicePrototypeId is null
            || !args.Language.SpeechOverride.RequireSpeech
            || !_enabled)
            return;

        var sourceEntity = GetNetEntity(ent);
        RaiseNetworkEvent(new PlayBarkEvent(sourceEntity, args.Message, args.IsWhisper, GetVoice(args.Source, ent.Comp.VoicePrototypeId.Value)), Filter.Pvs(ent)); // GraveShift - voice
    }

    /// <summary>
    /// GraveShift - a disguised speaker barks with a voice that belongs to the shown name, not with their own.
    /// </summary>
    private string GetVoice(EntityUid speaker, ProtoId<BarkPrototype> own)
    {
        var name = new TransformSpeakerNameEvent(speaker, Name(speaker));
        RaiseLocalEvent(speaker, name);
        if (!name.Disguised)
            return own;

        var voices = _prototypes.EnumeratePrototypes<BarkPrototype>()
            .Where(bark => bark.RoundStart && bark.SpeciesWhitelist == null)
            .Select(bark => bark.ID)
            .Order(StringComparer.Ordinal)
            .ToList();
        if (voices.Count == 0)
            return own;

        // Always the same voice for the same name.
        var hash = 0u;
        foreach (var character in name.VoiceName)
        {
            hash = unchecked(hash * 31 + character);
        }

        return voices[(int) (hash % (uint) voices.Count)];
    }
}
