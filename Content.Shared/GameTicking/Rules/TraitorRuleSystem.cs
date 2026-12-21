using System.Linq;
using System.Text;
using Content.Goobstation.Common.CCVar;
using Content.Shared.Antag;
using Content.Shared.Clumsy;
using Content.Shared.Codewords;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Mind;
using Content.Shared.NPC.Systems;
using Content.Shared.Random.Helpers;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Random;

namespace Content.Shared.GameTicking.Rules;

public abstract partial class TraitorRuleSystem : GameRuleSystem<TraitorRuleComponent>
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] protected CodewordSystem Codeword = default!;
    [Dependency] private NpcFactionSystem _npcFaction = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMindSystem _mindSystem = default!;
    [Dependency] private SharedRoleSystem _roleSystem = default!;
    [Dependency] private ClumsyMarkerSystem _clumsy = default!; // Goob
    [Dependency] private IConfigurationManager _cfg = default!; // Goob
    [Dependency] private SharedPopupSystem _popup = default!; // Goob

    private static readonly Color TraitorCodewordColor = Color.FromHex("#cc3b3b");

    [SubscribeLocalEvent]
    private void AfterEntitySelected(Entity<TraitorRuleComponent> rule, ref AfterAntagEntitySelectedEvent args)
    {
        Log.Debug($"AfterAntagEntitySelected {ToPrettyString(rule)}");
        MakeTraitor(args.EntityUid, rule);
    }

    public bool MakeTraitor(EntityUid traitor, Entity<TraitorRuleComponent> rule)
    {
        Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - start");
        var factionCodewords = Codeword.GetCodewords(rule.Comp.CodewordFactionPrototypeId);

        //Grab the mind if it wasn't provided
        if (!_mindSystem.TryGetMind(traitor, out var mindId, out var mind))
        {
            Log.Debug($"MakeTraitor {ToPrettyString(traitor)}  - failed, no Mind found");
            return false;
        }

        var briefing = "";

        if (rule.Comp.GiveCodewords)
        {
            Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - added codewords flufftext to briefing");
            briefing = Loc.GetString("traitor-role-codewords-short", ("codewords", string.Join(", ", factionCodewords)));
        }

        var issuer = _random.Pick(ProtoMan.Index(rule.Comp.ObjectiveIssuers));

        // <Goob>
        string? uplinkBriefing = null;
        string? uplinkBriefingShort = null;
        // </Goob>

        if (rule.Comp.GiveUplink)
        {
            Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - Uplink start");
            // Calculate the amount of currency on the uplink.
            var startingBalance = rule.Comp.StartingBalance;
            if (_jobs.MindTryGetJob(mindId, out var prototype))
            {
                if (startingBalance < prototype.AntagAdvantage) // Can't use Math functions on FixedPoint2
                    startingBalance = 0;
                else
                    startingBalance = startingBalance - prototype.AntagAdvantage;
            }

            // Choose and generate an Uplink, and return the uplink code if applicable
            Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - Uplink request start");
            if (!RequestUplink(traitor, mindId, startingBalance, out uplinkBriefing, out uplinkBriefingShort)) // Goob
                return false;
            Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - Uplink request completed");
        }

        string[]? codewords = null;
        if (rule.Comp.GiveCodewords)
        {
            // Goob start
            Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - added codewords flufftext to briefing");
            briefing = Loc.GetString("traitor-role-codewords-short", ("codewords", string.Join(", ", factionCodewords)));
            // Goob end
            Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - set codewords from component");
            codewords = factionCodewords;
        }

        if (rule.Comp.GiveBriefing)
        {
            _antag.SendBriefing(traitor, GenerateBriefing(codewords, uplinkBriefing, issuer), Color.Crimson, rule.Comp.GreetSoundNotification); // Goob
            Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - Sent the Briefing");
        }

        Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - Adding TraitorMind");
        rule.Comp.TraitorMinds.Add(mindId);

        // Assign briefing
        //Since this provides neither an antag/job prototype, nor antag status/roletype,
        //and is intrinsically related to the traitor role
        //it does not need to be a separate Mind Role Entity
        if (_roleSystem.MindHasRole<TraitorRoleComponent>((mindId, mind), out var traitorRole))
        {
            // goob edit - traitor flavor.
            traitorRole.Value.Comp2.ObjectiveIssuer = issuer;

            Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - Add traitor briefing components");
            EnsureComp<RoleBriefingComponent>(traitorRole.Value.Owner, out var briefingComp);
            // Goobstation Change - If you remove this, we lose ringtones and flavor in char menu. Upstream's version sucks.
            briefingComp.Briefing = GenerateBriefingCharacter(codewords, uplinkBriefingShort, issuer);

            // The mind entity is stored in nullspace with a PVS override for the owner, so only they can see the codewords.
            var codewordComp = EnsureComp<RoleCodewordComponent>(traitorRole.Value);
            Codeword.SetRoleCodewords((traitorRole.Value, codewordComp), factionCodewords.ToList(), TraitorCodewordColor);
        }
        else
        {
            Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - did not get traitor briefing");
        }

        // Change the faction
        Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - Change faction");
        _npcFaction.RemoveFaction(traitor, rule.Comp.NanoTrasenFaction, false);
        _npcFaction.AddFaction(traitor, rule.Comp.SyndicateFaction);

        // goob edit - clumsy antag no more
        var shouldRemoveClumsy = _cfg.GetCVar(GoobCVars.RemoveClumsyOnAntag);
        // clumsiness is a status effect now, ClumsyComponent stays as a marker for the clown car
        if (shouldRemoveClumsy && _clumsy.TryRemoveClumsiness(traitor))
        {
            _popup.PopupEntity(Loc.GetString("antag-gain-remove-clumsy"), traitor, traitor, PopupType.Medium);
        }

        Log.Debug($"MakeTraitor {ToPrettyString(traitor)} - Finished");
        return true;
    }

    // <Goob>
    /// <summary>
    /// Goob's RequestUplink with uplink preference and pen spin code output.
    /// The uplink is server-side, so the server rule system overrides this.
    /// </summary>
    protected virtual bool RequestUplink(EntityUid traitor,
        EntityUid mindId,
        FixedPoint2 startingBalance,
        out string? briefing,
        out string? briefingShort)
    {
        briefing = null;
        briefingShort = null;
        return true;
    }

    protected virtual string GenerateBriefingCharacter(string[]? codewords, string? uplinkBriefingShort, string objectiveIssuer)
    {
        var sb = new StringBuilder();
        sb.AppendLine("\n" + Loc.GetString($"traitor-{objectiveIssuer.Replace(" ", "").ToLower()}-intro"));

        if (uplinkBriefingShort != null)
            sb.AppendLine(uplinkBriefingShort);
        else sb.AppendLine("\n" + Loc.GetString($"traitor-role-nouplink"));

        if (codewords != null)
            sb.AppendLine(Loc.GetString($"traitor-role-codewords-short", ("codewords", string.Join(", ", codewords))));

        sb.AppendLine("\n" + Loc.GetString($"traitor-role-allegiances"));
        sb.AppendLine(Loc.GetString($"traitor-{objectiveIssuer.Replace(" ", "").ToLower()}-allies"));

        sb.AppendLine("\n" + Loc.GetString($"traitor-role-notes"));
        sb.AppendLine(Loc.GetString($"traitor-{objectiveIssuer.Replace(" ", "").ToLower()}-goal"));

        return sb.ToString();
    }
    // </Goob>

    // TODO: figure out how to handle this? add priority to briefing event?
    private string GenerateBriefing(string[]? codewords, string? uplinkBriefing, string objectiveIssuer) // Goob
    {
        var issuer = objectiveIssuer.Replace(" ", "").ToLower();
        var sb = new StringBuilder();
        sb.AppendLine(Loc.GetString("traitor-role-greeting", ("corporation", issuer ?? Loc.GetString("objective-issuer-unknown"))));
        if (codewords != null)
            sb.AppendLine(Loc.GetString("traitor-role-codewords", ("codewords", string.Join(", ", codewords))));
        if (uplinkBriefing != null) // Goob
            sb.AppendLine(uplinkBriefing);
        else
            sb.AppendLine(Loc.GetString("traitor-role-uplink-implant"));

        return sb.ToString();
    }

    public List<(EntityUid Id, MindComponent Mind)> GetOtherTraitorMindsAliveAndConnected(MindComponent ourMind)
    {
        List<(EntityUid Id, MindComponent Mind)> allTraitors = new();

        var query = EntityQueryEnumerator<TraitorRuleComponent>();
        while (query.MoveNext(out var uid, out var traitor))
        {
            foreach (var role in GetOtherTraitorMindsAliveAndConnected(ourMind, (uid, traitor)))
            {
                if (!allTraitors.Contains(role))
                    allTraitors.Add(role);
            }
        }

        return allTraitors;
    }

    private List<(EntityUid Id, MindComponent Mind)> GetOtherTraitorMindsAliveAndConnected(MindComponent ourMind, Entity<TraitorRuleComponent> rule)
    {
        var traitors = new List<(EntityUid Id, MindComponent Mind)>();
        foreach (var mind in _antag.GetAntagMinds(rule.Owner))
        {
            if (mind.Comp == ourMind)
                continue;

            traitors.Add((mind, mind));
        }

        return traitors;
    }
}
