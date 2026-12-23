// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Server.GameTicking;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Players;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Merits;

// The right-click option on a person. It opens the small crew ledger window on that person's profile, with
// the change form open, for a rank holder who carries the PDA that was issued to them.
//
// The option is offered on everyone who can have a mind, whoever they are, and says the same thing for
// everyone it cannot open: it must not tell crew from anyone else, and it must not put a name to a face the
// rank holder cannot recognise. So it opens only when the person looks like the crew member the ledger lists.
public sealed partial class MeritSystem
{
    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Rsi(new ResPath("/Textures/Objects/Misc/bureaucracy.rsi"), "paper");

    /// <summary>
    /// Whether a player may use the right-click option at all right now: a rank holder in their own living
    /// body, in a running round, who carries the PDA that was issued to them when their rank needs one.
    /// </summary>
    public bool MayUseVerb(ICommonSession session, EntityUid user)
    {
        return _enabled
               && _ticker.RunLevel == GameRunLevel.InRound
               && session.AttachedEntity == user
               && session.GetMind() is { } mind
               && TryGetRank(mind, out _)
               && IsFitGiver(mind, out _, out var account)
               && account == session.UserId
               && (!NeedsPda(mind) || CarriesIssuedPda(mind, user));
    }

    private void OnGetVerbs(GetVerbsEvent<Verb> args)
    {
        if (args.User == args.Target
            || !HasComp<MindContainerComponent>(args.Target)
            || !_player.TryGetSessionByEntity(args.User, out var session)
            || !MayUseVerb(session, args.User))
            return;

        var user = args.User;
        var target = args.Target;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("merits-verb-change"),
            Message = Loc.GetString("merits-verb-change-tooltip"),
            Icon = VerbIcon,
            Act = () => OpenField(session, user, target),
        });
    }

    /// <summary>
    /// What choosing the right-click option does: opens the small crew ledger window of a player on the
    /// profile of the person they chose.
    /// </summary>
    /// <returns>Whether the window was opened. When it was not, the player is told one thing for every reason.</returns>
    public bool OpenField(ICommonSession session, EntityUid user, EntityUid target)
    {
        if (!MayUseVerb(session, user) || session.GetMind() is not { } mind)
            return false;

        if (!TryComp<MindContainerComponent>(target, out var container)
            || container.Mind is not { } targetMind
            || !TryComp<MindComponent>(targetMind, out var targetComp)
            || !_crew.ContainsKey(targetMind)
            || !CanView(mind, targetMind, out _, out _, out _)
            // Someone whose face is hidden, or who shows another name, is nobody the ledger knows.
            || !string.Equals(
                Identity.Name(target, EntityManager, user),
                CharacterName(targetMind, targetComp),
                StringComparison.Ordinal))
        {
            _popup.PopupEntity(Loc.GetString("merits-verb-fail"), target, session);
            return false;
        }

        var token = GetToken(targetMind);
        _fieldGrant[mind] = token;

        RaiseNetworkEvent(new MeritOpenWindowEvent(token), session);
        return true;
    }
}
