using Content.Goobstation.Common.Traitor;
using Content.Shared.FixedPoint;

namespace Content.Server.GameTicking.Rules;

public sealed partial class ServerTraitorRuleSystem
{
    [Dependency] private GoobCommonUplinkSystem _goobUplink = default!;

    // RequestUplink method but with preference and pen spin code output
    protected override bool RequestUplink(EntityUid traitor,
        EntityUid mindId,
        FixedPoint2 startingBalance,
        out string? briefing,
        out string? briefingShort)
    {
        briefing = null;
        briefingShort = null;

        var uplinkPreference = _goobUplink.GetUplinkPreference(mindId);

        Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - Uplink add");
        if (!_uplink.AddUplink(traitor,
                startingBalance,
                uplinkPreference,
                out _,
                out var setupEvent,
                giveDiscounts: true))
        {
            Log.Error($"MakeTraitor failed on {ToPrettyString(traitor)} - No uplink could be added");
            return false;
        }

        if (setupEvent != null)
        {
            briefing = setupEvent.Value.BriefingEntry;
            briefingShort = setupEvent.Value.BriefingEntryShort;
        }
        else // Fallback ooplink
        {
            briefing = Loc.GetString("traitor-role-uplink-implant");
            briefingShort = Loc.GetString("traitor-role-uplink-implant-short");
        }

        return true;
    }

    // GenerateBriefingCharacter (traitor flavor / ringtone in the character menu) now lives in the shared TraitorRuleSystem.
}
