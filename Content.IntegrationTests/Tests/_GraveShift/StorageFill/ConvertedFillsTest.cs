// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using Content.Goobstation.Server._GraveShift.MapStorageFill;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Storage.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Storage;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.StorageFill;

/// <summary>
/// Checks that the containers and wrapped items that moved from the old "StorageFill" and "SpawnItemsOnUse" data to
/// entity tables still give what they gave before.
/// </summary>
[TestFixture, TestOf(typeof(MapStorageFillSystem)), TestOf(typeof(SpawnTableOnUseSystem))]
public sealed class ConvertedFillsTest : GameTest
{
    private const string MappedLocker = "GraveShiftMappedStorageFillLocker";
    private const string MappedBag = "GraveShiftMappedStorageFillBag";
    private const string Human = "MobHuman";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: ClosetBase
  id: {MappedLocker}
  components:
  - type: StorageFill
    contents:
    - id: Crowbar
      amount: 3
    - id: Wrench
      orGroup: Tool
    - id: Wirecutter
      orGroup: Tool

- type: entity
  parent: ClothingBackpack
  id: {MappedBag}
  components:
  - type: StorageFill
    contents:
    - id: Crowbar
      amount: 2
";

    /// <summary>
    /// The converted containers, with the fewest and the most items the old data put in them.
    /// </summary>
    private static readonly (string Id, int Min, int Max)[] Filled =
    [
        ("BoxAdvMimery", 3, 3),
        ("BoxAutoinjectorCartidges", 9, 9),
        ("BoxBalloonPackage", 9, 9),
        ("BoxCombatInjector", 6, 6),
        ("BoxGrenadesBaton", 8, 8),
        ("BoxGrenadesFlash", 8, 8),
        ("BoxGrenadesTeargas", 8, 8),
        ("BoxLethalInjection", 3, 3),
        ("BoxReagentGrenades", 4, 4),
        ("BoxReverseBearTrap", 2, 2),
        ("BoxSyringePax", 6, 6),
        ("BoxSyringePoison", 6, 6),
        ("BoxTapeRecorder", 5, 5),
        ("BoxTracker", 4, 4),
        ("BriefcaseCentcomm", 6, 6),
        ("BriefcaseSyndieDualettaBundleFilled", 8, 8),
        ("BriefcaseSyndieLobbyingBundlePlasmamanFilled", 9, 9),
        ("BriefcaseThiefBribingBundlePlasmamanFilled", 7, 7),
        ("CandyBowlFilledLollypopsMystery", 15, 15),
        ("ChemBagFilled", 5, 5),
        ("ClothingAbductorBeltFilled", 6, 6),
        ("ClothingBackpackChameleonFilledUndercover", 6, 6),
        ("ClothingBackpackDuffelAbductorFilled", 4, 4),
        ("ClothingBackpackDuffelContractorHardsuitBundle", 5, 5),
        ("ClothingBackpackDuffelSalvageConscription", 9, 9),
        ("ClothingBackpackDuffelSyndicateBurner", 4, 4),
        ("ClothingBackpackDuffelSyndicateFilledCandy", 45, 45),
        ("ClothingBackpackDuffelSyndicateFilledHE1SG8", 19, 19),
        ("ClothingBackpackDuffelSyndicateFilledWSPR", 3, 3),
        ("ClothingBackpackDuffelSyndicateFilledWhimsy", 28, 28),
        ("ClothingBackpackDuffelSyndicateM90Bundle", 3, 3),
        ("ClothingBackpackDuffelSyndicateMedicHardsuitBundle", 5, 5),
        ("ClothingBackpackDuffelSyndicateStealthHardsuitBundle", 5, 5),
        ("ClothingBackpackDuffelTennisGame", 9, 9),
        ("ClothingBackpackMercFilledHECU", 7, 7),
        ("ClothingBackpackOblivionEnforcerBundle", 5, 5),
        ("ClothingBackpackSantasSack", 43, 43),
        ("ClothingBackpackSatchelLeatherFilledInspector", 5, 5),
        ("ClothingBackpackSatchelLeatherFilledNavyOfficer", 5, 5),
        ("ClothingBackpackSatchelLeatherFilledSpecOps", 7, 7),
        ("ClothingBackpackStasisBatteryUnremoveableFilled", 14, 14),
        ("ClothingBackpackSyndicateFilledGrenadier", 14, 14),
        ("ClothingBackpackWizardClownBundle", 9, 9),
        ("ClothingBackpackWizardMimeBundle", 10, 10),
        ("ClothingBeltChemBagSyndiFilled", 15, 15),
        ("ClothingBeltDeathsquadWebbingFilled", 10, 10),
        ("ClothingBeltMilitaryRigGrenadierFilled", 16, 16),
        ("ClothingBeltMilitaryWebbingBSOFilled", 6, 6),
        ("ClothingBeltMilitaryWebbingCMOFilled", 10, 10),
        ("ClothingBeltSecurityWebbingContractorFilled", 11, 11),
        ("ClothingBeltSecurityWebbingFilledMedical", 12, 12),
        ("ClothingBeltUtilityAtmosFilled", 9, 9),
        ("ClothingModsuitCorporateFilled", 12, 12),
        ("ClothingModsuitTrainerFilled", 12, 12),
        ("ClothingOuterCoatJensenFilled", 1, 1),
        ("CrateArmoryCombatHardsuit", 1, 1),
        ("CrateArmoryCombatMedicalHardsuit", 1, 1),
        ("CrateArmoryCombatRiotHardsuit", 1, 1),
        ("CrateArmoryCombatShotgunAntelope", 6, 6),
        ("CrateBalloonPackage", 4, 6),
        ("CrateBiomass", 1, 1),
        ("CrateCargoClarkeAssembly", 9, 9),
        ("CrateCargoForklift", 2, 2),
        ("CrateCargoGatewayLavaland", 1, 1),
        ("CrateCargoWalkieTalkie", 5, 5),
        ("CrateClawMachine", 1, 1),
        ("CrateCoinFlipper", 1, 1),
        ("CrateCybersunDarkGygaxBundle", 5, 5),
        ("CrateCybersunMaulerBundle", 5, 5),
        ("CrateDartMonkey", 1, 1),
        ("CrateEngineeringFirefighterBackpackTank", 1, 1),
        ("CrateEngineeringTEG", 4, 4),
        ("CrateFishingGoodies", 4, 4),
        ("CrateFoodPizzaLarge", 4, 5),
        ("CrateFoodSoftdrinksLarge", 32, 32),
        ("CrateFunATV", 2, 2),
        ("CrateFunBingleLoot", 7, 7),
        ("CrateFunBlackCaviar", 5, 5),
        ("CrateFunClownCarCargo", 2, 2),
        ("CrateFunClownCarNukieUplink", 3, 3),
        ("CrateFunClownCarTesting", 3, 3),
        ("CrateFunClownCarUplink", 2, 2),
        ("CrateFunDiscoBeachBall", 1, 1),
        ("CrateFunRedCaviar", 5, 5),
        ("CrateFunSyndicateSegway", 2, 2),
        ("CrateHolySupplies", 3, 3),
        ("CrateMorgue", 15, 15),
        ("CrateNPCGondola", 1, 1),
        ("CrateNPCLootbug", 3, 3),
        ("CratePizzaParty", 16, 17),
        ("CratePlasmaInternals", 8, 8),
        ("CratePlasmamanEnvirosuit", 10, 10),
        ("CrateRPD", 1, 1),
        ("CrateScienceModsuitCoresFilled", 3, 3),
        ("CrateScienceResearchServerFilled", 4, 4),
        ("CrateSlotMachine", 1, 1),
        ("CrateSyndicateBulkMosin", 18, 18),
        ("CrateSyndicateDreadnought", 5, 5),
        ("CrateSyndicateStarterKit", 17, 17),
        ("DeterrentCaseFilled", 4, 4),
        ("GangBeginnerBundle", 10, 10),
        ("GangClothesBundle", 4, 4),
        ("GangGL06Bundle", 3, 3),
        ("GoobSuitStorageSpirate", 4, 4),
        ("GunSafeLauncherNonLethal", 4, 4),
        ("LockerClown", 3, 3),
        ("LockerMime", 1, 1),
        ("LockerParamedicFilled", 13, 14),
        ("LockerScienceFilledXenobiology", 8, 8),
        ("MachinePowerTransmissionLaserCrate", 1, 1),
        ("MedkitBSOFilled", 6, 6),
        ("MedkitBSOIPCFilled", 4, 4),
        ("MedkitCombatBlueFilled", 8, 8),
        ("MedkitCombatPurpleFilled", 4, 4),
        ("MedkitCombatStasiziumFilled", 8, 8),
        ("NTRBoardHolopad", 2, 2),
        ("NTRBoardShuttle", 6, 6),
        ("NTRBoardTelecom", 2, 2),
        ("NTRCrateDisablers", 4, 4),
        ("NTRCrateEmergencyMed", 5, 5),
        ("NTRCratePointDisks", 10, 10),
        ("NTRCrateSpesosSmall", 20, 20),
        ("NTRCrateToolsSmall", 7, 7),
        ("PillCanisterIbuprofen", 15, 15),
        ("PillCanisterOxycodone", 15, 15),
        ("PillCanisterTramadol", 15, 15),
        ("PremiumBoxBalloonPackage", 9, 9),
        ("PremiumCrateBalloonPackage", 3, 6),
        ("SlimeCubeBox", 9, 9),
        ("SlimeCubeBoxSyndie", 9, 9),
        ("SuitStorageApocryphal", 3, 3),
        ("SuitStorageBlueshield", 3, 3),
        ("SuitStorageCorporate", 3, 3),
        ("SuitStorageInquisitory", 3, 3),
        ("SuitStoragePraetorian", 3, 3),
        ("SuitStorageResponsoryEngineering", 3, 3),
        ("SuitStorageResponsoryJanitorial", 3, 3),
        ("SuitStorageResponsoryLeader", 3, 3),
        ("SuitStorageResponsoryMedical", 3, 3),
        ("SuitStorageResponsorySecurity", 3, 3),
        ("SuitStorageSalv", 5, 5),
        ("SuitStorageTrainer", 3, 3),
        ("SyndicateLollypopBundle", 9, 9),
        ("ToolboxTiderFilled", 7, 7),
    ];

