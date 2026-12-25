using Content.Server.Chat.Systems;
using Content.Server.Popups;
using Content.Server.RoundEnd;
using Content.Server.Zombies;
using Content.Shared.GameTicking.Components;
using Content.Shared.GameTicking.Rules;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Zombies;
using Robust.Shared.Audio; // Goobstation
using Robust.Shared.Audio.Systems; // Goobstation
using Robust.Shared.Player; // Goobstation

namespace Content.Server.GameTicking.Rules;

public sealed partial class ServerZombieRuleSystem : ZombieRuleSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private ZombieSystem _zombie = default!;
    [Dependency] private SharedAudioSystem _audio = default!; // Goobstation

    protected override void ActiveTick(EntityUid uid, ZombieRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);
        if (!component.NextRoundEndCheck.HasValue || component.NextRoundEndCheck > Timing.CurTime)
            return;
        CheckRoundEnd(component);
        component.NextRoundEndCheck = Timing.CurTime + component.EndCheckDelay;
    }

    /// <summary>
    ///     The big kahoona function for checking if the round is gonna end
    /// </summary>
    private void CheckRoundEnd(ZombieRuleComponent zombieRuleComponent)
    {
        var healthy = GetHealthyHumans();
        if (healthy.Count == 1) // Only one human left. spooky
            _popup.PopupEntity(Loc.GetString("zombie-alone"), healthy[0], healthy[0]);

        // goob edit - early outbreak announcement
        if (GetInfectedFraction(false) > zombieRuleComponent.ZombieShuttleCallPercentage / 5f && !zombieRuleComponent.StartAnnounced)
        {
            zombieRuleComponent.StartAnnounced = true;
            foreach (var station in Station.GetStations())
            {
                _chat.DispatchStationAnnouncement(station,
                    Loc.GetString("zombie-start-announcement"),
                    colorOverride: Color.Pink);
            }
            _audio.PlayGlobal(new ResolvedPathSpecifier("/Audio/Announcements/outbreak7.ogg"), Filter.Broadcast(), true, AudioParams.Default.WithVolume(-2f));
        }

        if (GetInfectedFraction(false) > zombieRuleComponent.ZombieShuttleCallPercentage && !_roundEnd.IsRoundEndRequested())
        {
            foreach (var station in Station.GetStations())
            {
                _chat.DispatchStationAnnouncement(station, Loc.GetString("zombie-shuttle-call"), colorOverride: Color.Crimson);
            }

            _audio.PlayGlobal(new ResolvedPathSpecifier("/Audio/_Goobstation/Announcements/violet.ogg"), Filter.Broadcast(), true, AudioParams.Default.WithVolume(-2f)); // Goobstation
            _roundEnd.DoRoundEndBehavior(zombieRuleComponent.ZombieRoundEndBehavior, zombieRuleComponent.ZombieEvacShuttleTime);
        }

        // we include dead for this count because we don't want to end the round
        // when everyone gets on the shuttle.
        if (GetInfectedFraction(true) >= 1) // Oops, all zombies // # Goob - include people off the station (on shuttle) genius
            _roundEnd.EndRound();
    }

    [SubscribeLocalEvent]
    private void OnZombifySelf(EntityUid uid, IncurableZombieComponent component, ZombifySelfActionEvent args)
    {
        _zombie.ZombifyEntity(uid);
        if (component.Action != null)
            Del(component.Action.Value);
    }
}
