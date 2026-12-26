using Content.Shared.Guardian.Components;
using Content.Shared.Polymorph;

namespace Content.Shared.Guardian;

public sealed partial class GuardianSystem
{
    private bool _pullingGuardian;

    private void PullGuardianToHost(
        Entity<GuardianComponent> guardian,
        TransformComponent hostXform,
        TransformComponent guardianXform)
    {
        if (_pullingGuardian)
            return;

        _pullingGuardian = true;
        try
        {
            if (hostXform.MapID != guardianXform.MapID)
            {
                // GraveShift - a client may only have lost sight of one of them.
                if (_net.IsServer)
                    _transform.SetCoordinates(guardian, guardianXform, hostXform.Coordinates);
                return;
            }

            var hostPos = _transform.WithEntityId(hostXform.Coordinates, guardianXform.ParentUid).Position;
            var diff = guardianXform.LocalPosition - hostPos;
            if (diff.LengthSquared() < 0.0001f)
            {
                _transform.SetLocalPosition(guardian, hostPos, guardianXform);
                return;
            }

            var newDiff = diff.Normalized() * guardian.Comp.DistanceAllowed * 0.95f;
            _transform.SetLocalPosition(guardian, hostPos + newDiff, guardianXform);
        }
        finally
        {
            _pullingGuardian = false;
        }
    }

    [SubscribeLocalEvent]
    private void OnHostPolymorphed(Entity<GuardianHostComponent> ent, ref PolymorphedEvent args)
    {
        if (args.NewEntity == ent.Owner
            || ent.Comp.HostedGuardian is not { } guardian
            || !_guardianQuery.TryComp(guardian, out var guardianComp))
            return;

        var newHost = EnsureComp<GuardianHostComponent>(args.NewEntity);
        if (newHost.HostedGuardian != null && newHost.HostedGuardian != guardian)
            return;

        if (ent.Comp.GuardianContainer.Contains(guardian))
        {
            _container.Remove(guardian, ent.Comp.GuardianContainer);
            _container.Insert(guardian, newHost.GuardianContainer);
        }

        ent.Comp.HostedGuardian = null;
        newHost.HostedGuardian = guardian;
        guardianComp.Host = args.NewEntity;
        Dirty(ent);
        Dirty(args.NewEntity, newHost);
        Dirty(guardian, guardianComp);

        _faction.IgnoreEntity(guardian, args.NewEntity);

        // GraveShift - a released guardian was dragged away with the old body, so bring it back at once.
        CheckGuardianMove(args.NewEntity, guardian);
    }
}