    [SidedDependency(Side.Server)] private SharedContainerSystem _container = default!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private SharedInteractionSystem _interaction = default!;

    [Test]
    [Description("Everything that belongs in a converted container fits in it.")]
    public async Task ConvertedContainersHoldEverything()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (id, min, max) in Filled)
                {
                    var uid = SSpawnAtPosition(id, map.GridCoords);
                    Assert.That(Count(uid), Is.InRange(min, max), $"{id} does not hold what it should.");
                    SEntMan.DeleteEntity(uid);
                }
            }
        });
    }

    [Test]
    [Description("Contents that a mapper gave a single container in a map file still end up in it.")]
    public async Task MappedContentsStillLoad()
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            Assert.That(Count(SSpawnAtPosition(MappedLocker, map.GridCoords)), Is.EqualTo(4));
            Assert.That(Count(SSpawnAtPosition(MappedBag, map.GridCoords)), Is.EqualTo(2));
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("The old component is only read from map files. Prototypes have to use entity tables.")]
    public void NoPrototypeUsesMappedContents()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (Pair.IsTestPrototype(proto))
                    continue;

                Assert.That(proto.HasComp<MapStorageFillComponent>(SEntMan.ComponentFactory),
                    Is.False,
                    $"{proto.ID} uses StorageFill. Use EntityTableContainerFill instead.");
            }
        }
    }

    [Test]
    [TestCase("FoodSnackLollypopWrapped", "FoodSnackLollypop")]
    [TestCase("FoodSnackLunacakeWrapped", "FoodSnackLunacake")]
    [TestCase("FoodSnackMochicakeWrapped", "FoodSnackMochicake")]
    [TestCase("FoodSnackMooncakeWrapped", "FoodSnackMooncake")]
    [Description("Unwrapping a snack puts the snack in the hand and leaves the wrapper on the floor.")]
    public async Task UnwrappingKeepsOnlyTheSnackInHand(string wrapped, string snack)
    {
        var map = await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var human = SSpawnAtPosition(Human, map.GridCoords);
            var item = SSpawnAtPosition(wrapped, map.GridCoords);
            Assert.That(_hands.TryPickupAnyHand(human, item), Is.True);

            _interaction.UseInHandInteraction(human, item);

            var held = new List<string?>();
            foreach (var uid in _hands.EnumerateHeld(human))
            {
                held.Add(SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID);
            }

            Assert.That(held, Is.EqualTo(new[] { snack }));
        });
    }

    private int Count(EntityUid uid)
    {
        var id = SEntMan.HasComponent<StorageComponent>(uid)
            ? StorageComponent.ContainerId
            : SharedEntityStorageSystem.ContainerName;

        return _container.GetContainer(uid, id).ContainedEntities.Count;
    }
}
