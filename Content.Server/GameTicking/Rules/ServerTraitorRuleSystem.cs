using Content.Server.Objectives;
using Content.Server.Traitor.Uplink;
using Content.Shared.GameTicking.Rules;
using Content.Shared.GameTicking.Rules.Components;

namespace Content.Server.GameTicking.Rules;

public sealed partial class ServerTraitorRuleSystem : TraitorRuleSystem
{
    [Dependency] private UplinkSystem _uplink = default!;

    public override void Initialize()
    {
        base.Initialize();

        Log.Level = LogLevel.Debug;
    }

    // Goob - official's RequestUplink override (universal uplink codes, AddUplinkResult) is not used here.
    // Traitors get their uplink through Goob's UplinkSystem (uplink preference + SetupUplinkEvent briefing),
    // see RequestUplink in ServerTraitorRuleSystem.Goob.cs.

    // TODO: AntagCodewordsComponent
    [SubscribeLocalEvent]
    private void OnObjectivesTextPrepend(EntityUid uid, TraitorRuleComponent comp, ref ObjectivesTextPrependEvent args)
    {
        if(comp.GiveCodewords)
            args.Text += "\n" + Loc.GetString("traitor-round-end-codewords", ("codewords", string.Join(", ", Codeword.GetCodewords(comp.CodewordFactionPrototypeId))));
    }
}
