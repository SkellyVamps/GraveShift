// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Disposal.Unit;
using Content.Shared.Disposal.Tube;

namespace Content.Goobstation.Shared.Disposals;

/// <summary>
/// Sends everything in a <see cref="DisposalBlockerComponent"/> pipe out of its first exit, whichever way it came in.
/// </summary>
public sealed partial class DisposalBlockerSystem : EntitySystem
{
    [Dependency] private DisposalTubeSystem _disposalTube = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<DisposalBlockerComponent, GetDisposalsNextDirectionEvent>(OnGetBlockerNextDirection, before: new[] { typeof(DisposalTubeSystem) });
    }

    private void OnGetBlockerNextDirection(Entity<DisposalBlockerComponent> ent, ref GetDisposalsNextDirectionEvent args)
    {
        if (args.Handled || !TryComp<DisposalTubeComponent>(ent, out var tube))
            return;

        var exits = _disposalTube.GetTubeConnectableDirections((ent, tube));
        if (exits.Length == 0)
            return;

        args.Next = exits[0];
        args.Handled = true;
    }
}
