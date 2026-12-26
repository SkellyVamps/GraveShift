// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

// Station Systems: the controls of an engine ask someone Unfamiliar to press again. The question whether a window may
// open comes several times for one press: again for each tick the client predicts anew, and once more when the window
// opens. So the answer must depend on nothing but the time of the warning.
public abstract partial class SharedCrewSkillsSystem
{
    [Dependency] private SharedPopupSystem _popupSystem = default!;

    private static readonly ProtoId<CrewSkillEffectPrototype> EngineWarning = "EngineWarning";

    /// <summary>
    /// A press this soon after the warning is taken for a double click, not for an answer.
    /// </summary>
    public static readonly TimeSpan EngineWarningMin = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// After this long the warning is forgotten and the next press gives it again.
    /// </summary>
    public static readonly TimeSpan EngineWarningMax = TimeSpan.FromSeconds(10);

    private void InitializeEngines()
    {
        SubscribeLocalEvent<CrewSkillsComponent, UserOpenActivatableUIAttemptEvent>(OnOpenControls);
    }

    private void OnOpenControls(Entity<CrewSkillsComponent> ent, ref UserOpenActivatableUIAttemptEvent args)
    {
        // A silent question comes from the right-click menu, which only wants to know whether to list the action.
        if (args.Cancelled
            || args.Silent
            || !HasComp<CrewSkillEngineControlsComponent>(args.Target)
            || !(GetFactor(ent, EngineWarning) > 0f))
            return;

        var machine = GetNetEntity(args.Target);
        var since = _timing.CurTime - ent.Comp.EngineWarnedAt;
        var warned = ent.Comp.WarnedEngine == machine && since >= TimeSpan.Zero && since <= EngineWarningMax;

        if (warned && since >= EngineWarningMin)
            return;

        args.Cancel();
        if (warned)
            return;

        ent.Comp.WarnedEngine = machine;
        ent.Comp.EngineWarnedAt = _timing.CurTime;
        Dirty(ent);
        _popupSystem.PopupEntity(Loc.GetString("crew-skills-engine-warning"), args.Target, ent.Owner, PopupType.Medium);
    }
}
