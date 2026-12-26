// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client._GraveShift.Lobby;
using Content.Goobstation.Client.VoiceChat;
using Content.Goobstation.Common.CCVar;
using Robust.Shared.Configuration;

namespace Content.Goobstation.Client._GraveShift.VoiceChat;

public sealed partial class CharacterVoicePage : ICharacterVoicePage
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEntitySystemManager _systems = default!;
    [Dependency] private VoiceChatManager _voice = default!;

    public bool Connected => _voice.WebConnected;

    public bool MicMuted => _voice.MicMuted;

    public bool HearsNothing => _voice.Deafened || _cfg.GetCVar(GoobCVars.VoiceChatVolume) <= 0f;

    // The level, because an open microphone sends silence as well.
    public bool Speaking => _systems.GetEntitySystemOrNull<VoiceChatSystem>() is { Self.Target.Overall: > 0f };

    public bool CanOpen => _voice.LinkUrl != null;

    public void RequestAddress()
    {
        _voice.RequestLink();
    }

    public void Open()
    {
        _voice.OpenLink();
    }
}
