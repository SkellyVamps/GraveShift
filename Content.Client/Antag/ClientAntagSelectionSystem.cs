using Content.Shared.Antag;
using Robust.Shared.Audio;
using Robust.Shared.Player;

namespace Content.Client.Antag;

/// <inheritdoc/>
/// <remarks>
/// Antag selection is server authoritative (Goobstation keeps its own selection logic in ServerAntagSelectionSystem),
/// the client only needs the shared API to exist for shared game rule systems.
/// </remarks>
public sealed partial class ClientAntagSelectionSystem : AntagSelectionSystem
{
    public override void SendBriefing(ICommonSession? session, string briefing, Color? briefingColor, SoundSpecifier? briefingSound)
    {
    }

    public override void TryMakeLateJoinAntag(ICommonSession session)
    {
    }

    public override void ForceMakeAntag<T>(ICommonSession? player, string defaultRule)
    {
    }
}
