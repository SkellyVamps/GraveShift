// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common.JoinQueue;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Roleplay;
using Content.Goobstation.Server.Shadowling.Rules;
using Content.Server._DV.CosmicCult.Components;
using Content.Server._GraveShift.Discord;
using Content.Server._White.GameTicking.Rules.Components;
using Content.Server.GameTicking.Rules.Components;
using Content.Server.Maps;
using Content.Shared._GraveShift.Roleplay;
using Content.Shared.AlertLevel;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Mind;
using Content.Shared.Objectives.Systems;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Discord.Rounds;

// What the messages say.
public sealed partial class ClerkRoundSystem
{
    private const uint LobbyColor = 0x3D8B5F;
    private const uint RoundColor = 0xF2A33A;
    private const uint OverColor = 0x5E6670;

    /// <summary>
    /// Discord's limit for the value of a field.
    /// </summary>
    private const int MaxField = 1024;

    [Dependency] private AlertLevelSystem _alerts = default!;
    [Dependency] private IGameMapManager _maps = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IJoinQueueManager _queue = default!;
    [Dependency] private RoleplayLevelSystem _roleplay = default!;
    [Dependency] private SharedObjectivesSystem _objectives = default!;
    [Dependency] private SharedRoleSystem _roles = default!;

    /// <summary>
    /// Looks at the game. Main thread only.
    /// </summary>
    private RoundSnapshot TakeSnapshot()
    {
        var players = _queue.ActualPlayersCount;
        var level = _ticker.RunLevel;

        // The clock of the ticker goes on after the end.
        var time = level == GameRunLevel.PostRound && _end is { } end && end.Round == _ticker.RoundId
            ? end.Length
            : _ticker.RoundDuration();

        return new RoundSnapshot(
            _ticker.RoundId,
            level,
            players,
            _maps.GetSelectedMap()?.MapName,
            time,
            RoleplayLevelText.Name(_roleplay.Current.Level),
            level == GameRunLevel.InRound ? GetAlert() : null,
            _timing.Paused && players == 0);
    }

    /// <summary>
    /// The alert level of the station, or of all of them if there are several.
    /// </summary>
    private string? GetAlert()
    {
        var levels = new List<string>();
        var query = EntityQueryEnumerator<AlertLevelComponent, StationJobsComponent>();
        while (query.MoveNext(out var station, out var alert, out _))
        {
            // The names that the system gives for a station are those of its default level.
            if (_alerts.TryGetLevel((station, alert), out var level))
                levels.Add(_alerts.AlertLevelName(level));
        }

        return levels.Count == 0 ? null : string.Join(", ", levels.Distinct());
    }

    /// <summary>
    /// The message of a round that is not over, or of one that has just ended while its thread is still open.
    /// </summary>
    private ClerkPost BuildMessage(RoundSnapshot round)
    {
        if (round.Level == GameRunLevel.PostRound)
        {
            return MakePost(round.Round,
                "clerk-round-title-over",
                Loc.GetString(round.Paused ? "clerk-round-over-empty" : "clerk-round-over"),
                OverColor,
                [Players(round), .. Results(round), Roleplay(round)]);
        }

        if (round.Level == GameRunLevel.InRound)
        {
            var fields = new List<ClerkField> { Players(round), Map(round), Time(round), Roleplay(round) };
            if (round.Alert is { } alert)
                fields.Add(Field("alert", ClerkText.ToDiscord(alert)));

            // Never the mode here: it stays a secret until the round is over.
            return MakePost(round.Round,
                "clerk-round-title-running",
                Loc.GetString(round.Paused ? "clerk-round-empty" : "clerk-round-running"),
                RoundColor,
                fields);
        }

        return MakePost(round.Round,
            "clerk-round-title-lobby",
            Loc.GetString(round.Paused ? "clerk-round-empty" : "clerk-lobby-ping") + "\n" + Loc.GetString("clerk-round-lobby-thread"),
            LobbyColor,
            [Players(round), Map(round), Roleplay(round)]);
    }

