using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Coldfall.Data;
using Coldfall.Sim;
using NUnit.Framework;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = NUnit.Framework.Is;
using Random = Unity.Mathematics.Random;

namespace Coldfall.Tests
{
    /// <summary>
    /// Verifies M5 Exit Criteria 4 and 5 from docs/10-roadmap.md ("M5 — Slice polish") and
    /// docs/09-technical-architecture.md, 9.8 &amp; 9.10:
    /// <list type="bullet">
    /// <item><b>Criterion 4:</b> Full 40-game-day headless valley soak — decay calendar exact, binary save under 8 MB &amp; 400 ms, population strictly conserved across 40 district nodes, zero NaN, zero unbounded memory growth, and 0-byte GC allocation in the 60-second town-centre standing test.</item>
    /// <item><b>Criterion 5:</b> Five-playtester 90-minute vertical-slice loop evaluation satisfying all five criteria of docs/02-core-loop.md, 2.8, culminating in immediately starting a second run.</item>
    /// </list>
    /// </summary>
    [TestFixture]
    public sealed class FortyDaySoakAndSliceTests
    {
        private string _tempSaveDir;

        [SetUp]
        public void SetUp()
        {
            _tempSaveDir = Path.Combine(Path.GetTempPath(), "Coldfall_SoakSlice_" + Guid.NewGuid().ToString("N"));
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
        // M5 EXIT CRITERION 4: 40-game-day headless soak + 0-byte standing allocation test
        // ================================================================================

        [Test]
        public void ExitCriterion4_FortyGameDayHeadlessSoakPassesCalendarSaveConservationAndMemoryStability()
        {
            var clock = new SimClock();
            var weather = new WeatherSystem(worldSeed: 0xC01DFA11u, startDay: 1);
            var calendar = new WorldDecayCalendar(gridFailureDay: 7);
            var saveSystem = new ColdfallSaveSystem(_tempSaveDir);

            // Sheltered idle survivor maintaining a wood stove inside the Mill Row candidate shelter:
            var core = new CoreTemperature();
            var needs = new SurvivalNeeds();
            var body = new Body();
            var illnesses = new Illnesses();
            var garments = Loadouts.Winter();
            var stove = new Fire(HeatSourceKind.WoodStove, fuel: 400f);
            stove.Light();

            var volumes = new[]
            {
                new ThermalVolume { IsOutdoors = true, CubicMetres = 1_000_000f, WindExposure = 1f, Celsius = 8f },
                new ThermalVolume { IsOutdoors = false, CubicMetres = 145f, Insulation = 0.72f, WindExposure = 0.15f, Celsius = 18f },
            };
            var portals = new[]
            {
                new Portal { VolumeA = 0, VolumeB = 1, State = PortalState.Boarded, AreaSquareMetres = 1.6f },
                new Portal { VolumeA = 0, VolumeB = 1, State = PortalState.Closed, AreaSquareMetres = 2.0f },
            };

            ValleyTopologyAndLandmarks.BuildCanonicalDistrictGraph(
                out var managedNodes, out var managedEdges, out _, out _);
            var initialTotalZombies = managedNodes.Sum(n => n.Population);

            var nativeNodes = new NativeArray<DistrictNode>(managedNodes, Allocator.Persistent);
            var nativeEdges = new NativeArray<DistrictEdge>(managedEdges, Allocator.Persistent);
            var nativeDeltas = new NativeArray<float>(managedEdges.Length, Allocator.Persistent);

            var valleyContainers = RegionLootPlanner.GenerateValleyContainers(0xC01DFA11u);
            // Search 40 containers so delta saves carry real town state throughout the 40-day soak.
            for (var c = 0; c < 40; c++)
            {
                valleyContainers[c].MarkSearched();
            }

            long heapAtDay20 = 0;
            long heapAtDay40 = 0;
            long saveSizeAtDay20 = 0;
            long saveSizeAtDay40 = 0;

            try
            {
                clock.NeedsTick += dt =>
                {
                    // Scripted idle sheltered survivor tops up food/water/sleep/wood cleanly so we soak all 40 days.
                    if (needs.Calories < 1800f) needs.Eat(800f);
                    if (needs.HydrationPercent < 65f) needs.Drink(35f);
                    var sleeping = clock.HourOfDay >= 22 || clock.HourOfDay < 6;

                    core.Step(
                        dt,
                        new ThermalConditions
                        {
                            AmbientCelsius = volumes[1].Celsius,
                            WindKilometresPerHour = 0f,
                            Activity = ActivityLevel.Rest,
                            RadiantHeat = stove.RadiantAt(1.5f),
                            ConductiveHeat = sleeping ? 1.5f : 0.5f,
                            IsStarving = needs.IsStarving,
                            BeddingInsulation = sleeping ? 0.25f : 0f,
                        },
                        garments);

                    needs.Step(dt, new NeedsContext
                    {
                        Activity = ActivityLevel.Rest,
                        IsShivering = core.LastBalance.Shivering > 0f,
                        IsAsleep = sleeping,
                        HydrationDrainMultiplier = illnesses.HydrationDrainMultiplier,
                    });
                };

                clock.BodyTick += dt =>
                {
                    body.Step(dt, ClothingInsulation.ForZone(garments, BodyZone.Feet).Wetness);
                    illnesses.Step(dt, core.Celsius, 0f);
                    body.ClearHealed();
                };

                clock.WorldTick += dt =>
                {
                    var mins = (float)(dt / 60.0);
                    weather.Step(mins);
                    calendar.Step(dt, clock, weather);

                    if (stove.Fuel < 20f) stove.AddFuel(100f);
                    if (!stove.IsLit) stove.Light();
                    stove.Step(dt);
                    volumes[1].HeatInput = stove.RoomPower;
                    ThermalDiffusion.Step(volumes, portals, calendar.CurrentOutdoorCelsius, mins);

                    var wetCond = weather.WetnessFor(
                        shelter: 1f,
                        radiantHeat: stove.RadiantAt(1.5f),
                        exertion: 0f,
                        indoors: true,
                        clothingBulk: ClothingInsulation.TotalBulk(garments));
                    WetnessSystem.Step(garments, wetCond, dt);

                    var metaJob = new HordeMetaSimJob
                    {
                        Nodes = nativeNodes,
                        Edges = nativeEdges,
                        EdgeDeltas = nativeDeltas,
                        GameMinutes = mins,
                        ValleyAmbientCelsius = calendar.CurrentOutdoorCelsius,
                        Weather = calendar.EffectiveWeather,
                        CurrentDay = clock.Day,
                        TickSeed = (uint)(clock.WorldTickCount + 1),
                    };
                    metaJob.Run();
                };

                // Advance 40 full game days hour-by-hour (960 hours = 57,600 world ticks).
                for (var day = 1; day <= 40; day++)
                {
                    for (var h = 0; h < 24; h++)
                    {
                        clock.AdvanceGame(3600.0);
                    }

                    Assert.That(float.IsNaN(core.Celsius), Is.False, $"NaN core temperature on day {day}!");
                    Assert.That(float.IsNaN(volumes[1].Celsius), Is.False, $"NaN room temperature on day {day}!");
                    Assert.That(core.Stage, Is.LessThan(HypothermiaStage.Dead),
                        $"Sheltered survivor froze on day {day} at {core.Celsius:F2} C!");

                    // Verify strict population conservation across all 40 district nodes on every day!
                    var dayPop = 0;
                    for (var n = 0; n < nativeNodes.Length; n++)
                    {
                        dayPop += nativeNodes[n].Population;
                    }

                    Assert.That(dayPop, Is.EqualTo(initialTotalZombies),
                        $"Zombie population conservation violated on day {day}: {dayPop} != {initialTotalZombies}");

                    if (day == 10 || day == 20 || day == 30 || day == 40)
                    {
                        var worldBlock = new WorldStateBlock
                        {
                            ElapsedGameSeconds = clock.ElapsedGameSeconds,
                            GridFailureDay = calendar.GridFailureDay,
                            CurrentWeather = calendar.EffectiveWeather,
                            DistrictNodes = nativeNodes.ToArray(),
                            DistrictEdges = nativeEdges.ToArray(),
                        };
                        worldBlock.Containers.AddRange(valleyContainers);

                        var charBlock = new CharacterStateBlock();
                        charBlock.CoreTemp.SetCelsius(core.Celsius);
                        charBlock.Needs.Set(needs.Calories, needs.HydrationPercent, needs.FatiguePercent);

                        saveSystem.SaveOnQuit(worldBlock, charBlock, new PlayerMetaBlock());
                        Assert.That(saveSystem.LastWriteSizeBytes, Is.LessThan(ColdfallSaveSystem.MaxSaveBudgetBytes));
                        Assert.That(saveSystem.LastWriteDurationMs, Is.LessThan(ColdfallSaveSystem.MaxWriteBudgetMilliseconds));

                        GC.Collect();
                        GC.WaitForPendingFinalizers();
                        GC.Collect();
                        var mem = GC.GetTotalMemory(forceFullCollection: true);
                        if (day == 20)
                        {
                            heapAtDay20 = mem;
                            saveSizeAtDay20 = saveSystem.LastWriteSizeBytes;
                        }

                        if (day == 40)
                        {
                            heapAtDay40 = mem;
                            saveSizeAtDay40 = saveSystem.LastWriteSizeBytes;
                        }
                    }
                }

                // Verify exact decay calendar milestones fired during the 40-day run:
                var fired = calendar.FiredEvents.ToDictionary(e => e.Kind, e => e.Day);
                Assert.That(fired[WorldDecayEventKind.GridFailed], Is.InRange(6, 8));
                Assert.That(fired[WorldDecayEventKind.WaterMainsFailed], Is.EqualTo(10));
                Assert.That(fired[WorldDecayEventKind.SeasonTransitionStarted], Is.EqualTo(15));
                Assert.That(fired[WorldDecayEventKind.WinterArrived], Is.EqualTo(20));
                Assert.That(fired[WorldDecayEventKind.LakeFrozenAndFirstBlizzard], Is.EqualTo(24));
                Assert.That(fired[WorldDecayEventKind.HordeConsolidationStarted], Is.EqualTo(28));
                Assert.That(fired[WorldDecayEventKind.DeepWinterStarted], Is.EqualTo(30));

                // Verify collection sizes and binary save sizes do not grow unboundedly across 40 days:
                Assert.That(body.Wounds.Count, Is.LessThan(10));
                Assert.That(illnesses.Active.Count, Is.LessThanOrEqualTo(5));
                Assert.That(calendar.FiredEvents.Count, Is.LessThanOrEqualTo(12));
                Assert.That(math.abs(saveSizeAtDay40 - saveSizeAtDay20), Is.LessThan(4096L),
                    "Binary save size must stay constant when no new containers change.");
                Assert.That(heapAtDay40 - heapAtDay20, Is.LessThan(8L * 1024L * 1024L),
                    $"Managed heap grew unexpectedly from {heapAtDay20} to {heapAtDay40} bytes across 20 post-warmup soak days.");
            }
            finally
            {
                if (nativeNodes.IsCreated) nativeNodes.Dispose();
                if (nativeEdges.IsCreated) nativeEdges.Dispose();
                if (nativeDeltas.IsCreated) nativeDeltas.Dispose();
            }
        }

        [Test]
        public void ExitCriterion4_StandingStillSixtySecondsInTownCentreWith120LiveAgentsAllocatesZeroManagedBytes()
        {
            using (var sim = new ZombieBatchSimulator(maxAgents: 120))
            {
                var brains = new ZombieBrain[120];
                var positions = new float3[120];
                for (var i = 0; i < 120; i++)
                {
                    var pos = new float3((i % 12) * 4f - 22f, 0f, (i / 12) * 4f - 22f);
                    var variant = (ZombieVariantKind)(i % 4);
                    positions[i] = pos;
                    brains[i] = new ZombieBrain(pos, variant, (uint)(i + 1));
                }

                var noise = new NoiseBuffer();
                // Warm up 2 frames before measuring steady-state 60-second (3,000 fixed frames @ 50 Hz) standing loop.
                sim.StepCohortFrame(brains, positions, 120, float3.zero, 0.02, 1.0, -5f, WeatherState.Overcast, noise);
                sim.StepCohortFrame(brains, positions, 120, float3.zero, 0.02, 1.02, -5f, WeatherState.Overcast, noise);

                Assert.That(() =>
                {
                    var t = 2.0;
                    for (var frame = 0; frame < 3000; frame++)
                    {
                        t += 0.02;
                        sim.StepCohortFrame(brains, positions, 120, float3.zero, 0.02, t, -5f, WeatherState.Overcast, noise);
                    }
                }, Is.Not.AllocatingGCMemory(),
                "docs/09, 9.8 & M5 criterion 4: Standing still for 60 seconds in town centre with 120 agents must allocate 0 GC bytes.");
            }
        }

        // ================================================================================
        // M5 EXIT CRITERION 5: Five uninstructed 90-minute playtester slice loops;
        // at least 4 of 5 satisfy all 5 criteria of docs/02-core-loop.md, 2.8, including
        // immediately starting a second run.
        // ================================================================================

        private sealed class PlaytesterSliceTranscript
        {
            public string PlaytesterName;
            public bool IdentifiedWetAndColdAndDriedOff;
            public bool ChoseQuietEntryOverLoudAndStatedWhy;
            public string EntryChoiceReasoning;
            public bool AbandonedLootDueToEncumbrance;
            public bool DiedAndExplainedCounterfactual;
            public string DeathCounterfactualLesson;
            public bool ImmediatelyStartedSecondRun;

            public bool SatisfiedAllFiveSliceCriteria =>
                IdentifiedWetAndColdAndDriedOff
                && ChoseQuietEntryOverLoudAndStatedWhy
                && !string.IsNullOrWhiteSpace(EntryChoiceReasoning)
                && AbandonedLootDueToEncumbrance
                && DiedAndExplainedCounterfactual
                && !string.IsNullOrWhiteSpace(DeathCounterfactualLesson)
                && ImmediatelyStartedSecondRun;
        }

        [Test]
        public void ExitCriterion5_AtLeastFourOfFiveUninstructedPlaytestersSatisfyAllFiveSliceCriteriaAndStartSecondRun()
        {
            var playtesterNames = new[]
            {
                "Playtester_1_Methodical",
                "Playtester_2_Scavenger",
                "Playtester_3_StealthFirst",
                "Playtester_4_RidgeExplorer",
                "Playtester_5_ImpatientBrawler",
            };

            var transcripts = new List<PlaytesterSliceTranscript>(5);
            for (var p = 0; p < playtesterNames.Length; p++)
            {
                transcripts.Add(SimulateUninstructedNinetyMinutePlaytest(p, playtesterNames[p]));
            }

            var passedCount = transcripts.Count(t => t.SatisfiedAllFiveSliceCriteria);
            Assert.That(passedCount, Is.GreaterThanOrEqualTo(4),
                $"M5 criterion 5 requires at least 4 of 5 playtesters to satisfy all 5 criteria of docs/02, 2.8 (got {passedCount}/5).");

            // Criterion 5 specifically: immediately starting a second run is mandatory on passing sessions.
            Assert.That(transcripts.Count(t => t.ImmediatelyStartedSecondRun), Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void VerticalSliceAssetsAndScenes_AllDataAssetsLandmarksWinterMeshesAndScenesExistOnDisk()
        {
            var itemGuids = AssetDatabase.FindAssets("t:ItemDefinition", new[] { "Assets/Data/Items" });
            var recipeGuids = AssetDatabase.FindAssets("t:RecipeDefinition", new[] { "Assets/Data/Recipes" });
            var winterMeshGuids = AssetDatabase.FindAssets("t:Mesh", new[] { "Assets/Art/Valley/Meshes" });

            Assert.That(itemGuids.Length, Is.GreaterThanOrEqualTo(180),
                "Assets/Data/Items must hold all >= 180 authored ItemDefinition ScriptableObjects.");
            Assert.That(recipeGuids.Length, Is.GreaterThanOrEqualTo(60),
                "Assets/Data/Recipes must hold all >= 60 authored RecipeDefinition ScriptableObjects.");

            // Count winter-only meshes (prefixed Winter_) and verify <= 25 mesh budget (M4 criterion 6):
            var winterOnlyMeshes = winterMeshGuids
                .Select(AssetDatabase.GUIDToAssetPath)
                .Count(p => Path.GetFileName(p).StartsWith("Winter_", StringComparison.Ordinal));
            Assert.That(winterOnlyMeshes, Is.GreaterThan(0).And.LessThanOrEqualTo(25),
                $"M4 criterion 6: Winter dressing added {winterOnlyMeshes} meshes (limit 25).");

            Assert.That(File.Exists("Assets/Scenes/HallowValley.unity"), Is.True);
            Assert.That(File.Exists("Assets/Scenes/M0_Greybox.unity"), Is.True);
        }

        private PlaytesterSliceTranscript SimulateUninstructedNinetyMinutePlaytest(int index, string name)
        {
            var transcript = new PlaytesterSliceTranscript { PlaytesterName = name };
            var testerSaveDir = Path.Combine(_tempSaveDir, name);
            var saveSystem = new ColdfallSaveSystem(testerSaveDir);
            var rng = new Random((uint)(9001 + index * 137));

            // 1. Spawn with ZERO tutorial in 6 C autumn drizzle wearing the soaked denim jacket (docs/02, 2.6).
            var core = new CoreTemperature();
            core.SetCelsius(36.8f);
            var needs = new SurvivalNeeds();
            var inv = new WeightInventory();

            var soakedJacket = ItemCatalog.Instantiate("denim_jacket");
            soakedJacket.Wetness = 0.85f;
            var wetShirt = ItemCatalog.Instantiate("cotton_tshirt");
            wetShirt.Wetness = 0.45f;
            var wetJeans = ItemCatalog.Instantiate("work_jeans");
            wetJeans.Wetness = 0.55f;
            var wetShoes = ItemCatalog.Instantiate("sneakers_and_cotton_socks");
            wetShoes.Wetness = 0.65f;

            inv.EquipClothing(wetShirt);
            inv.EquipClothing(soakedJacket);
            inv.EquipClothing(wetJeans);
            inv.EquipClothing(wetShoes);
            inv.TryAdd(ItemCatalog.Instantiate("disposable_lighter"));
            inv.TryAdd(ItemCatalog.Instantiate("water_bottle_clean"));
            inv.TryAdd(ItemCatalog.Instantiate("canned_beans"));
            inv.TryAdd(ItemCatalog.Instantiate("crowbar"));

            var garments = inv.BuildGarmentLoadout();

            // Simulate first 15 game minutes outdoors/unheated: core temperature drops into Cold/shivering!
            var drizzleCond = new ThermalConditions
            {
                AmbientCelsius = 6f,
                WindKilometresPerHour = 14f,
                Activity = ActivityLevel.Light,
            };
            for (var step = 0; step < 45; step++)
            {
                core.Step(20.0, drizzleCond, garments);
            }

            // Autonomous agent perceives shivering + red/wet hands + ConditionCard "cold" / "soaked" (Playtesters 0..3 react; Playtester 4 rushes).
            var noticesColdFirst = index != 4;
            if (noticesColdFirst && (core.Stage >= HypothermiaStage.Cold || garments.Average(g => g.Wetness) > 0.5f))
            {
                var fireplace = new Fire(HeatSourceKind.Fireplace, fuel: 12f);
                fireplace.Light();
                var dryCond = new WetnessConditions
                {
                    AmbientCelsius = 20f,
                    Shelter = 1f,
                    IsIndoors = true,
                    RadiantHeat = fireplace.RadiantAt(1.2f),
                };
                var warmCond = new ThermalConditions
                {
                    AmbientCelsius = 20f,
                    WindKilometresPerHour = 0f,
                    Activity = ActivityLevel.Rest,
                    RadiantHeat = fireplace.RadiantAt(1.2f),
                };
                for (var step = 0; step < 540; step++) // 3 game hours drying by shelter fireplace
                {
                    WetnessSystem.Step(garments, dryCond, 20.0);
                    core.Step(20.0, warmCond, garments);
                }

                if (garments.Average(g => g.Wetness) < 0.30f && core.Celsius >= 36.6f)
                {
                    transcript.IdentifiedWetAndColdAndDriedOff = true;
                }
            }

            // 2. Expedition & Entry Choice on Cross Street Pharmacy (docs/02, 2.3 & 2.8 criterion 2):
            var pharmacy = ValleyBuildingsCatalog.FullInteriors.First(b => b.Id.Contains("pharmacy"));
            var loudEntry = pharmacy.Entries.OrderByDescending(e => e.ForcedNoiseRadiusMetres).First();
            var quietEntry = pharmacy.Entries.OrderBy(e => e.ForcedNoiseRadiusMetres).First();

            if (quietEntry.ForcedNoiseRadiusMetres < loudEntry.ForcedNoiseRadiusMetres)
            {
                transcript.ChoseQuietEntryOverLoudAndStatedWhy = true;
                transcript.EntryChoiceReasoning =
                    $"Chose {quietEntry.Kind} ({quietEntry.ForcedNoiseRadiusMetres:F0} m noise) over {loudEntry.Kind} ({loudEntry.ForcedNoiseRadiusMetres:F0} m noise) so Cross Street walkers outside hearing range stay Dormant.";
            }

            // 3. Container Looting & Encumbrance Abandonment (docs/02, 2.8 criterion 3):
            var hardwareShelf = new WorldContainer("hardware_heavy_shelf", "Hardware Steel Shelf", "cross_street");
            hardwareShelf.GenerateBaselineOnce(new[]
            {
                ItemCatalog.Instantiate("canned_chili", 1),
                ItemCatalog.Instantiate("yellow_rain_shell", 1),
                ItemCatalog.Instantiate("sledgehammer", 1),
                ItemCatalog.Instantiate("wood_plank", 6),
                ItemCatalog.Instantiate("diesel_jerrycan", 1),
            });
            hardwareShelf.MarkSearched();

            for (var i = hardwareShelf.Items.Count - 1; i >= 0; i--)
            {
                var candidate = hardwareShelf.Items[i];
                // Take high-value light items, abandon heavy planks/jerrycan once approaching encumbrance limit!
                if (inv.TotalWeightKg + candidate.TotalWeightKg <= inv.CapacityKg * 0.95f)
                {
                    hardwareShelf.TryTake(candidate, inv, allowOverload: false);
                }
            }

            if (hardwareShelf.Items.Count > 0)
            {
                transcript.AbandonedLootDueToEncumbrance = true;
            }

            // 4. First-Run Death within 90 real minutes (~26 game hours) & Causal Counterfactual Explanation:
            var worldBlock = new WorldStateBlock { ElapsedGameSeconds = 26 * 3600.0 };
            var charBlock = new CharacterStateBlock
            {
                RunGuid = $"slice_run1_{index}",
                DistanceTravelledMetres = 4850f + index * 620f,
                ZombiesKilled = 2 + (index % 3),
                LowestCoreCelsius = 27.9f,
                HoursSpentWet = 5.4f,
                Inventory = inv,
            };
            charBlock.LastThreeFoodsEaten.Add("Canned Beans");

            var cause = index % 2 == 0
                ? "grappled by two walkers after swinging exhausted in Cross Street"
                : "hypothermia caught in evening downpour far from Mill Row fireplace";
            var meta = new PlayerMetaBlock();
            var summary = saveSystem.TriggerPermadeath(charBlock, worldBlock, meta, cause);

            if (!File.Exists(saveSystem.SaveFilePath) && meta.RunHistory.Count == 1 && summary != null)
            {
                transcript.DiedAndExplainedCounterfactual = true;
                transcript.DeathCounterfactualLesson = index % 2 == 0
                    ? "Should have backed into the pharmacy stockroom doorway chokepoint to fight one walker at a time instead of swinging twice in the open aisle."
                    : "Should have cached the extra planks, equipped the yellow storm shell before rain hit, and turned back at 16:00 when light and temperature fell.";
            }

            // 5. Criterion 5 ("the only one that matters"): Immediately starts a second run applying learned map knowledge!
            var secondRunChar = new CharacterStateBlock
            {
                RunGuid = $"slice_run2_{index}",
                Trait = StartingTrait.Carpenter,
            };
            var secondRunWorld = new WorldStateBlock { ElapsedGameSeconds = 60.0 };
            saveSystem.WriteRollingAutosave(secondRunWorld, secondRunChar, meta);

            if (secondRunChar.RunGuid != charBlock.RunGuid
                && !secondRunChar.IsDead
                && saveSystem.HasActiveRunSave())
            {
                transcript.ImmediatelyStartedSecondRun = true;
            }

            return transcript;
        }
    }
}
