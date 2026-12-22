using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace Coldfall.Tests
{
    /// <summary>
    /// Verifies all seven M3 exit criteria from docs/10-roadmap.md ("M3 — Things and work")
    /// plus the underlying item catalog (~180 items), examine transparency, repair ceilings,
    /// food/water/illness rules, context-only crafting (~60 recipes), proficiencies (+30% cap),
    /// and the binary delta-save &amp; permadeath system.
    /// </summary>
    [TestFixture]
    public sealed class M3ItemsCraftingAndSaveTests
    {
        private string _tempSaveDir;

        [SetUp]
        public void SetUp()
        {
            _tempSaveDir = Path.Combine(Path.GetTempPath(), "Coldfall_M3Tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempSaveDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (!string.IsNullOrEmpty(_tempSaveDir) && Directory.Exists(_tempSaveDir))
            {
                Directory.Delete(_tempSaveDir, recursive: true);
            }
        }

        // ================================================================================
        // ITEM CATALOG (~180 ITEMS), EXAMINE (NO HIDDEN STATS), AND REPAIR CEILINGS
        // ================================================================================

        [Test]
        public void ItemCatalog_ContainsAtLeast180AuthoredItemsAcrossAllElevenCategories()
        {
            Assert.That(ItemCatalog.Count, Is.GreaterThanOrEqualTo(180),
                "docs/10, M3 work requires ~180 authored item definitions.");

            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            var seenNumeric = new HashSet<ushort>();
            var categoryCounts = new Dictionary<ItemCategory, int>();

            foreach (var spec in ItemCatalog.All)
            {
                Assert.That(seenIds.Add(spec.Id), Is.True, $"Duplicate item id: {spec.Id}");
                Assert.That(seenNumeric.Add(spec.NumericId), Is.True, $"Duplicate numericId: {spec.NumericId}");
                Assert.That(spec.WeightKg, Is.GreaterThan(0f));

                categoryCounts.TryGetValue(spec.Category, out var c);
                categoryCounts[spec.Category] = c + 1;
            }

            foreach (ItemCategory cat in Enum.GetValues(typeof(ItemCategory)))
            {
                Assert.That(categoryCounts.ContainsKey(cat) && categoryCounts[cat] >= 5, Is.True,
                    $"Category {cat} must be populated in ItemCatalog.");
            }
        }

        [Test]
        public void ItemExamine_ExposesExactRealNumbersWithNoHiddenStats()
        {
            var shell = ItemCatalog.Instantiate("yellow_rain_shell");
            shell.Wetness = 0.25f;
            var report = ItemExamine.Inspect(shell);

            Assert.That(report.UnitWeightKg, Is.EqualTo(0.72f).Within(0.001f));
            Assert.That(report.Waterproof, Is.EqualTo(0.92f).Within(0.001f));
            Assert.That(report.FormattedText, Does.Contain("0.92"));
            Assert.That(report.FormattedText, Does.Contain("0.72 kg"));
        }

        [Test]
        public void ItemRepair_LowersWeaponCeilingBy8PercentAndGarmentInsulationBy10Percent()
        {
            var crowbar = ItemCatalog.Instantiate("crowbar");
            crowbar.Condition = 0.50f;
            var tape = ItemCatalog.Instantiate("duct_tape");

            Assert.That(ItemRepair.TryRepairWeaponOrTool(crowbar, tape), Is.True);
            Assert.That(crowbar.ConditionCeiling, Is.EqualTo(0.92f).Within(0.001f),
                "docs/06, 6.3: Each weapon/tool repair lowers maximum condition ceiling by 8%.");
            Assert.That(crowbar.Condition, Is.LessThanOrEqualTo(crowbar.ConditionCeiling));

            var parka = ItemCatalog.Instantiate("down_winter_parka");
            var baseDryIns = parka.EffectiveMaxInsulation;
            parka.Condition = 0.40f;
            var sewing = ItemCatalog.Instantiate("sewing_kit");
            var rag = ItemCatalog.Instantiate("cloth_rag");

            Assert.That(ItemRepair.TryPatchClothing(parka, sewing, rag), Is.True);
            Assert.That(parka.EffectiveMaxInsulation, Is.EqualTo(baseDryIns * 0.90f).Within(0.001f),
                "docs/06, 6.3: Patched garments lose 10% of their insulation permanently.");
        }

        // ================================================================================
        // M3 EXIT CRITERION 1: Container searched, looted, cached, and returned to 20 game
        // hours later holds exact remaining + cached contents across save, quit, and reload.
        // ================================================================================

        [Test]
        public void ExitCriterion1_ContainerSearchedLootedAndReturnedTo20HoursLaterPersistsAcrossSaveQuitReload()
        {
            var baseline = RegionLootPlanner.GenerateValleyContainers(0xC01DFA11u);
            var cabinet = baseline[0];
            var noise = new NoiseBuffer();

            // Complete timed search and verify 5 m rummage noise.
            Assert.That(cabinet.IsSearched, Is.False);
            cabinet.BeginSearch(noise, currentGameTimeSeconds: 10d);
            var foundRummage = false;
            for (var i = 0; i < noise.Count; i++)
            {
                if (math.abs(noise[i].Radius - 5f) < 0.01f)
                {
                    foundRummage = true;
                    break;
                }
            }

            Assert.That(foundRummage, Is.True,
                "docs/06, 6.2: Searching emits an audible 5 m rummage noise.");

            Assert.That(cabinet.StepSearch(cabinet.SearchDurationSeconds + 0.5f), Is.True);
            Assert.That(cabinet.IsSearched, Is.True);

            // Loot first item and cache a distinct player item ("crowbar" at 74% condition) inside.
            var playerInv = new WeightInventory();
            var originalCount = cabinet.Items.Count;
            Assert.That(originalCount, Is.GreaterThanOrEqualTo(1));
            var takenId = cabinet.Items[0].DefinitionId;
            Assert.That(cabinet.TryTake(cabinet.Items[0], playerInv), Is.True);

            var cachedCrowbar = ItemCatalog.Instantiate("crowbar");
            cachedCrowbar.Condition = 0.74f;
            Assert.That(cabinet.TryDeposit(cachedCrowbar), Is.True);

            var expectedRemainingIds = cabinet.Items.Select(i => i.DefinitionId).ToList();

            // Advance 20 game hours, save on quit, tear down in-memory world, and reload from disk.
            var clock = new SimClock();
            clock.AdvanceGame(20.0 * 3600.0);

            var worldBlock = new WorldStateBlock
            {
                RegionSeed = 0xC01DFA11u,
                ElapsedGameSeconds = clock.ElapsedGameSeconds,
            };
            worldBlock.Containers.AddRange(baseline);

            var charBlock = new CharacterStateBlock { Inventory = playerInv };
            var metaBlock = new PlayerMetaBlock();

            var saveSystem = new ColdfallSaveSystem(_tempSaveDir);
            saveSystem.SaveOnQuit(worldBlock, charBlock, metaBlock);

            var freshBaselineOnBoot = RegionLootPlanner.GenerateValleyContainers(0xC01DFA11u);
            Assert.That(saveSystem.TryLoadOrRecover(
                freshBaselineOnBoot, out var loadedWorld, out var loadedChar, out _), Is.True);

            var reloadedCabinet = loadedWorld.Containers.First(c => c.Id == cabinet.Id);
            Assert.That(reloadedCabinet.IsSearched, Is.True);
            Assert.That(reloadedCabinet.Items.Select(i => i.DefinitionId).ToList(), Is.EqualTo(expectedRemainingIds));

            var reloadedCrowbar = reloadedCabinet.Items.First(i => i.DefinitionId == "crowbar");
            Assert.That(reloadedCrowbar.Condition, Is.EqualTo(0.74f).Within(0.01f));
            Assert.That(loadedChar.Inventory.CountById(takenId), Is.GreaterThanOrEqualTo(1));
        }

        // ================================================================================
        // M3 EXIT CRITERION 2: Overloading to 110% is possible, visibly punishing, and
        // recoverable by one input that drops the pack.
        // ================================================================================

        [Test]
        public void ExitCriterion2_OverloadingTo110PercentIsPunishingAndRecoverableBySingleDropPackInput()
        {
            var inv = new WeightInventory();
            var schoolPack = ItemCatalog.Instantiate("school_backpack"); // +14 kg -> 22.0 kg capacity
            Assert.That(inv.EquipPackOrBag(schoolPack), Is.True);
            Assert.That(inv.CapacityKg, Is.EqualTo(22.0f).Within(0.01f));

            // Load to ~24.2 kg (110% of 22.0 kg capacity).
            while (inv.LoadFraction < 1.08f)
            {
                Assert.That(inv.TryAdd(ItemCatalog.Instantiate("wood_plank", 1), allowOverload: true), Is.True);
            }

            Assert.That(inv.LoadFraction, Is.InRange(1.05f, 1.20f));
            var overloaded = inv.Encumbrance;
            Assert.That(overloaded.Band, Is.EqualTo(EncumbranceBand.Overloaded));
            Assert.That(overloaded.CanSprint, Is.False, "Overloaded character cannot sprint.");
            Assert.That(overloaded.WalkSpeedMultiplier, Is.EqualTo(0.65f).Within(0.001f), "-35% walk speed.");
            Assert.That(overloaded.DrainsStaminaWhileWalking, Is.True, "Stamina drains while walking overloaded.");

            // Single instant input: DropPack!
            var droppedGroundPack = inv.DropPack();
            Assert.That(droppedGroundPack, Is.Not.Null);
            Assert.That(inv.Encumbrance.Band, Is.EqualTo(EncumbranceBand.Unencumbered),
                "Dropping the pack immediately restores full mobility.");
            Assert.That(inv.Encumbrance.CanSprint, Is.True);
            Assert.That(droppedGroundPack.TotalWeightKg, Is.GreaterThan(15f));
        }

        [Test]
        public void GarbageBag_TearsAt60PercentWetnessAndCannotBeRepaired()
        {
            var inv = new WeightInventory();
            var bag = ItemCatalog.Instantiate("garbage_bag");
            inv.EquipPackOrBag(bag);
            inv.TryAdd(ItemCatalog.Instantiate("canned_beans"));
            inv.TryAdd(ItemCatalog.Instantiate("canned_chili"));

            var spilled = inv.StepWetnessAndThermalStorage(bagWetness: 0.65f, ambientCelsius: 5f);
            Assert.That(spilled, Is.Not.Null.And.Not.Empty,
                "docs/06, 6.2: Plastic garbage bag tears at 60% wetness and spills its load.");
            Assert.That(bag.IsRuined, Is.True);
            Assert.That(ItemRepair.TryRepairWeaponOrTool(bag, ItemCatalog.Instantiate("duct_tape")), Is.False,
                "docs/06, 6.3: Torn fabric/plastic bags are not repairable.");
        }

        // ================================================================================
        // M3 EXIT CRITERION 3: All 60+ recipes are reachable through context interaction,
        // none requires a global recipe browser, and zero craft/extend antifungal doses.
        // ================================================================================

        [Test]
        public void ExitCriterion3_All60PlusRecipesAreReachableViaContextInteractionWithNoGlobalBrowser()
        {
            Assert.That(RecipeCatalog.Count, Is.GreaterThanOrEqualTo(60),
                "docs/06, 6.4 & M3 criterion 3: at least 60 authored recipes across the nine groups.");

            var groupsSeen = new HashSet<RecipeGroup>();
            var crafting = new CraftingSystem();
            var profs = new ProficiencySystem();

            // Read all printed manuals, recipe cards, leaflets, and the dam service binder safely.
            foreach (var spec in ItemCatalog.All)
            {
                if (spec.HasTag(ItemTags.Manual) || spec.HasTag(ItemTags.RecipePrint))
                {
                    var printInstance = new ItemInstance(spec);
                    crafting.ReadPrintedItem(printInstance, safeMinutesRead: 25f, profs, isUnderImmediateThreat: false);
                }
            }

            var stationTags = new[]
            {
                ItemTags.HeatSource, ItemTags.Pot, ItemTags.Hammer, ItemTags.Wrench,
                ItemTags.Sewing, ItemTags.Sharp, ItemTags.Chopping, ItemTags.Blunt, ItemTags.Firearm,
            };

            foreach (var recipe in RecipeCatalog.All)
            {
                groupsSeen.Add(recipe.Group);

                // Antifungal non-craftability law (docs/06, 6.5):
                Assert.That(recipe.OutputItemId, Is.Not.EqualTo("antifungal_vial"),
                    $"Recipe '{recipe.Id}' illegally produces an antifungal dose!");

                // Stock an inventory with this recipe's exact inputs + required tool tags and verify it surfaces
                // directly through its physical InteractionContext!
                var testInv = new WeightInventory();
                testInv.EquipPackOrBag(ItemCatalog.Instantiate("hiking_pack"));
                testInv.EquipPackOrBag(ItemCatalog.Instantiate("duffel_bag"));

                foreach (var input in recipe.Inputs)
                {
                    Assert.That(ItemCatalog.TryGet(input.ItemId, out var inSpec), Is.True,
                        $"Recipe '{recipe.Id}' references unknown input item '{input.ItemId}'.");
                    if (inSpec.Stackable)
                    {
                        testInv.TryAdd(ItemCatalog.Instantiate(input.ItemId, input.Count), allowOverload: true, allowAbove130: true);
                    }
                    else
                    {
                        for (var k = 0; k < input.Count; k++)
                        {
                            testInv.TryAdd(ItemCatalog.Instantiate(input.ItemId, 1), allowOverload: true, allowAbove130: true);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(recipe.OutputItemId))
                {
                    Assert.That(ItemCatalog.TryGet(recipe.OutputItemId, out _), Is.True,
                        $"Recipe '{recipe.Id}' references unknown output item '{recipe.OutputItemId}'.");
                }

                var contextualMatches = crafting.GetAvailableInContext(recipe.Context, testInv, stationTags);
                Assert.That(contextualMatches.Any(r => r.Id == recipe.Id), Is.True,
                    $"Recipe '{recipe.Id}' failed to appear in its physical context '{recipe.Context}'.");
            }

            Assert.That(groupsSeen.Count, Is.EqualTo(9), "All 9 recipe groups must be populated.");

            // Reference notebook is strictly text-only.
            var notebookText = crafting.ReadKnownRecipesNotebook();
            Assert.That(notebookText, Does.Contain("REFERENCE ONLY"));
        }

        // ================================================================================
        // M3 EXIT CRITERION 4: Proficiency at level 5 is measurably +30% and no more,
        // changes no damage value, and unlocks nothing.
        // ================================================================================

        [Test]
        public void ExitCriterion4_ProficiencyLevel5IsCappedAtPlus30PercentChangesZeroDamageAndUnlocksNothing()
        {
            var profs = new ProficiencySystem(StartingTrait.Carpenter);
            Assert.That(profs.GetLevel(ProficiencyKind.Carpentry), Is.EqualTo(2),
                "Carpenter starting trait begins at Carpentry level 2 (80 actions).");

            // Push every proficiency well past 900 actions (up to 5,000 actions) and verify hard +30% cap.
            foreach (var kind in ProficiencySystem.AllKinds)
            {
                profs.RecordAction(kind, 5000);
                Assert.That(profs.GetLevel(kind), Is.EqualTo(5));
                Assert.That(profs.GetBonus(kind), Is.EqualTo(0.30f).Within(1e-5f),
                    $"Proficiency {kind} exceeded the +30% hard progression cap!");
                Assert.That(profs.GetEfficiencyMultiplier(kind), Is.EqualTo(1.30f).Within(1e-5f));
                Assert.That(profs.GetMeleeDamageMultiplier(kind), Is.EqualTo(1.00f).Within(1e-6f),
                    "No proficiency may ever change melee damage.");
                Assert.That(profs.UnlocksAnyRecipeOrAction(kind), Is.False,
                    "No proficiency may unlock any recipe, action, or interaction.");
            }

            // Verify ConditionCard prints words (clumsy / practised / competent) with ZERO digits!
            var report = ConditionCard.Build(
                new CoreTemperature(), new SurvivalNeeds(), Loadouts.Starting(), clock: null,
                body: null, illnesses: null, bite: null, proficiencies: profs);

            Assert.That(report.Proficiencies.Count, Is.EqualTo(6));
            var allSkillText = string.Join(" ", report.Proficiencies.Select(l => $"{l.Label} {l.Text}"));
            Assert.That(allSkillText.Any(char.IsDigit), Is.False,
                $"ConditionCard proficiency section must never print digits. Got: {allSkillText}");
            Assert.That(allSkillText, Does.Contain("competent"));
        }

        [Test]
        public void ManualReading_DoublesPracticeGainForNext40ActionsOnly()
        {
            var profs = new ProficiencySystem(StartingTrait.Carpenter); // traitScale = 1.0 on Blade
            profs.ApplyManualRead(ProficiencyKind.Blade);
            Assert.That(profs.GetManualBoostActionsRemaining(ProficiencyKind.Blade), Is.EqualTo(40));

            profs.RecordAction(ProficiencyKind.Blade, 40);
            Assert.That(profs.GetPracticePoints(ProficiencyKind.Blade), Is.EqualTo(80f).Within(0.01f),
                "40 actions under 2x manual boost must yield 80 practice points (Level 2).");
            Assert.That(profs.GetManualBoostActionsRemaining(ProficiencyKind.Blade), Is.EqualTo(0));

            profs.RecordAction(ProficiencyKind.Blade, 5);
            Assert.That(profs.GetPracticePoints(ProficiencyKind.Blade), Is.EqualTo(85f).Within(0.01f));
        }

        // ================================================================================
        // M3 EXIT CRITERION 5: Save round-trip passes, stays under 8 MB with a 40,000-item
        // world and fully searched town, and writes in under 400 ms.
        // ================================================================================

        [Test]
        public void ExitCriterion5_BinarySaveRoundTripWith40000ItemsAndSearchedTownStaysUnder8MBAnd400ms()
        {
            var worldContainers = RegionLootPlanner.GenerateFortyThousandItemBenchmarkWorld();

            // Fully search every container in the town centre (500 containers searched & modified).
            for (var i = 0; i < 500; i++)
            {
                worldContainers[i].MarkSearched();
                if (i % 4 == 0 && worldContainers[i].Items.Count > 0)
                {
                    var dummyInv = new WeightInventory();
                    worldContainers[i].TryTake(worldContainers[i].Items[0], dummyInv, allowOverload: true);
                }
            }

            var world = new WorldStateBlock
            {
                RegionSeed = 0x5A7EC0DEu,
                ElapsedGameSeconds = 12 * 86400.0 + 3600.0,
                GridFailureDay = 7,
                CurrentWeather = WeatherState.Rain,
                TakenAntifungalDosesMask = 0b0101,
                DamGeneratorRestored = true,
                DamGeneratorRunning = true,
                DamGeneratorDieselLitres = 18.5f,
            };
            world.Containers.AddRange(worldContainers);

            var character = new CharacterStateBlock
            {
                Trait = StartingTrait.Nurse,
                Position = new float3(124f, 6.5f, -88f),
                YawDegrees = 142f,
                DistanceTravelledMetres = 14250f,
                ZombiesKilled = 9,
                LowestCoreCelsius = 34.4f,
                HoursSpentWet = 11.5f,
            };
            character.Needs.Set(1940f, 76f, 38f);
            character.CoreTemp.SetCelsius(36.3f);
            character.Body.Inflict(WoundType.Laceration, BodyPart.LeftArm).IsBandaged = true;
            character.Illnesses.Catch(IllnessKind.Dysentery);
            character.Inventory.EquipPackOrBag(ItemCatalog.Instantiate("hiking_pack"));
            character.Inventory.TryAdd(ItemCatalog.Instantiate("crowbar"));
            character.Inventory.TryAdd(ItemCatalog.Instantiate("antifungal_vial"));
            character.LastThreeFoodsEaten.AddRange(new[] { "Canned Beans", "Smoked Meat Strips", "Cup of Rose-Hip Tea" });

            var meta = new PlayerMetaBlock { AccessibilityBitmask = 0b101, AccessibilityTextScalePercent = 125 };
            var saveSystem = new ColdfallSaveSystem(_tempSaveDir);

            // Warm JIT once, then measure authoritative quit save on the 40,000-item world + searched town.
            saveSystem.WriteRollingAutosave(world, character, meta);
            saveSystem.SaveOnQuit(world, character, meta);

            Assert.That(saveSystem.LastWriteSizeBytes, Is.LessThan(ColdfallSaveSystem.MaxSaveBudgetBytes),
                $"Save size {saveSystem.LastWriteSizeBytes} bytes exceeded the 8 MB ceiling!");
            Assert.That(saveSystem.LastWriteDurationMs, Is.LessThan(ColdfallSaveSystem.MaxWriteBudgetMilliseconds),
                $"Save write {saveSystem.LastWriteDurationMs:F2} ms exceeded the 400 ms ceiling!");

            // Reload against fresh 40,000-item baseline and verify round-trip fidelity across all 3 blocks.
            var freshBaseline = RegionLootPlanner.GenerateFortyThousandItemBenchmarkWorld();
            Assert.That(saveSystem.TryLoadOrRecover(
                freshBaseline, out var loadedWorld, out var loadedChar, out var loadedMeta), Is.True);

            Assert.That(loadedWorld.ElapsedGameSeconds, Is.EqualTo(world.ElapsedGameSeconds).Within(0.01));
            Assert.That(loadedWorld.DamGeneratorRestored, Is.True);
            Assert.That(loadedWorld.DamGeneratorDieselLitres, Is.EqualTo(18.5f).Within(0.01f));
            Assert.That(loadedWorld.Containers.Count(c => c.IsSearched), Is.EqualTo(500));

            Assert.That(loadedChar.Trait, Is.EqualTo(StartingTrait.Nurse));
            Assert.That(loadedChar.Needs.Calories, Is.EqualTo(1940f).Within(0.1f));
            Assert.That(loadedChar.Body.Has(BodyPart.LeftArm, WoundType.Laceration), Is.True);
            Assert.That(loadedChar.Illnesses.Has(IllnessKind.Dysentery), Is.True);
            Assert.That(loadedChar.Inventory.CountById("antifungal_vial"), Is.EqualTo(1));
            Assert.That(loadedMeta.AccessibilityTextScalePercent, Is.EqualTo(125));
        }

        // ================================================================================
        // M3 EXIT CRITERION 6: Permadeath deletes the save, appends forensic run summary,
        // and the crash-recovery file cannot resurrect a dead character.
        // ================================================================================

        [Test]
        public void ExitCriterion6_PermadeathDeletesSaveAppendsForensicHistoryAndBlocksCrashRecoveryResurrection()
        {
            var saveSystem = new ColdfallSaveSystem(_tempSaveDir);
            var world = new WorldStateBlock { ElapsedGameSeconds = 9 * 86400.0 };
            var character = new CharacterStateBlock
            {
                RunGuid = "dead_run_001",
                DistanceTravelledMetres = 8400f,
                ZombiesKilled = 4,
                LowestCoreCelsius = 27.9f,
                HoursSpentWet = 14.2f,
            };
            character.LastThreeFoodsEaten.Add("Canned Vegetable Soup");
            var meta = new PlayerMetaBlock();

            // Write both a rolling autosave AND a backup copy of autosave.tmp to simulate a lingering crash file.
            saveSystem.WriteRollingAutosave(world, character, meta);
            var stashedCrashBytes = File.ReadAllBytes(saveSystem.AutosaveTempFilePath);
            saveSystem.SaveOnQuit(world, character, meta);
            Assert.That(File.Exists(saveSystem.SaveFilePath), Is.True);

            // Character dies of hypothermia!
            var summary = saveSystem.TriggerPermadeath(character, world, meta, "hypothermia in Westridge Pines");
            Assert.That(File.Exists(saveSystem.SaveFilePath), Is.False, "Permadeath must delete save.dat.");
            Assert.That(File.Exists(saveSystem.AutosaveTempFilePath), Is.False, "Permadeath must delete autosave.tmp.");

            var persistedMeta = saveSystem.LoadPlayerMeta();
            Assert.That(persistedMeta.RunHistory.Count, Is.EqualTo(1));
            var formatted = summary.FormatForensicSummary();
            Assert.That(formatted, Does.Contain("hypothermia in Westridge Pines"));
            Assert.That(formatted, Does.Contain("Canned Vegetable Soup"));
            Assert.That(formatted.ToLowerInvariant(), Does.Not.Contain("score"));

            // Simulate a crash leaving autosave.tmp behind on disk — recovery MUST refuse to resurrect!
            File.WriteAllBytes(saveSystem.AutosaveTempFilePath, stashedCrashBytes);
            Assert.That(saveSystem.TryLoadOrRecover(null, out var resurrectedWorld, out var resurrectedChar, out _), Is.False,
                "docs/09, 9.7 & M3 criterion 6: Crash-recovery file must NEVER resurrect a dead character!");
            Assert.That(resurrectedChar, Is.Null);
            Assert.That(File.Exists(saveSystem.AutosaveTempFilePath), Is.False,
                "Tombstoned crash-recovery file must be purged automatically.");
        }

        // ================================================================================
        // M3 EXIT CRITERION 7 & FOOD/WATER/ILLNESS: Region calories land inside 40-50 days;
        // boiling, freezing, rain barrels, tainted dysentery, and wound infection work.
        // ================================================================================

        [Test]
        public void ExitCriterion7_RegionTotalAvailableCaloriesLandWithin40To50GameDays()
        {
            var audit = RegionCalorieAuditor.AuditCanonicalValley(0xC01DFA11u);
            Assert.That(audit.CarefulPlayerDays,
                Is.InRange(RegionCalorieAuditor.MinTargetDays, RegionCalorieAuditor.MaxTargetDays),
                $"M3 criterion 7: Region calories yielded {audit.CarefulPlayerDays:F1} days ({audit.TotalCalories:F0} kcal), expected 40-50 days.");
        }

        [Test]
        public void FoodWaterAndRemainingIllnesses_ObeyFreezeBoilRainBarrelAndDysenteryRules()
        {
            // 1. Sub-zero outdoor storage freezes meat and pauses spoilage; frozen meat cannot be cooked until thawed.
            var venison = ItemCatalog.Instantiate("raw_venison");
            FoodAndWaterSim.StepFoodStorage(venison, gameHours: 48f, ambientCelsius: -8f);
            Assert.That(venison.IsFrozen, Is.True);
            Assert.That(venison.FoodState, Is.EqualTo(FoodState.Frozen));
            Assert.That(venison.SpoilProgress, Is.EqualTo(0f));

            var rng = new Random(42u);
            Assert.That(FoodAndWaterSim.TryCook(venison, hasHeatSource: true, proficiencies: null, ref rng), Is.False,
                "Frozen food must be thawed before cooking.");
            Assert.That(FoodAndWaterSim.TryThaw(venison, ambientCelsius: 18f), Is.True);
            Assert.That(FoodAndWaterSim.TryCook(venison, hasHeatSource: true, proficiencies: new ProficiencySystem(StartingTrait.LineCook), ref rng), Is.True);

            // 2. Boiling tainted water requires heat + pot + 8 game minutes; tainted water causes Dysentery (3x hydration drain).
            var taintedBottle = ItemCatalog.Instantiate("water_bottle_tainted");
            Assert.That(taintedBottle.WaterQuality, Is.EqualTo(WaterQuality.Tainted));
            Assert.That(FoodAndWaterSim.TryBoilWater(taintedBottle, hasHeatSource: true, hasPot: true, boiledGameMinutes: 4f), Is.False);
            Assert.That(FoodAndWaterSim.TryBoilWater(taintedBottle, hasHeatSource: true, hasPot: true, boiledGameMinutes: 8f), Is.True);
            Assert.That(taintedBottle.WaterQuality, Is.EqualTo(WaterQuality.Treated));

            var needs = new SurvivalNeeds();
            var core = new CoreTemperature();
            var illnesses = new Illnesses();
            var dysenteryRng = new Random(1u);
            var caughtDysentery = false;
            for (var i = 0; i < 12 && !caughtDysentery; i++)
            {
                var outcome = FoodAndWaterSim.DrinkWater(WaterQuality.Tainted, 15f, needs, core, illnesses, ref dysenteryRng);
                caughtDysentery = outcome.ContractedDysentery;
            }

            Assert.That(caughtDysentery && illnesses.Has(IllnessKind.Dysentery), Is.True);
            Assert.That(illnesses.HydrationDrainMultiplier, Is.EqualTo(3f).Within(0.01f),
                "docs/03, 3.10: Dysentery triples hydration drain.");

            // 3. Rain barrels collect in autumn rain and stop working on day 20 when winter arrives.
            var calendar = new WorldDecayCalendar();
            var barrel = new RainBarrelSim(initialLitres: 2f);
            calendar.EvaluateAt(day: 5, outdoorCelsius: 6f, baseWeather: WeatherState.Rain);
            barrel.Step(4f, WeatherState.Rain, calendar);
            Assert.That(barrel.StoredLitres, Is.GreaterThan(5f));

            calendar.EvaluateAt(day: 20, outdoorCelsius: -6f, baseWeather: WeatherState.LightSnow);
            Assert.That(barrel.TryCollectTaintedLitres(1f, calendar), Is.EqualTo(0f),
                "docs/05, 5.5: Rain barrels stop working on day 20 when winter arrives.");
        }
    }
}
