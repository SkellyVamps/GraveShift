using Content.Shared.Actions.Events;
using Content.Shared.Popups;
using Content.Shared.Whitelist;

namespace Content.Goobstation.Shared.Wraith.Actions;

public sealed partial class WraithActionUserWhitelistSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WraithActionUserWhitelistComponent, ActionAttemptEvent>(OnActionAttempt);
    }

    private void OnActionAttempt(Entity<WraithActionUserWhitelistComponent> ent, ref ActionAttemptEvent args)
    {
        if (_whitelist.IsWhitelistPass(ent.Comp.Whitelist, args.User))
            return;

        if (ent.Comp.Popup.HasValue)
            _popup.PopupEntity(Loc.GetString(ent.Comp.Popup), args.User, args.User, PopupType.MediumCaution);

        args.Cancelled = true;
    }
}
