// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Strip;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Shared._GraveShift.HardsuitInjector;

/// <summary>
/// Shared, predicted half of the hardsuit injector: the cartridge slot, the compartment state, the wearer's actions,
/// the verbs for other people and the examine text. The injection itself is done by the server.
/// The public methods here are the only writers of <see cref="HardsuitInjectorComponent"/>.
/// </summary>
public sealed partial class HardsuitInjectorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedAdminLogManager _adminLogger = default!;
    [Dependency] private ActionContainerSystem _actionContainer = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private ItemSlotsSystem _itemSlots = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedStrippableSystem _strippable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private static readonly ResPath OpenIcon = new("/Textures/Interface/VerbIcons/open.svg.192dpi.png");
    private static readonly ResPath CloseIcon = new("/Textures/Interface/VerbIcons/close.svg.192dpi.png");
    private static readonly ResPath InsertIcon = new("/Textures/Interface/VerbIcons/insert.svg.192dpi.png");
    private static readonly ResPath EjectIcon = new("/Textures/Interface/VerbIcons/eject.svg.192dpi.png");

    #region Lifecycle

    [SubscribeLocalEvent]
    private void OnComponentInit(Entity<HardsuitInjectorComponent> ent, ref ComponentInit args)
    {
        _itemSlots.AddItemSlot(ent.Owner, HardsuitInjectorComponent.CartridgeSlotId, ent.Comp.CartridgeSlot);

        // The lock is not saved with a map, so always derive it from the compartment state.
        _itemSlots.SetLock(ent.Owner, HardsuitInjectorComponent.CartridgeSlotId, !ent.Comp.Open);
    }

    [SubscribeLocalEvent]
    private void OnComponentRemove(Entity<HardsuitInjectorComponent> ent, ref ComponentRemove args)
    {
        _itemSlots.RemoveItemSlot(ent.Owner, ent.Comp.CartridgeSlot);

        if (TerminatingOrDeleted(ent.Owner))
            return;

        RemoveActionEntity(ref ent.Comp.ToggleActionEntity);
        RemoveActionEntity(ref ent.Comp.InjectActionEntity);
    }

    private void RemoveActionEntity(ref EntityUid? action)
    {
        if (action is not { } uid)
            return;

        action = null;
        _actionContainer.RemoveAction(uid, logMissing: false);

        // The action is useless without the component; do not leave it behind in null-space.
        if (_net.IsServer)
            QueueDel(uid);
    }

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<HardsuitInjectorComponent> ent, ref MapInitEvent args)
    {
        _actionContainer.EnsureAction(ent.Owner, ref ent.Comp.ToggleActionEntity, ent.Comp.ToggleAction);
        _actionContainer.EnsureAction(ent.Owner, ref ent.Comp.InjectActionEntity, ent.Comp.InjectAction);

        _actions.SetToggled(ent.Comp.ToggleActionEntity, ent.Comp.Open);

        // A handled action restarts its cooldown from its use delay, so the two have to match.
        _actions.SetUseDelay(ent.Comp.InjectActionEntity, ent.Comp.Cooldown);

        Dirty(ent);
    }

    #endregion

    #region Actions

    [SubscribeLocalEvent]
    private void OnGetItemActions(Entity<HardsuitInjectorComponent> ent, ref GetItemActionsEvent args)
    {
        if (args.SlotFlags is not { } flags || (flags & ent.Comp.RequiredSlot) == SlotFlags.NONE)
            return;

        args.AddAction(ent.Comp.ToggleActionEntity);
        args.AddAction(ent.Comp.InjectActionEntity);
    }

    [SubscribeLocalEvent]
    private void OnToggleAction(Entity<HardsuitInjectorComponent> ent, ref HardsuitInjectorToggleActionEvent args)
    {
        if (args.Handled)
            return;

        SetOpen(ent, !ent.Comp.Open, args.Performer);
        args.Handled = true;
    }

    #endregion

    #region Verbs

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<HardsuitInjectorComponent> ent, ref GetVerbsEvent<EquipmentVerb> args)
    {
        AddVerbs(ent, args);
    }

    [SubscribeLocalEvent]
    private void OnGetRelayedVerbs(Entity<HardsuitInjectorComponent> ent,
        ref InventoryRelayedEvent<GetVerbsEvent<EquipmentVerb>> args)
    {
        AddVerbs(ent, args.Args);
    }

    private void AddVerbs(Entity<HardsuitInjectorComponent> ent, GetVerbsEvent<EquipmentVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract || args.Hands == null)
            return;

        var user = args.User;
        var worn = TryGetWearer(ent, out var wearer);
        var other = worn && wearer != user;

        // Nobody else may operate the compartment of this suit while it is worn.
        if (other && ent.Comp.StripDelay == null)
            return;

        var open = ent.Comp.Open;

        var toggleVerb = new EquipmentVerb
        {
            Text = Loc.GetString(open ? "hardsuit-injector-verb-close" : "hardsuit-injector-verb-open"),
            Icon = new SpriteSpecifier.Texture(open ? CloseIcon : OpenIcon),
        };

        if (other)
            toggleVerb.Act = () => StartToggleDoAfter(ent, user, wearer, !open);
        else
            toggleVerb.Act = () => SetOpen(ent, !open, user);

        args.Verbs.Add(toggleVerb);

        // The wearer and anyone handling a loose suit use the stock item slot interactions instead.
        if (!other || !open)
            return;

        if (!_itemSlots.TryGetSlot(ent.Owner, HardsuitInjectorComponent.CartridgeSlotId, out var slot))
            return;

        if (slot.HasItem)
        {
            args.Verbs.Add(new EquipmentVerb
            {
                Text = Loc.GetString("hardsuit-injector-verb-eject"),
                Icon = new SpriteSpecifier.Texture(EjectIcon),
                Act = () => EjectForOther(ent, user),
            });
        }
        else if (args.Using is { } used && _itemSlots.CanInsert(ent.Owner, slot, used, user))
        {
            args.Verbs.Add(new EquipmentVerb
            {
                Text = Loc.GetString("hardsuit-injector-verb-load"),
                Icon = new SpriteSpecifier.Texture(InsertIcon),
                Act = () => TryLoadFromHand(ent, user),
            });
        }
    }

    private void EjectForOther(Entity<HardsuitInjectorComponent> ent, EntityUid user)
    {
        if (!_itemSlots.TryGetSlot(ent.Owner, HardsuitInjectorComponent.CartridgeSlotId, out var slot))
            return;

        if (!_itemSlots.TryEjectToHands(ent.Owner, slot, user))
            return;

        if (!TryGetWearer(ent, out var wearer) || wearer == user)
            return;

        _popup.PopupEntity(Loc.GetString("hardsuit-injector-popup-ejected-by-other",
                ("user", Identity.Entity(user, EntityManager))),
            wearer,
            wearer);
    }

    private void StartToggleDoAfter(Entity<HardsuitInjectorComponent> ent, EntityUid user, EntityUid wearer, bool open)
    {
        if (ent.Comp.StripDelay is not { } delay)
            return;

        var (time, stealth) = _strippable.GetStripTimeModifiers(user, wearer, ent.Owner, delay);

        var args = new DoAfterArgs(EntityManager,
            user,
            time,
            new HardsuitInjectorToggleDoAfterEvent(open),
            ent.Owner,
            wearer,
            ent.Owner)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            DistanceThreshold = 2,
            FaceTarget = false,
            Hidden = stealth,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return;

        if (stealth)
            return;

        _popup.PopupEntity(Loc.GetString("strippable-component-alert-owner-interact",
                ("user", Identity.Entity(user, EntityManager)),
                ("item", ent.Owner)),
            wearer,
            wearer,
            PopupType.Large);
    }

    [SubscribeLocalEvent]
    private void OnToggleDoAfter(Entity<HardsuitInjectorComponent> ent, ref HardsuitInjectorToggleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target == null)
            return;

        // Ignore the result if the suit was taken off or changed wearer in the meantime.
        if (!TryGetWearer(ent, out var wearer) || wearer != args.Target)
            return;

        SetOpen(ent, args.Open, args.User);

        _adminLogger.Add(LogType.Stripping,
            LogImpact.Low,
            $"{ToPrettyString(args.User):actor} {(args.Open ? "opened" : "closed")} the injector compartment of {ToPrettyString(ent.Owner):item} worn by {ToPrettyString(wearer):target}");

        args.Handled = true;
    }

    #endregion

    #region Examine

    [SubscribeLocalEvent]
    private void OnExamined(Entity<HardsuitInjectorComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var loaded = TryGetCartridge(ent, out var cartridge);

        if (ent.Comp.Open)
        {
            args.PushMarkup(loaded
                ? Loc.GetString("hardsuit-injector-examine-open-loaded", ("cartridge", Name(cartridge)))
                : Loc.GetString("hardsuit-injector-examine-open-empty"));
        }
        else
        {
            args.PushMarkup(Loc.GetString(loaded
                ? "hardsuit-injector-examine-closed-loaded"
                : "hardsuit-injector-examine-closed-empty"));
        }

        var remaining = ent.Comp.NextInjectTime - _timing.CurTime;
        if (remaining > TimeSpan.Zero)
        {
            args.PushMarkup(Loc.GetString("hardsuit-injector-examine-recycling",
                ("seconds", (int) Math.Ceiling(remaining.TotalSeconds))));
        }
    }

    #endregion

    #region Public API

    /// <summary>
    /// Returns the entity wearing the suit in the slot the injector needs.
    /// </summary>
    public bool TryGetWearer(Entity<HardsuitInjectorComponent> ent, out EntityUid wearer)
    {
        wearer = default;

        if (!_inventory.InSlotWithFlags(ent.Owner, ent.Comp.RequiredSlot))
            return false;

        wearer = Transform(ent.Owner).ParentUid;
        return wearer.IsValid();
    }

    /// <summary>
    /// Opens or closes the compartment. The cartridge can only be loaded or removed while it is open.
    /// </summary>
    /// <param name="user">The entity operating the compartment, if any. Gets the sound prediction and a popup.</param>
    public void SetOpen(Entity<HardsuitInjectorComponent> ent, bool open, EntityUid? user)
    {
        if (ent.Comp.Open == open)
            return;

        ent.Comp.Open = open;
        Dirty(ent);

        _itemSlots.SetLock(ent.Owner, HardsuitInjectorComponent.CartridgeSlotId, !open);
        _actions.SetToggled(ent.Comp.ToggleActionEntity, open);
        _audio.PlayPredicted(open ? ent.Comp.OpenSound : ent.Comp.CloseSound, ent.Owner, user);

        if (user is not { } userUid)
            return;

        string message;
        if (!open)
            message = Loc.GetString("hardsuit-injector-popup-closed");
        else if (TryGetCartridge(ent, out var cartridge))
            message = Loc.GetString("hardsuit-injector-popup-opened-loaded", ("cartridge", Name(cartridge)));
        else
            message = Loc.GetString("hardsuit-injector-popup-opened-empty");

        _popup.PopupEntity(message, ent.Owner, userUid);
    }

    /// <summary>
    /// Returns the cartridge that is currently loaded.
    /// </summary>
    public bool TryGetCartridge(Entity<HardsuitInjectorComponent> ent, out EntityUid cartridge)
    {
        cartridge = default;

        if (!_itemSlots.TryGetSlot(ent.Owner, HardsuitInjectorComponent.CartridgeSlotId, out var slot)
            || slot.Item is not { } item)
            return false;

        cartridge = item;
        return true;
    }

    /// <summary>
    /// Moves the cartridge in the user's active hand into the compartment. Fails while the compartment is closed.
    /// </summary>
    public bool TryLoadFromHand(Entity<HardsuitInjectorComponent> ent, EntityUid user)
    {
        if (!_itemSlots.TryGetSlot(ent.Owner, HardsuitInjectorComponent.CartridgeSlotId, out var slot))
            return false;

        if (!_itemSlots.TryInsertFromHand(ent.Owner, slot, user))
            return false;

        if (TryGetWearer(ent, out var wearer) && wearer != user)
        {
            _popup.PopupEntity(Loc.GetString("hardsuit-injector-popup-loaded-by-other",
                    ("user", Identity.Entity(user, EntityManager))),
                wearer,
                wearer);
        }

        return true;
    }

    /// <summary>
    /// Whether the injector has finished recycling.
    /// </summary>
    public bool IsReady(Entity<HardsuitInjectorComponent> ent)
    {
        return _timing.CurTime >= ent.Comp.NextInjectTime;
    }

    /// <summary>
    /// Time left until the injector has finished recycling. Never negative.
    /// </summary>
    public TimeSpan GetRemainingCooldown(Entity<HardsuitInjectorComponent> ent)
    {
        var remaining = ent.Comp.NextInjectTime - _timing.CurTime;
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    /// <summary>
    /// Starts the full recycle time, for the injector and for its action button.
    /// </summary>
    public void StartCooldown(Entity<HardsuitInjectorComponent> ent)
    {
        ent.Comp.NextInjectTime = _timing.CurTime + ent.Comp.Cooldown;
        ent.Comp.RescueShortened = false;
        Dirty(ent);

        _actions.SetCooldown(ent.Comp.InjectActionEntity, ent.Comp.Cooldown);
    }

    /// <summary>
    /// Cuts a running recycle time down so that the injector is ready <see cref="HardsuitInjectorComponent.RescueCooldown"/>
    /// after its previous shot. Used when a cartridge is loaded into the suit of a critical wearer.
    /// </summary>
    /// <returns>The remaining wait. Zero if the injector is ready.</returns>
    public TimeSpan ShortenCooldownForRescue(Entity<HardsuitInjectorComponent> ent)
    {
        var now = _timing.CurTime;

        // Only a full recycle time may be cut, and only once: NextInjectTime - Cooldown is the time of the last shot
        // only until the first cut. Without this, loading twice would fire sooner than the rescue gap allows.
        if (ent.Comp.RescueCooldown is not { } rescue || ent.Comp.RescueShortened || ent.Comp.NextInjectTime <= now)
            return GetRemainingCooldown(ent);

        var earliest = ent.Comp.NextInjectTime - ent.Comp.Cooldown + rescue;
        if (earliest < ent.Comp.NextInjectTime)
        {
            ent.Comp.NextInjectTime = earliest;
            ent.Comp.RescueShortened = true;
            Dirty(ent);

            if (earliest > now)
                _actions.SetCooldown(ent.Comp.InjectActionEntity, now, earliest);
            else
                _actions.ClearCooldown(ent.Comp.InjectActionEntity);
        }

        return GetRemainingCooldown(ent);
    }

    #endregion
}
