// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Server.GameTicking.Rules.Components;
using Content.Shared.Antag.Components;
using Content.Shared.Chat;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server.Antag;

// Server-only part of Goobstation's antag selection API.
// The side-agnostic helpers live in Content.Shared/Antag/AntagSelectionSystem.API.cs.
public sealed partial class ServerAntagSelectionSystem
{
    /// <summary>
    /// Checks if a given session has enabled the antag preferences for a given definition,
    /// and if it is blocked by any requirements or bans.
    /// </summary>
    /// <returns>Returns true if at least one role from the provided list passes every condition</returns>>
    public bool ValidAntagPreference(ICommonSession? session, List<ProtoId<AntagPrototype>> roles)
    {
        if (session == null)
            return true;

        if (roles.Count == 0)
            return false;

        if (!_pref.TryGetCachedPreferences(session.UserId, out var pref))
            return false;

        var character = (HumanoidCharacterProfile) pref.SelectedCharacter;

        var valid = false;

        // Check each individual antag role
        foreach (var role in roles)
        {
            var list = new List<ProtoId<AntagPrototype>>{role};

            if (character.AntagPreferences.Contains(role)
                && !_ban.IsRoleBanned(session, list)
                && _playTime.IsAllowed(session, list))
                valid = true;
        }

        return valid;
    }

    /// <summary>
    /// Helper method to send the briefing text and sound to a session
    /// </summary>
    /// <param name="session">The player chosen to be an antag</param>
    /// <param name="briefing">The briefing text to send</param>
    /// <param name="briefingColor">The color the briefing should be, null for default</param>
    /// <param name="briefingSound">The sound to briefing/greeting sound to play</param>
    public override void SendBriefing(
        ICommonSession? session,
        string briefing,
        Color? briefingColor,
        SoundSpecifier? briefingSound)
    {
        if (session == null)
            return;

        _audio.PlayGlobal(briefingSound, session);
        if (!string.IsNullOrEmpty(briefing))
        {
            var wrappedMessage = Loc.GetString("chat-manager-server-wrap-message", ("message", briefing));
            _chat.ChatMessageToOne(ChatChannel.Server, briefing, wrappedMessage, default, false, session.Channel,
                briefingColor);
        }
    }

    /// <summary>
    /// This technically is a gamerule-ent-less way to make an entity an antag.
    /// You should almost never be using this.
    /// </summary>
    public override void ForceMakeAntag<T>(ICommonSession? player, string defaultRule)
    {
        var rule = ForceGetGameRuleEnt<T>(defaultRule);

        if (!TryGetNextAvailableDefinition(rule, out var def))
            def = rule.Comp.Definitions.Last();
        MakeAntag(rule, player, def.Value);
    }

    /// <summary>
    /// Tries to grab one of the weird specific antag gamerule ents or starts a new one.
    /// This is gross code but also most of this is pretty gross to begin with.
    /// </summary>
    public Entity<AntagSelectionComponent> ForceGetGameRuleEnt<T>(string id) where T : Component
    {
        var query = EntityQueryEnumerator<T, AntagSelectionComponent>();
        while (query.MoveNext(out var uid, out _, out var comp))
        {
            return (uid, comp);
        }
        // AddGameRule only returns null for an invalid game rule prototype, which is a caller bug.
        if (GameTicker.AddGameRule(id, force: true) is not { } ruleEnt)
            throw new ArgumentException($"Could not add game rule {id} to force an antag.", nameof(id));

        RemComp<LoadMapRuleComponent>(ruleEnt);
        var antag = Comp<AntagSelectionComponent>(ruleEnt);
        antag.AssignmentComplete = true; // don't do normal selection.
        GameTicker.StartGameRule(ruleEnt.AsNullable());
        return (ruleEnt.Owner, antag);
    }
}
