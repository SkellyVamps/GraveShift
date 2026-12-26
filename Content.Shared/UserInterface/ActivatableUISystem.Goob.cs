using Content.Shared.Interaction;
using Robust.Shared.Network;

namespace Content.Shared.UserInterface;

public sealed partial class ActivatableUISystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private INetManager _net = default!; // GraveShift

    private bool InteractUI(EntityUid user, EntityUid uiEntity, ActivatableUIComponent aui)
    {
        var interactionParticle = false;
        return InteractUI(user, uiEntity, aui, ref interactionParticle);
    }

    private bool InteractUI(EntityUid user, Entity<ActivatableUIComponent> ui)
    {
        var interactionParticle = false;
        var handled = InteractUI(user, ui, ui, ref interactionParticle);
        _interaction.DoContactInteraction(user, ui, null, true, interactionParticles: interactionParticle);
        return handled;
    }
}