    /// <summary>
    /// The message of a round that is over.
    /// </summary>
    /// <param name="last">What was known about it last. Null after a restart of the server.</param>
    /// <param name="early">Whether it stopped without an end, because of a restart.</param>
    private ClerkPost BuildClosedMessage(int number, RoundSnapshot? last, bool early)
    {
        return MakePost(number,
            early ? "clerk-round-title-early" : "clerk-round-title-over",
            Loc.GetString(early ? "clerk-round-ended-early" : "clerk-round-closed"),
            OverColor,
            last == null ? [] : [.. Results(last), Roleplay(last)]);
    }

    /// <summary>
    /// The summary with mode and results as plain numbers. It must be built during the event, because the rules are gone afterwards.
    /// No name of a player or character may be in it.
    /// </summary>
    /// <param name="mode">See <see cref="GetMode"/>. Null if the game gave no results. Then the summary is shorter.</param>
    private ClerkPost BuildSummary(string? mode, RoundSnapshot last)
    {
        var fields = new List<ClerkField> { Map(last), Time(last) };
        if (mode != null)
        {
            fields.Add(Mode(mode));

            var antagonists = GetAntagonists();
            fields.Add(Field("antagonists",
                antagonists.Count == 0 ? Loc.GetString("clerk-round-no-antagonists") : string.Join('\n', antagonists),
                inline: false));

            var winners = GetWinners();
            if (winners.Count > 0)
                fields.Add(Field("outcome", string.Join('\n', winners), inline: false));
        }

        return MakePost(last.Round,
            "clerk-round-title-summary",
            Loc.GetString(mode == null ? "clerk-round-summary-short" : "clerk-round-summary"),
            OverColor,
            fields);
    }

    /// <summary>
    /// The message with the button for the ping role.
    /// </summary>
    private ClerkPost BuildLobbyPanel()
    {
        // A role that the owner chose can be one with rights, so nobody can take it by themselves.
        if (_clerk.Number(CCVars.DiscordRoundEndRoleWebhook) != null)
            return new ClerkPost(Loc.GetString("clerk-lobby-panel-staff"));

        return new ClerkPost(Loc.GetString("clerk-lobby-panel"))
        {
            Buttons = [new ClerkButton(ClerkId.Make(LobbyButton), Loc.GetString("clerk-lobby-button"), ClerkButtonStyle.Green)],
        };
    }

    #region Fields

    private ClerkPost MakePost(int round, string title, string text, uint color, IReadOnlyList<ClerkField> fields)
    {
        return new ClerkPost
        {
            Embeds =
            [
                new ClerkEmbed
                {
                    Title = Loc.GetString(title, ("round", round.ToString())),
                    Text = text,
                    Color = color,
                    Fields = fields,
                },
            ],
        };
    }

    private ClerkField Field(string name, string value, bool inline = true)
    {
        return new ClerkField(Loc.GetString($"clerk-round-field-{name}"), ClerkText.Cut(value, MaxField), inline);
    }

    private ClerkField Players(RoundSnapshot round) => Field("players", round.Players.ToString());

    private ClerkField Map(RoundSnapshot round)
    {
        return Field("map", round.Map is { } map ? ClerkText.ToDiscord(map) : Loc.GetString("clerk-round-no-map"));
    }

    private ClerkField Time(RoundSnapshot round)
    {
        return Field("time",
            Loc.GetString("clerk-round-time", ("hours", (int) round.Time.TotalHours), ("minutes", round.Time.Minutes)));
    }

    private ClerkField Roleplay(RoundSnapshot round) => Field("roleplay", round.Roleplay);

    private ClerkField Mode(string mode) => Field("mode", ClerkText.ToDiscord(mode));

