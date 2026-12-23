// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared._GraveShift.Merits;
using Content.Shared.CartridgeLoader;
using Content.Shared.Database;
using Content.Shared.PDA;
using Content.Shared.Players;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Merits;

// The crew ledger and the PDA it is bound to. A rank holder's requests are answered only when they come from
// the crew ledger of the PDA that was issued to them when they joined, while they have that PDA open. Someone
// else's PDA, a PDA picked up later and a PDA that is closed all get the same refusal. The one exception is
// the right-click option on a person (MeritSystem.Verbs.cs).
public sealed partial class MeritSystem
{
    // The PDA each mind was issued when it spawned. Round state, cleared on round restart.
    private readonly Dictionary<EntityUid, EntityUid> _issuedPda = new();

    // The one crew member each rank holder last picked with the right-click option, by roster token. For
    // that person the small window answers while the issued PDA is carried, open or not.
    private readonly Dictionary<EntityUid, int> _fieldGrant = new();

    // The body each mind joined the round in, for the portrait of a record.
    private readonly Dictionary<EntityUid, NetEntity> _spawnBody = new();

    private void ClearLedger()
    {
        _issuedPda.Clear();
        _fieldGrant.Clear();
        _spawnBody.Clear();
    }

    /// <summary>
    /// Whether a body carries the PDA that was issued to a mind: in the PDA slot, a hand or a pocket, not
    /// inside a bag.
    /// </summary>
    public bool CarriesIssuedPda(EntityUid mindId, EntityUid body)
    {
        return _issuedPda.TryGetValue(mindId, out var issued)
               && Exists(issued)
               && _containers.IsEntityInContainer(issued)
               && Transform(issued).ParentUid == body;
    }

    /// <summary>
    /// Remembers, once per mind, the PDA a character spawned with: the one in its id slot.
    /// </summary>
    public void IssuePda(EntityUid mob, EntityUid mindId)
    {
        if (_issuedPda.ContainsKey(mindId))
            return;

        if (_inventory.TryGetSlotEntity(mob, "id", out var item) && HasComp<PdaComponent>(item))
            _issuedPda[mindId] = item.Value;
    }

    /// <summary>
    /// The PDA that was issued to a mind, null when it spawned without one.
    /// </summary>
    public EntityUid? IssuedPda(EntityUid mindId)
    {
        return _issuedPda.TryGetValue(mindId, out var pda) ? pda : null;
    }

    /// <summary>
    /// Whether a mind's requests as a rank holder must come from the PDA issued to it. Not when the rule is
    /// switched off, and not for a job that comes without a PDA and has the action button in its place (the
    /// station AI).
    /// </summary>
    public bool NeedsPda(EntityUid mindId)
    {
        return _cfg.GetCVar(MeritCVars.OwnPda)
               && !(CrewJob(mindId) is { } job && TryGetRules(out var rules) && rules.ActionJobs.Contains(job));
    }

    /// <summary>
    /// Whether a request of a player, made as this mind and naming this PDA, comes from the crew ledger it
    /// must come from: the PDA is the one issued to the mind, and the player has that PDA open right now.
    /// Everything else a request needs (the rank, a living body of one's own) is asked where it is handled.
    /// </summary>
    /// <param name="token">
    /// The roster token the request is about, if it is about one person. A request about the person the
    /// player last picked with the right-click option is also answered while the PDA is carried but closed.
    /// </param>
    public bool PassesPdaRule(ICommonSession session, EntityUid mindId, NetEntity? pda, int? token = null)
    {
        // Someone without a rank is refused for that, where the request is handled, and not for a PDA.
        if (!NeedsPda(mindId) || !TryGetRank(mindId, out _))
            return true;

        return pda is { } named
               && TryGetEntity(named, out var uid)
               && _issuedPda.TryGetValue(mindId, out var issued)
               && issued == uid
               && session.GetMind() == mindId
               && session.AttachedEntity is { } actor
               && (_ui.IsUiOpen(issued, PdaUiKey.Key, actor)
                   || token is { } about
                   && _fieldGrant.TryGetValue(mindId, out var granted)
                   && granted == about
                   && CarriesIssuedPda(mindId, actor));
    }

    private bool HasProgram(EntityUid pda, EntProtoId program)
    {
        foreach (var installed in _cartridgeLoader.GetAllPrograms(pda))
        {
            if (MetaData(installed).EntityPrototype?.ID == program.Id)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Puts the crew ledger and the service record on the PDA issued to a rank holder. A PDA holds a fixed
    /// number of programs and refuses another one without a word (the Head of Security's comes with seven
    /// of eight), so room is made first: the PDA's disk grows to what is used plus what is needed. The
    /// ledger goes on first.
    /// </summary>
    /// <returns>
    /// False for a mind that holds no rank by the job it spawned with, or that was issued no PDA: nothing
    /// was done, and the caller installs the service record the ordinary way.
    /// </returns>
    public bool InstallPrograms(EntityUid mindId)
    {
        if (!TryGetSpawnRank(mindId, out _)
            || !_issuedPda.TryGetValue(mindId, out var pda)
            || !TryComp<CartridgeLoaderComponent>(pda, out var loader))
            return false;

        var ledger = !HasProgram(pda, LedgerCartridge);
        var record = !HasProgram(pda, RecordCartridge);

        _cartridgeLoader.EnsureDiskSpace(
            (pda, loader),
            _cartridgeLoader.UsedDiskSpace(pda) + (ledger ? 1 : 0) + (record ? 1 : 0));

        if (ledger && !_cartridgeLoader.InstallProgram((pda, loader), LedgerCartridge, deinstallable: false))
            Log.Error($"Could not install the crew ledger on {ToPrettyString(pda)}");

        if (record && !_cartridgeLoader.InstallProgram((pda, loader), RecordCartridge, deinstallable: false))
            Log.Error($"Could not install the service record on {ToPrettyString(pda)}");

        return true;
    }

    /// <summary>
    /// An administrator's remedy for a lost or destroyed PDA: the PDA the player carries (in the id slot,
    /// else in a hand) becomes the one issued to their character, and gets the programs if they hold a rank.
    /// </summary>
    /// <returns>The PDA that was bound, null when the player has no character or carries no PDA.</returns>
    public EntityUid? Rebind(ICommonSession session, string adminName = "An administrator")
    {
        if (session.GetMind() is not { } mindId || session.AttachedEntity is not { } body)
            return null;

        EntityUid? found = null;
        if (_inventory.TryGetSlotEntity(body, "id", out var item) && HasComp<PdaComponent>(item))
        {
            found = item;
        }
        else
        {
            foreach (var held in _hands.EnumerateHeld(body))
            {
                if (!HasComp<PdaComponent>(held))
                    continue;

                found = held;
                break;
            }
        }

        if (found is not { } pda)
            return null;

        _issuedPda[mindId] = pda;

        if (_enabled)
            InstallPrograms(mindId);

        AdminLog(LogImpact.Medium,
            $"{adminName} bound {ToPrettyString(pda)} to {session.Name} ({EntryName(mindId)}) as the PDA issued to them");

        SendState(session);
        return pda;
    }
}
