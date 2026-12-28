// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Cargo.Prototypes;
using Content.Shared.Radio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using System.Text;
namespace Content.Shared.Cargo
{
    [DataDefinition, NetSerializable, Serializable]
    public sealed partial class CargoOrderData
    {
        /// <summary>
        /// Price when the order was added.
        /// </summary>
        [DataField]
        public int Price;

        /// <summary>
        /// A unique (arbitrary) ID which identifies this order.
        /// </summary>
        [DataField]
        public int OrderId { get; private set; }

        /// <summary>
        /// Prototype Id for the item to be created
        /// </summary>
        [DataField]
        public string ProductId { get; private set; }

        /// <summary>
        /// Prototype Name
        /// </summary>
        [DataField]
        public string ProductName { get; private set; }

        /// <summary>
        ///     GoobStation - The cooldown in seconds before this product can be bought again.
        /// </summary>
        [DataField]
        public int Cooldown { get; private set; }

        /// <summary>
        /// The number of items in the order. Not readonly, as it might change
        /// due to caps on the amount of orders that can be placed.
        /// </summary>
        [DataField]
        public int OrderQuantity;

        /// <summary>
        /// How many instances of this order that we've already dispatched.
        /// </summary>
        [DataField]
        public int NumDispatched = 0;

        /// <summary>
        /// A string representation of the requestor's name.
        /// </summary>
        [DataField]
        public string Requester { get; private set; }
        // public String RequesterRank; // TODO Figure out how to get Character ID card data
        // public int RequesterId;

        /// <summary>
        /// A player-provided string of the reason for the order.
        /// </summary>
        [DataField]
        public string Reason { get; private set; }

        /// <summary>
        /// If the order has been approved.
        /// </summary>
        public bool Approved;

        /// <summary>
        /// The console that approved the order.
        /// </summary>
        [DataField]
        public NetEntity? ApprovingConsole { get; set; }

        /// <summary>
        /// A string representation of the approver's name, unless the ordering console was emagged.
        /// </summary>
        [DataField]
        public string? Approver;

        /// <summary>
        /// The entity assigned to deliver this order instead of the ATS (e.g. a cargo telepad).
        /// </summary>
        [ViewVariables]
        public NetEntity? AssignedEntity { get; set; }

        /// <summary>
        /// Which account to deduct funds from when ordering.
        /// </summary>
        [DataField]
        public ProtoId<CargoAccountPrototype> Account;

        /// <summary>
        /// Channel used for announcing transactions.
        /// </summary>
        [DataField]
        public ProtoId<RadioChannelPrototype>? RadioChannel;

        /// <summary>
        /// Constructor.
        /// </summary>
        // GoobStation - (cooldown parameter) cooldown on Cargo Orders (specifically gamba)
        public CargoOrderData(int orderId, string productId, string productName, int price, int amount, string requester, string reason, ProtoId<CargoAccountPrototype> account, int cooldown, ProtoId<RadioChannelPrototype>? radioChannel = null)
        {
            OrderId = orderId;
            ProductId = productId;
            ProductName = productName;
            Price = price;
            OrderQuantity = amount;
            Requester = requester;
            Reason = reason;
            Account = account;
            // GoobStation - (cooldown assignment) cooldown on Cargo Orders (specifically gamba)
            Cooldown = cooldown;
            RadioChannel = radioChannel;
        }

        /// <summary>
        /// Sets the approver for this order.
        /// </summary>
        /// <param name="approver">Nullable string representation of the approver's name.</param>
        public void SetApproverData(string? approver)
        {
            Approver = approver;
        }

        /// <summary>
        /// Sets the approver for this order by concatenating the name and job title.
        /// If both are null, will be an empty string.
        /// </summary>
        /// <param name="fullName">Nullable string representation of the approver's full name.</param>
        /// <param name="jobTitle">Nullable string representation of the approver's job title.</param>
        public void SetApproverData(string? fullName, string? jobTitle)
        {
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(fullName))
            {
                sb.Append($"{fullName} ");
            }
            if (!string.IsNullOrWhiteSpace(jobTitle))
            {
                sb.Append($"({jobTitle})");
            }
            Approver = sb.ToString();
        }

        /// <summary>
        /// Gets the unfulfilled amount for this order.
        /// </summary>
        public int GetUnfulfilledAmount()
        {
            return OrderQuantity - NumDispatched;
        }
    }
}
