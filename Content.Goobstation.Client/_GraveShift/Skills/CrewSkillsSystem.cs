// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.CharacterInfo;
using Content.Goobstation.Shared._GraveShift.Skills;
using Robust.Client.Player;

namespace Content.Goobstation.Client._GraveShift.Skills;

/// <summary>
/// Shows the player's own skills in the character window. The server sends finished numbers, so there is
/// nothing to work out here.
/// </summary>
public sealed partial class CrewSkillsSystem : SharedCrewSkillsSystem
{
    [Dependency] private IPlayerManager _player = default!;

    /// <summary>
    /// The skills of the player's own character changed, appeared or went away.
    /// </summary>
    public event Action? OwnSkillsChanged;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CharacterInfoSystem.GetCharacterInfoControlsEvent>(OnGetControls);
        SubscribeLocalEvent<CrewSkillsComponent, AfterAutoHandleStateEvent>(OnState);
        SubscribeLocalEvent<CrewSkillsComponent, ComponentRemove>(OnRemove);
    }

    private void OnGetControls(ref CharacterInfoSystem.GetCharacterInfoControlsEvent ev)
    {
        if (HasComp<CrewSkillsComponent>(ev.Entity))
            ev.Controls.Add(new CrewSkillsControl(this, ev.Entity));
    }

    private void OnState(Entity<CrewSkillsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        Changed(ent);
    }

    private void OnRemove(Entity<CrewSkillsComponent> ent, ref ComponentRemove args)
    {
        Changed(ent);
    }

    private void Changed(EntityUid uid)
    {
        if (!TerminatingOrDeleted(uid))
        {
            var ev = new CrewSkillsChangedEvent();
            RaiseLocalEvent(uid, ref ev);
        }

        if (_player.LocalEntity == uid)
            OwnSkillsChanged?.Invoke();
    }

    /// <summary>
    /// The skills of a body, null when it has none.
    /// </summary>
    public CrewSkillsComponent? GetSkills(EntityUid uid)
    {
        return TryComp<CrewSkillsComponent>(uid, out var skills) && skills.LifeStage < ComponentLifeStage.Removing ? skills : null;
    }
}
