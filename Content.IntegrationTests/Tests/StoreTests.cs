#nullable enable
// </Trauma>
using Content.Shared._Goobstation.Wizard.Refund;
// <Trauma>
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Traitor.Uplink;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Store;
using Content.Shared.Store.Components;
using Content.Shared.StoreDiscount.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Random;
using Content.Shared.FixedPoint;

namespace Content.IntegrationTests.Tests;

public sealed class StoreTests : GameTest
{

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  name: InventoryPdaDummy
  id: InventoryPdaDummy
  parent: BasePDA
  components:
  - type: Clothing
    QuickEquip: false
    slots:
    - idcard
  - type: Pda
";

    [Test]
    [Ignore("""
        This currently causes the client to crash, failing the test.
        When this is fixed, this test should be removed and StoreDiscountAndRefund
        should just use the default pair config.
    """)]
    public async Task StoreDiscountAndRefundWithClient()
    {
        await StoreDiscountAndRefund();
    }

    [Test]
    [PairConfig(nameof(PsDisconnected))]
    [Description("Tests that a traitor PDA works as a store, that it can purchase, discount and refund items.")]
    public async Task StoreDiscountAndRefund()
    {
        await CreateTestMap();

        var serverRandom = Server.ResolveDependency<IRobustRandom>();
        serverRandom.SetSeed(534);

        var mapSystem = Server.System<SharedMapSystem>();

        Assume.That(mapSystem.IsInitialized(TestMap.MapId));

        EntityUid human = default;
        EntityUid uniform = default;
        EntityUid pda = default;

        var uplinkSystem = Server.System<UplinkSystem>();

        var listingPrototypes = SProtoMan.EnumeratePrototypes<ListingPrototype>()
                                         .ToArray();

        var coordinates = TestMap.GridCoords;
        await Server.WaitAssertion(() =>
        {
            var invSystem = Server.System<InventorySystem>();
            var mindSystem = Server.System<SharedMindSystem>();

            human = SSpawnAtPosition("HumanUniformDummy", coordinates);
            uniform = SSpawnAtPosition("UniformDummy", coordinates);
            pda = SSpawnAtPosition("InventoryPdaDummy", coordinates);

            Assume.That(invSystem.TryEquip(human, uniform, "jumpsuit"));
            Assume.That(invSystem.TryEquip(human, pda, "id"));

            var mind = mindSystem.CreateMind(null);
            mindSystem.TransferTo(mind, human, mind: mind);

            // <Trauma>
            FixedPoint2 originalBalance = 1000; // It is so high to prevent this test from choosing listing that the store is unable to buy
            uplinkSystem.AddUplink(human, originalBalance, null, out _, out _, pda, true);
            // </Trauma>

            var storeComponent = SEntMan.GetComponent<StoreComponent>(pda);
            var discountComponent = SEntMan.GetComponent<StoreDiscountComponent>(pda);
            Assert.That(
                discountComponent.Discounts,
                Has.Exactly(8).Items,
                $"After applying discount total discounted items count was expected to be '8' "
                + $"but was actually {discountComponent.Discounts.Count}- this can be due to discount "
                + $"categories settings (maxItems, weight) not being realistically set, or default "
                + $"discounted count being changed from '8' in StoreDiscountSystem.InitializeDiscounts."
            );
            var discountedListingItems = storeComponent.FullListingsCatalog
                                                       .Where(x => x.IsCostModified)
                                                       .OrderBy(x => x.ID);
            Assert.That(discountComponent.Discounts
                                         .Select(x => x.ListingId.Id),
                Is.EquivalentTo(discountedListingItems.Select(x => x.ID)),
                $"{nameof(StoreComponent)}.{nameof(StoreComponent.FullListingsCatalog)} does not contain all "
                + $"items that are marked as discounted, or they don't have flag '{nameof(ListingDataWithCostModifiers.IsCostModified)}'"
                + $"flag as 'true'. This marks the fact that cost modifier of discount is not applied properly!"
            );

            // The storeComponent returns discounted items with conditions randomly, so we remove these to sanitize the data.
            foreach (var discountedItem in discountedListingItems)
                discountedItem.Conditions = null;

            // Refund action requests re-generation of listing items so we will be re-acquiring items from component a lot of times.
            var itemIds = discountedListingItems.Select(x => x.ID);
            foreach (var itemId in itemIds)
            {
                Assert.Multiple(() =>
                {
                    storeComponent.RefundAllowed = true;

                    var discountedListingItem = storeComponent.FullListingsCatalog.First(x => x.ID == itemId);
                    var plainDiscountedCost = discountedListingItem.Cost[UplinkSystem.TelecrystalCurrencyPrototype];

                    var prototype = listingPrototypes.First(x => x.ID == discountedListingItem.ID);

                    var prototypeCost = prototype.Cost[UplinkSystem.TelecrystalCurrencyPrototype];
                    var discountDownTo = prototype.DiscountDownTo[UplinkSystem.TelecrystalCurrencyPrototype];
                    Assert.That(plainDiscountedCost.Value, Is.GreaterThanOrEqualTo(discountDownTo.Value), "Expected discounted cost to be greater then DiscountDownTo value.");
                    Assert.That(plainDiscountedCost.Value, Is.LessThan(prototypeCost.Value), "Expected discounted cost to be lower then prototype cost.");


                    var buyMsg = new StoreBuyListingMessage(discountedListingItem.ID) { Actor = human };
                    SEntMan.EventBus.RaiseLocalEvent(pda, buyMsg);

                    var newBalance = storeComponent.Balance[UplinkSystem.TelecrystalCurrencyPrototype];
                    Assert.That(newBalance.Value, Is.EqualTo((originalBalance - plainDiscountedCost).Value), "Expected to have balance reduced by discounted cost");
                    Assert.That(
                        discountedListingItem.IsCostModified,
                        Is.False,
                        $"Expected item cost to not be modified after Buying discounted item."
                    );
                    var costAfterBuy = discountedListingItem.Cost[UplinkSystem.TelecrystalCurrencyPrototype];
                    Assert.That(costAfterBuy.Value, Is.EqualTo(prototypeCost.Value), "Expected cost after discount refund to be equal to prototype cost.");

                    var refundMsg = new StoreRefundAllListingsMessage { Actor = human }; // Trauma
                    SEntMan.EventBus.RaiseLocalEvent(pda, refundMsg);

                    // get refreshed item after refund re-generated items
                    discountedListingItem = storeComponent.FullListingsCatalog.First(x => x.ID == itemId);

                    // The storeComponent can give a discounted item a condition at random, so we remove it to sanitize the data.
                    discountedListingItem.Conditions = null;

                    var afterRefundBalance = storeComponent.Balance[UplinkSystem.TelecrystalCurrencyPrototype];
                    Assert.That(afterRefundBalance.Value, Is.EqualTo(originalBalance.Value), "Expected refund to return all discounted cost value.");
                    Assert.That(
                        discountComponent.Discounts.First(x => x.ListingId == discountedListingItem.ID).Count,
                        Is.EqualTo(0),
                        "Discounted count should still be zero even after refund."
                    );

                    Assert.That(
                        discountedListingItem.IsCostModified,
                        Is.False,
                        $"Expected item cost to not be modified after Buying discounted item (even after refund was done)."
                    );
                    var costAfterRefund = discountedListingItem.Cost[UplinkSystem.TelecrystalCurrencyPrototype];
                    Assert.That(costAfterRefund.Value, Is.EqualTo(prototypeCost.Value), "Expected cost after discount refund to be equal to prototype cost.");
                });
            }

        });
    }
}