    /// <summary>
    /// Map, length and, if it really ended, the mode.
    /// </summary>
    private List<ClerkField> Results(RoundSnapshot round)
    {
        var fields = new List<ClerkField> { Map(round), Time(round) };
        if (_end is { Mode: { } mode } end && end.Round == round.Round)
            fields.Add(Mode(mode));
        return fields;
    }

    #endregion

    #region Results. Only during RoundEndMessageEvent.

    /// <summary>
    /// The mode in words, with the one that was drawn if it was a secret one.
    /// </summary>
    private string GetMode(RoundEndMessageEvent round)
    {
        var mode = round.GamemodeTitle == string.Empty ? Loc.GetString("clerk-round-no-mode") : round.GamemodeTitle;
        var query = EntityQueryEnumerator<SecretRuleComponent>();
        while (query.MoveNext(out var secret))
        {
            var preset = secret.Preset;
            if (preset != null && ProtoMan.TryIndex(preset.Value, out var picked))
                return Loc.GetString("clerk-round-mode-secret", ("mode", mode), ("picked", Loc.GetString(picked.ModeTitle)));
        }

        return mode;
    }

    /// <summary>
    /// One line for each kind of antagonist, with how many there were and how many of their objectives they reached.
    /// </summary>
    private List<string> GetAntagonists()
    {
        // As in the summary of the game, a mind counts for its first antagonist role.
        var kinds = new Dictionary<string, (int Count, int Done, int Objectives)>();
        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var uid, out var mind))
        {
            if (!_roles.MindIsAntagonist(uid))
                continue;

            var role = _roles.MindGetAllRoleInfo((uid, mind)).FirstOrDefault(r => r.Antagonist);
            if (role.Name == null)
                continue;

            var kind = kinds.GetValueOrDefault(role.Name);
            kind.Count++;
            foreach (var objective in mind.Objectives)
            {
                kind.Objectives++;
                // The same limit as in the summary of the game.
                if (!TerminatingOrDeleted(objective) && _objectives.GetProgress(objective, (uid, mind)) > 0.99f)
                    kind.Done++;
            }

            kinds[role.Name] = kind;
        }

        return kinds
            .OrderByDescending(k => k.Value.Count)
            .Select(k => Loc.GetString("clerk-round-antagonists",
                ("name", ClerkText.ToDiscord(Loc.GetString(k.Key))),
                ("count", k.Value.Count),
                ("done", k.Value.Done),
                ("objectives", k.Value.Objectives)))
            .ToList();
    }

    /// <summary>
    /// Who won, for the rules that know it, in the words that the game uses.
    /// </summary>
    private List<string> GetWinners()
    {
        var texts = new List<string>();

        var nukeops = EntityQueryEnumerator<NukeopsRuleComponent>();
        while (nukeops.MoveNext(out var rule))
        {
            var type = rule.WinType;
            var prefix = rule.LocalePrefix;
            texts.Add(prefix + type.ToString().ToLowerInvariant());
        }

        var xenomorphs = EntityQueryEnumerator<XenomorphsRuleComponent>();
        while (xenomorphs.MoveNext(out var rule))
        {
            var type = rule.WinType;
            texts.Add("xenomorphs-" + type.ToString().ToLowerInvariant());
        }

        var cults = EntityQueryEnumerator<CosmicCultRuleComponent>();
        while (cults.MoveNext(out var rule))
        {
            var type = rule.WinType;
            texts.Add("cosmiccult-roundend-" + type.ToString().ToLowerInvariant());
        }

        var shadowlings = EntityQueryEnumerator<ShadowlingRuleComponent>();
        while (shadowlings.MoveNext(out var rule))
        {
            var type = rule.WinCondition;
            texts.Add("shadowling-condition-" + type.ToString().ToLowerInvariant());
        }

        // The game shouts these. The clerk does not.
        return texts
            .Distinct()
            .Select(text => ClerkText.ToDiscord(FormattedMessage.RemoveMarkupPermissive(Loc.GetString(text)).Replace('!', '.')))
            .ToList();
    }

    #endregion
}
