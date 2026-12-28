// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using Content.Goobstation.Common.Pirates;
using Content.Goobstation.Common.AlmanacBlade; // Goobstation
using System.Linq;
using Content.Server.Cargo.Components;
using Content.Shared.Cargo;
using Content.Shared.Cargo.BUI;
using Content.Shared.Cargo.Components;
using Content.Shared.Cargo.Events;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Database;
using Content.Shared.Emag.Systems;
using Content.Shared.Interaction;
using Content.Shared.Paper;
using Content.Shared.Radio;
using Content.Shared.Station.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server.Cargo.Systems;

public sealed partial class CargoSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private EmagSystem _emag = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [SubscribeLocalEvent]
    private void OnInit(Entity<CargoOrderConsoleComponent> ent, ref ComponentInit args)
    {
        var station = _station.GetOwningStation(ent.Owner);
        UpdateOrderState(ent.Owner, station);
    }

    [SubscribeLocalEvent]
    private void OnStationInit(EntityUid uid, StationCargoOrderDatabaseComponent orderDatabase, ComponentInit args)
    {
        orderDatabase.NextOrderCheck = Timing.CurTime + orderDatabase.OrderCheckDelay;
    }

    [SubscribeLocalEvent]
    private void OnInteractUsing(Entity<CargoOrderConsoleComponent> ent, ref InteractUsingEvent args)
    {
        if (_cashQuery.HasComp(args.Used))
        {
            OnInteractUsingCash(ent, ref args);
        }
        else if (
            _slipQuery.TryComp(args.Used, out var slip)
            && ent.Comp.Mode == CargoOrderConsoleMode.DirectOrder
        )
        {
            OnInteractUsingSlip(ent, ref args, slip);
        }
    }

    [SubscribeLocalEvent]
    private void OnEmagged(Entity<CargoOrderConsoleComponent> ent, ref GotEmaggedEvent args)
    {
        if (!_emag.CompareFlag(args.Type, EmagType.Interaction)
            || _emag.CheckFlag(ent, EmagType.Interaction))
            return;

        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnRemoveOrderMessage(Entity<CargoOrderConsoleComponent> ent, ref CargoConsoleRemoveOrderMessage args)
    {
        var station = _station.GetOwningStation(ent.Owner);

        // PrintSlip consoles can't remove orders as they can't add orders manually.
        if (ent.Comp.Mode == CargoOrderConsoleMode.PrintSlip
            || !OnSameMap(ent.Owner, station)
            || !TryGetOrderDatabase(station, out var orderDatabase))
            return;

        RemoveOrder(station.Value, args.OrderId, orderDatabase);
    }

    [SubscribeLocalEvent]
    private void OnOrderUIOpened(Entity<CargoOrderConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        var station = _station.GetOwningStation(ent.Owner);
        UpdateOrderState(ent.Owner, station);
    }

    [SubscribeLocalEvent]
    private void OnAddOrderMessage(Entity<CargoOrderConsoleComponent> ent, ref CargoConsoleAddOrderMessage args)
    {
        if (args.Actor is not { Valid: true } player || args.Amount <= 0)
            return;

        var stationUid = _station.GetOwningStation(ent.Owner);
        if (!OnSameMap(ent.Owner, stationUid)
            || !TryGetOrderDatabase(stationUid, out var orderDatabase)
            || !ProtoMan.Resolve<CargoProductPrototype>(args.CargoProductId, out var product)
            || !GetAvailableProducts(ent).Contains(args.CargoProductId))
            return;

        if (ent.Comp.Mode == CargoOrderConsoleMode.PrintSlip)
        {
            OnAddOrderMessageSlipPrinter(ent, args, product);
            return;
        }

        var id = GenerateOrderId(orderDatabase);
        // GoobStation - cooldown on Cargo Orders (specifically gamba)
        var order = new CargoOrderData(id, product.Product, product.Name, product.Cost, args.Amount, args.Requester, args.Reason, ent.Comp.Account, product.Cooldown)
        {
            RadioChannel = ent.Comp.AnnouncementChannel,
        };
        if (!TryAddOrder(stationUid.Value, order, orderDatabase))
        {
            PlayDenySound(ent);
            return;
        }

        // Log order addition
        _adminLogger.Add(
            LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(player):user} added order [orderId:{order.OrderId}, quantity:{order.OrderQuantity}, product:{order.ProductId}, requester:{order.Requester}, reason:{order.Reason}]"
        );
    }

    [SubscribeLocalEvent]
    private void OnApproveOrderMessage(Entity<CargoOrderConsoleComponent> ent, ref CargoConsoleApproveOrderMessage args)
    {
        if (args.Actor is not { Valid: true } player)
            return;

        if (ent.Comp.Mode != CargoOrderConsoleMode.DirectOrder)
            return;

        if (!_accessReaderSystem.IsAllowed(player, ent.Owner))
        {
            _popup.PopupCursor(Loc.GetString("cargo-console-order-not-allowed"), args.Actor);
            PlayDenySound(ent);
            return;
        }

        // goob edit - resource siphon blocking access
        var eqe = EntityQueryEnumerator<ResourceSiphonComponent>();
        while (eqe.MoveNext(out var sip))
        {
            // it's over. the crew won't know what hit em.
            if (sip.Active)
            {
                _popup.PopupCursor(Loc.GetString("console-block-something"), args.Actor);
                PlayDenySound(ent);
                return;
            }
        }
        // goob edit end

        var station = _station.GetOwningStation(ent.Owner);

        // No station to deduct from.
        if (
            !OnSameMap(ent.Owner, station)
            || !_bankQuery.TryComp(station, out var bank)
            || !_stationQuery.TryComp(station, out var stationData)
            || !TryGetOrderDatabase(station, out var orderDatabase)
        )
        {
            _popup.PopupCursor(Loc.GetString("cargo-console-station-not-found"), args.Actor);
            PlayDenySound(ent);
            return;
        }

        // Find our order again. It might have been dispatched or approved already
        var orderId = args.OrderId;
        var order = orderDatabase.Orders.Find(order => orderId == order.OrderId && !order.Approved);
        if (order == null || !ProtoMan.Resolve(order.Account, out var account))
            return;

        // Invalid order
        if (!ProtoMan.HasIndex<EntityPrototype>(order.ProductId)) // Goobstation - orders store the entity prototype id
        {
            _popup.PopupCursor(Loc.GetString("cargo-console-invalid-product"), args.Actor);
            PlayDenySound(ent);
            return;
        }

        var amount = GetOutstandingOrderCount((station.Value, orderDatabase), order.Account);
        var capacity = orderDatabase.Capacity;

        // Too many orders, avoid them getting spammed in the UI.
        if (amount + order.OrderQuantity > capacity)
        {
            _popup.PopupCursor(Loc.GetString("cargo-console-too-many"), args.Actor);
            PlayDenySound(ent);
            return;
        }

        var cost = order.Price * order.OrderQuantity; // Goobstation - price is stored on the order
        var accountBalance = GetBalanceFromAccount((station.Value, bank), order.Account);
        var missing = cost - accountBalance;

        // Not enough balance
        if (missing > 0)
        {
            _popup.PopupCursor(Loc.GetString("cargo-console-insufficient-funds", ("missing", missing), ("cost", cost)), args.Actor);
            PlayDenySound(ent);
            return;
        }

        // GoobStation - cooldown on Cargo Orders (specifically gamba)
        if (order.Cooldown > 0)
        {
            if (orderDatabase.ProductCooldownTime.TryGetValue(order.ProductId, out var cooldownTime) && cooldownTime > _timing.CurTime)
            {
                var timeLeft = (cooldownTime - _timing.CurTime);
                (int count, string units) timeInfo = (timeLeft.Minutes > 0) ? (timeLeft.Minutes, "minutes") : (timeLeft.Seconds, "seconds");
                _popup.PopupCursor(Loc.GetString("cargo-console-cooldown-active", ("product", order.ProductName), ("timeCount", timeInfo.count), ("timeUnits", timeInfo.units)), args.Actor);
                PlayDenySound(ent);
                return;
            }
            if (order.OrderQuantity > 1)
            {
                _popup.PopupCursor(Loc.GetString("cargo-console-cooldown-count", ("product", order.ProductName)), args.Actor);
                PlayDenySound(ent);
                return;
            }
        }

        order.ApprovingConsole = GetNetEntity(ent.Owner);
        order.Approved = true;

        // GoobStation - cooldown on Cargo Orders (specifically gamba)
        if (order.Cooldown > 0)
        {
            orderDatabase.ProductCooldownTime[order.ProductId] = _timing.CurTime + TimeSpan.FromSeconds(order.Cooldown);
        }

        _audio.PlayPvs(ApproveSound, ent.Owner);

        if (!_emag.CheckFlag(ent.Owner, EmagType.Interaction))
        {
            order.SetApproverData(_identity.GetIdentityShortInfo(player, ent.Owner));
            var message = Loc.GetString(
                "cargo-console-unlock-approved-order-broadcast",
                ("productName", Loc.GetString(order.ProductName)),
                ("orderAmount", order.OrderQuantity),
                ("approver", order.Approver ?? string.Empty),
                ("cost", cost)
            );
            if (order.RadioChannel != null)
                _radio.SendRadioMessage(ent.Owner, message, order.RadioChannel.Value, ent.Owner, escapeMarkup: false);

            if (account.RadioChannel != null && order.RadioChannel != account.RadioChannel)
                _radio.SendRadioMessage(ent.Owner, message, account.RadioChannel.Value, ent.Owner, escapeMarkup: false);

            if (CargoOrderConsoleComponent.BaseAnnouncementChannel != order.RadioChannel && CargoOrderConsoleComponent.BaseAnnouncementChannel != account.RadioChannel && !account.IsHidden)
            {
                _radio.SendRadioMessage(
                    ent.Owner,
                    message,
                    CargoOrderConsoleComponent.BaseAnnouncementChannel,
                    ent.Owner,
                    escapeMarkup: false
                );
            }
        }

        // Log order approval
        _adminLogger.Add(
            LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(player):user} approved order [orderId:{order.OrderId}, quantity:{order.OrderQuantity}, product:{order.ProductId}, requester:{order.Requester}, reason:{order.Reason}] on account {order.Account} with balance at {accountBalance}"
        );

        UpdateBankAccount((station.Value, bank), -cost, order.Account);
        // Prevent unnecessary close checks
        orderDatabase.NextOrderCheck = Timing.CurTime + orderDatabase.OrderCheckDelay;
        TryDeliverAllUndeliveredOrders((station.Value, orderDatabase));
    }

    /// <summary>
    /// Goobstation - overload kept for Goob callers written against the per-account order lists.
    /// Order ids are unique across the whole station now.
    /// </summary>
    public void RemoveOrder(
        EntityUid dbUid,
        ProtoId<CargoAccountPrototype> account,
        int index,
        StationCargoOrderDatabaseComponent orderDb
    )
    {
        RemoveOrder(dbUid, index, orderDb);
    }

    public void RemoveOrder(
        EntityUid dbUid,
        int index,
        StationCargoOrderDatabaseComponent orderDb
    )
    {
        // Every OrderId is unique
        var sequenceIdx = orderDb.Orders.FindIndex(order => order.OrderId == index);
        if (sequenceIdx == -1)
            return;

        var order = orderDb.Orders[sequenceIdx];

        // Clear order from assigned entity so it isn't removed and delivered.
        if (order.AssignedEntity is { } entity)
        {
            var ev = new CargoOrderRemovedEvent(order.OrderId);
            RaiseLocalEvent(GetEntity(entity), ref ev);
        }

        // Refund the order if it was canceled after being approved.
        if (order.Approved && TryComp<StationBankAccountComponent>(dbUid, out var bank))
        {
            var cost = order.Price * order.GetUnfulfilledAmount(); // Goobstation - price is stored on the order
            UpdateBankAccount((dbUid, bank), cost, order.Account);
        }

        orderDb.Orders.RemoveAt(sequenceIdx);

        UpdateOrders(dbUid);
    }

    public void ClearOrders(StationCargoOrderDatabaseComponent component)
    {
        if (component.Orders.Count == 0)
            return;

        component.Orders.Clear();
    }

    public int GetOutstandingOrderCount(
        Entity<StationCargoOrderDatabaseComponent> station,
        ProtoId<CargoAccountPrototype> account
    )
    {
        return RelevantOrders(station, account, approved: true, onlyShowThisAccount: true).Sum(order => order.GetUnfulfilledAmount());
    }

    private bool OnSameMap(EntityUid uid, EntityUid? station)
    {
        if (station is null ||
            _station.GetLargestGrid(station.Value) is not { } stationGrid)
            return false;

        return Transform(stationGrid).MapID == Transform(uid).MapID;
    }

    public List<ProtoId<CargoProductPrototype>> GetAvailableProducts(Entity<CargoOrderConsoleComponent> ent)
    {
        if (
            _station.GetOwningStation(ent) is not { } station
            || !_orderQuery.TryComp(station, out var db)
        )
        {
            return [];
        }

        var products = new List<ProtoId<CargoProductPrototype>>();

        // Note that a market must be both on the station and on the console to be available.
        var markets = ent.Comp.AllowedGroups.Intersect(db.Markets).ToList();
        var hiddenEv = new GetHiddenCargoProductsEvent(new HashSet<string>()); // Goobstation
        RaiseLocalEvent(ref hiddenEv); // Goobstation
        foreach (var product in ProtoMan.EnumeratePrototypes<CargoProductPrototype>())
        {
            if (!markets.Contains(product.Group))
                continue;

            if (hiddenEv.Hidden.Contains(product.ID)) // Goobstation
                continue; // Goobstation

            products.Add(product.ID);
        }

        return products;
    }

    public bool AddAndApproveOrder(
        EntityUid dbUid,
        string spawnId,
        string name,
        int cost,
        int quantity,
        string sender,
        string description,
        string destination,
        StationCargoOrderDatabaseComponent component,
        ProtoId<CargoAccountPrototype> account
    )
    {
        DebugTools.Assert(ProtoMan.HasIndex<EntityPrototype>(spawnId));
        // Make an order
        var id = GenerateOrderId(component);
        // GoobStation - cooldown on Cargo Orders (specifically gamba)
        var order = new CargoOrderData(id, spawnId, name, cost, quantity, sender, description, account, 0);

        // Approve it now
        order.SetApproverData(destination, sender);
        order.Approved = true;

        // Log order addition
        _adminLogger.Add(
            LogType.Action,
            LogImpact.Low,
            $"AddAndApproveOrder {description} added order [orderId:{order.OrderId}, quantity:{order.OrderQuantity}, product:{order.ProductId}, requester:{order.Requester}, reason:{order.Reason}]"
        );

        // Add it to the list
        return TryAddOrder(dbUid, order, component);
    }

    public void TryDeliverAllUndeliveredOrders(Entity<StationCargoOrderDatabaseComponent> ent)
    {
        if (!TryComp<StationDataComponent>(ent, out var stationData))
            return;

        var toDeliver = new List<CargoOrderData>();

        foreach (var order in ent.Comp.Orders)
        {
            // Don't deliver unapproved orders
            if (!order.Approved)
                continue;

            // If the order has been delivered remove from active and add to history
            if (order.NumDispatched >= order.OrderQuantity)
            {
                toDeliver.Add(order);
                continue;
            }

            // If the order is already taken by something i.e. telepad
            if (order.AssignedEntity != null && TryGetEntity(order.AssignedEntity, out var _))
                continue;

            // If something can take the order i.e. telepad
            if (TryExternalFulfillment((ent, stationData), order))
                continue;

            // Try to deliver the order
            // This can partially deliver the order but will return false
            if (TryFulfillOrder((ent, stationData), order, ent.Comp))
                toDeliver.Add(order);
        }

        foreach (var order in toDeliver)
            TryDeliverOrder(order, ent.Comp);

        UpdateOrders(ent);
    }

    private void OnInteractUsingSlip(
        Entity<CargoOrderConsoleComponent> ent,
        ref InteractUsingEvent args,
        CargoSlipComponent slip
    )
    {
        if (slip.OrderQuantity <= 0)
            return;

        var stationUid = _station.GetOwningStation(ent);

        if (!ProtoMan.TryIndex(slip.Product, out var product))
        {
            Log.Error($"Tried to add invalid cargo product {slip.Product} as order!");
            return;
        }

        if (!OnSameMap(ent.Owner, stationUid)
            || !TryGetOrderDatabase(stationUid, out var orderDatabase)
            || !ent.Comp.AllowedGroups.Contains(product.Group))
            return;

        var orderId = GenerateOrderId(orderDatabase);
        // GoobStation - cooldown on Cargo Orders (specifically gamba)
        var data = new CargoOrderData(orderId, product.Product, product.Name, product.Cost, slip.OrderQuantity, slip.Requester, slip.Reason, slip.Account, product.Cooldown)
        {
            RadioChannel = slip.AnnouncementChannel,
        };

        if (!TryAddOrder(stationUid.Value, data, orderDatabase))
        {
            PlayDenySound(ent);
            return;
        }

        // Log order addition
        _audio.PlayPvs(ent.Comp.ScanSound, ent);
        _adminLogger.Add(
            LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(args.User):user} inserted order slip [orderId:{data.OrderId}, quantity:{data.OrderQuantity}, product:{data.ProductId}, requester:{data.Requester}, reason:{data.Reason}]"
        );
        QueueDel(args.Used);
        args.Handled = true;
    }

    private void OnInteractUsingCash(Entity<CargoOrderConsoleComponent> ent, ref InteractUsingEvent args)
    {
        var price = _pricing.GetPrice(args.Used);
        if (price == 0)
            return;

        var stationUid = _station.GetOwningStation(args.Used);

        if (!_bankQuery.TryComp(stationUid, out var bank))
            return;

        _audio.PlayPvs(ApproveSound, ent.Owner);
        UpdateBankAccount((stationUid.Value, bank), (int)price, ent.Comp.Account);
        QueueDel(args.Used);
        args.Handled = true;
    }

    private void OnAddOrderMessageSlipPrinter(
        Entity<CargoOrderConsoleComponent> ent,
        CargoConsoleAddOrderMessage args,
        CargoProductPrototype product
    )
    {
        if (!ProtoMan.Resolve(ent.Comp.Account, out var account)
            || Timing.CurTime < ent.Comp.NextPrintTime)
            return;

        var label = SpawnAtPosition(ent.Comp.AcquisitionSlip, Transform(ent.Owner).Coordinates);
        ent.Comp.NextPrintTime = Timing.CurTime + ent.Comp.PrintDelay;
        _audio.PlayPvs(ent.Comp.PrintSound, ent.Owner);

        var paper = EnsureComp<PaperComponent>(label);
        var msg = new FormattedMessage();

        msg.AddMarkupPermissive(
            Loc.GetString(
                "cargo-acquisition-slip-body",
                ("product", product.Name),
                ("description", product.Description),
                ("unit", product.Cost),
                ("amount", args.Amount),
                ("cost", product.Cost * args.Amount),
                ("orderer", FormattedMessage.EscapeText(args.Requester ?? string.Empty)),
                ("reason", FormattedMessage.EscapeText(args.Reason ?? string.Empty))
            )
        );
        _paperSystem.SetContent((label, paper), msg.ToMarkup());

        var slip = EnsureComp<CargoSlipComponent>(label);
        slip.Product = product.ID;
        slip.Requester = args.Requester ?? string.Empty;
        slip.Reason = args.Reason ?? string.Empty;
        slip.OrderQuantity = args.Amount;
        slip.Account = ent.Comp.Account;
        slip.AnnouncementChannel = ent.Comp.AnnouncementChannel;
    }

    private bool TryFulfillOrder(
        Entity<StationDataComponent> stationData,
        CargoOrderData order,
        StationCargoOrderDatabaseComponent orderDatabase
    )
    {
        // No slots at the trade station
        bool allDelivered = false;

        // Try to fulfill from any station where possible, if the pad is not occupied.
        foreach (var trade in GetTradeStations(stationData))
        {
            var freePads = GetFreeCargoPallets(trade, BuySellType.Buy).ToList();

            _random.Shuffle(freePads);
            foreach (var pad in freePads)
            {
                var coordinates = new EntityCoordinates(trade, pad.Transform.LocalPosition);

                if (!FulfillOrder(order, coordinates, orderDatabase.PrinterOutput))
                    continue;

                order.NumDispatched++;

                allDelivered = order.OrderQuantity <= order.NumDispatched;
                if (allDelivered) //Spawn a crate on free pellets until the order is fulfilled.
                    break;
            }

            if (allDelivered)
                break;
        }

        return allDelivered;
    }

    /// <summary>
    /// Fulfills the specified cargo order and spawns paper attached to it.
    /// </summary>
    private bool FulfillOrder(
        CargoOrderData order,
        EntityCoordinates spawn,
        string? paperProto
    )
    {
        // Goobstation - orders store the entity prototype id directly (no CargoProductPrototype container support)
        // Create the item itself
        var item = SpawnAttachedTo(order.ProductId, spawn);

        // Ensure the item doesn't start anchored
        _transform.Unanchor(item, Transform(item));

        // Create a sheet of paper to write the order details on
        var printed = SpawnAttachedTo(paperProto, spawn);
        if (!_paperQuery.TryComp(printed, out var paper))
            return true;

        // fill in the order data
        var val = Loc.GetString("cargo-console-paper-print-name", ("orderNumber", order.OrderId));
        _metaSystem.SetEntityName(printed, val);

        var accountProto = ProtoMan.Index(order.Account);
        _paperSystem.SetContent(
            (printed, paper),
            Loc.GetString(
                "cargo-console-paper-print-text",
                ("orderNumber", order.OrderId),
                ("itemName", MetaData(item).EntityName), // Goobstation
                ("orderQuantity", order.OrderQuantity),
                ("requester", FormattedMessage.EscapeText(order.Requester ?? string.Empty)),
                (
                    "reason",
                    string.IsNullOrWhiteSpace(order.Reason)
                        ? Loc.GetString("cargo-console-paper-reason-default")
                        : FormattedMessage.EscapeText(order.Reason)
                ),
                ("account", Loc.GetString(accountProto.Name)),
                ("accountcode", Loc.GetString(accountProto.Code)),
                (
                    "approver",
                    string.IsNullOrWhiteSpace(order.Approver)
                        ? Loc.GetString("cargo-console-paper-approver-default")
                        : FormattedMessage.EscapeText(order.Approver)
                )
            )
        );

        // attempt to attach the label to the item
        if (_paperLabelQuery.TryComp(item, out var label))
            _slots.TryInsert(item, label.LabelSlot, printed, null);

        return true;
    }

    /// <summary>
    /// Goobstation - overload kept for Goob callers written against the per-account order lists.
    /// Orders are a single list now; the account is already stored on the order.
    /// </summary>
    public bool TryAddOrder(
        EntityUid dbUid,
        ProtoId<CargoAccountPrototype> account,
        CargoOrderData data,
        StationCargoOrderDatabaseComponent component
    )
    {
        return TryAddOrder(dbUid, data, component);
    }

    public bool TryAddOrder( // Goobstation - public
        EntityUid dbUid,
        CargoOrderData data,
        StationCargoOrderDatabaseComponent component
    )
    {
        component.Orders.Add(data);
        UpdateOrders(dbUid);
        return true;
    }

    private bool TryDeliverOrder(
        CargoOrderData order,
        StationCargoOrderDatabaseComponent orderDatabase
    )
    {
        orderDatabase.Orders.Remove(order);
        orderDatabase.DeliveredOrders.Add(order);
        // Prevent unbounded growth of delivered orders.
        if (orderDatabase.DeliveredOrders.Count > 1000)
            orderDatabase.DeliveredOrders.RemoveAt(0);
        return true;
    }

    public static int GenerateOrderId(StationCargoOrderDatabaseComponent orderDb) // Goobstation - public
    {
        // We need an arbitrary unique ID to identify orders, since they may
        // want to be cancelled later.
        return ++orderDb.NumOrdersCreated;
    }

    private void UpdateConsole()
    {
        var stationQuery = EntityQueryEnumerator<StationBankAccountComponent, StationCargoOrderDatabaseComponent>();
        while (stationQuery.MoveNext(out var uid, out var bank, out var orderDatabase))
        {
            if (Timing.CurTime > bank.NextIncomeTime)
            {
                bank.NextIncomeTime += bank.IncomeDelay;

                var balanceToAdd = (int)Math.Round(bank.IncreasePerSecond * bank.IncomeDelay.TotalSeconds);
                UpdateBankAccount((uid, bank), balanceToAdd, bank.RevenueDistribution);
            }
            if (Timing.CurTime > orderDatabase.NextOrderCheck)
            {
                orderDatabase.NextOrderCheck += orderDatabase.OrderCheckDelay;

                TryDeliverAllUndeliveredOrders((uid, orderDatabase));
            }
        }
    }

    private bool TryExternalFulfillment(Entity<StationDataComponent> station, CargoOrderData order)
    {
        var ev = new FulfillCargoOrderEvent(station, order);
        RaiseLocalEvent(ref ev);

        if (!ev.Handled || order.AssignedEntity == null)
            return false;

        return true;
    }

    /// <summary>
    /// Updates all of the cargo-related consoles for a particular station.
    /// This should be called whenever orders change.
    /// </summary>
    private void UpdateOrders(EntityUid dbUid)
    {
        // Order added so all consoles need updating.
        var orderQuery = AllEntityQuery<CargoOrderConsoleComponent>();

        while (orderQuery.MoveNext(out var uid, out var _))
        {
            var station = _station.GetOwningStation(uid);
            if (station != dbUid)
                continue;

            UpdateOrderState(uid, station);
        }
    }

    private void UpdateOrderState(EntityUid consoleUid, EntityUid? station)
    {
        if (!_consoleQuery.TryComp(consoleUid, out var console)
            || !_orderQuery.TryComp(station, out var orderDatabase)
            || !_uiSystem.HasUi(consoleUid, CargoConsoleUiKey.Orders))
            return;

        _uiSystem.SetUiState(consoleUid,
            CargoConsoleUiKey.Orders,
            new CargoConsoleInterfaceState(
            MetaData(station.Value).EntityName,
            GetOutstandingOrderCount((station.Value, orderDatabase), console.Account),
            orderDatabase.Capacity,
            GetNetEntity(station.Value),
            RelevantOrders((station.Value, orderDatabase), console.Account),
            GetAvailableProducts((consoleUid, console))
        ));
    }

    /// <summary>
    /// Gets orders relevant to the given account.
    /// The primary account sees all orders on the station, other accounts only their own.
    /// </summary>
    private List<CargoOrderData> RelevantOrders(
        Entity<StationCargoOrderDatabaseComponent> station,
        ProtoId<CargoAccountPrototype> account,
        bool? approved = null,
        bool onlyShowThisAccount = false
    )
    {
        if (!_bankQuery.TryComp(station, out var bank))
            return [];

        IEnumerable<CargoOrderData> orders;

        if (onlyShowThisAccount || account != bank.PrimaryAccount)
            orders = station.Comp.Orders.Where(order => order.Account == account);
        else
        {
            Dictionary<ProtoId<CargoAccountPrototype>, bool> cache = new();
            List<CargoOrderData> orderList = new();
            foreach (var order in station.Comp.Orders)
            {
                if (!cache.TryGetValue(order.Account, out var isHidden))
                {
                    if (!ProtoMan.Resolve(order.Account, out var accountPrototype))
                        continue;

                    isHidden = accountPrototype.IsHidden;
                    cache[order.Account] = isHidden;
                }
                if (!isHidden)
                    orderList.Add(order);
            }
            orders = orderList;
        }


        return orders.Where(order => approved == null || order.Approved == approved).ToList();
    }

    public bool TryGetOrderDatabase( // Goobstation - public
        [NotNullWhen(true)] EntityUid? stationUid,
        [MaybeNullWhen(false)] out StationCargoOrderDatabaseComponent dbComp
    )
    {
        return _orderQuery.TryComp(stationUid, out dbComp);
    }

    private IEnumerable<EntityUid> GetTradeStations(StationDataComponent data)
    {
        foreach (var gridUid in data.Grids)
        {
            if (!_tradeStationQuery.HasComponent(gridUid))
                continue;

            yield return gridUid;
        }
    }

    private void PlayDenySound(Entity<CargoOrderConsoleComponent> ent)
    {
        if (_timing.CurTime < ent.Comp.NextDenySoundTime)
            return;

        ent.Comp.NextDenySoundTime = _timing.CurTime + ent.Comp.DenySoundDelay;
        _audio.PlayPvs(_audio.ResolveSound(ent.Comp.ErrorSound), ent.Owner);
    }
}
