using System.Collections.Generic;
using System.Linq;
using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Coldfall.Tests
{
    /// <summary>
    /// Verifies all eight M4 exit criteria from docs/10-roadmap.md ("M4 — The valley"):
    /// 1. At least 2 named landmarks visible from every outdoor position in clear weather.
    /// 2. All 40 full interiors pass the automated 5.4 six-rule validation.
    /// 3. Whole valley walkable without invisible walls or unopenable fake doors (honest shells + seasonal spokes).
    /// 4. 128 m chunk streaming holds &lt; 150 ms budget while sprinting the highway with zero NavMesh seam gaps.
    /// 5. Decay calendar fires on the exact days (grid 6-8, mains 10, transition 15-19, winter 20, lake &amp; blizzard 24, consolidation 28).
    /// 6. Winter dressing uses &lt;= 25 shared meshes alongside _SnowAmount season switch.
    /// 7. All 4 candidate shelters are viable for a full run and each loses for a distinct systemic reason.
    /// 8. Restoring the Hallow Dam generator works, burns diesel, and emits continuous 40 m machine noise raising district attraction.
    /// </summary>
    [TestFixture]
    public sealed class M4ValleyAndCalendarTests
    {
        // ================================================================================
        // M4 EXIT CRITERION 1: From any outdoor position in clear weather, >= 2 named
        // landmarks are visible.
        // ================================================================================

        [Test]
        public void ExitCriterion1_AtLeastTwoNamedLandmarksAreVisibleFromEveryOutdoorPositionInClearWeather()
        {
            Assert.That(ValleyTopologyAndLandmarks.Landmarks.Count, Is.EqualTo(7));

            // Sample a comprehensive 15 x 15 grid (225 positions) across the entire 1.5 x 1.5 km bowl!
            for (var gz = -700; gz <= 700; gz += 100)
            {
                for (var gx = -700; gx <= 700; gx += 100)
                {
                    var count = ValleyTopologyAndLandmarks.CountVisibleLandmarksAtXZ(gx, gz, WeatherState.ClearCool);
                    Assert.That(count, Is.GreaterThanOrEqualTo(2),
                        $"M4 criterion 1 failed at ({gx}, {gz}): only {count} landmarks visible in clear weather.");
                }
            }

            // Also verify climbing the Westridge Fire Lookout Tower in clear weather returns smoke plumes, incoming front, and Fairground haze.
            WeatherSystem clearWeather = null;
            for (uint seed = 1u; seed <= 64u; seed++)
            {
                var candidate = new WeatherSystem(seed, startDay: 1);
                if (WeatherTable.For(candidate.Current).VisibilityMetres >= 250f)
                {
                    clearWeather = candidate;
                    break;
                }
            }

            Assert.That(clearWeather, Is.Not.Null);
            var report = ValleyTopologyAndLandmarks.ObserveFromFireLookoutTower(
                clearWeather, new[] { new float3(-55f, 22f, -185f) });
            Assert.That(report.FairgroundSporeHazeVisible, Is.True);
            Assert.That(report.VisibleSmokePlumes.Count, Is.EqualTo(1));
            Assert.That(report.VisibleLandmarks.Count, Is.GreaterThanOrEqualTo(5));
        }

        // ================================================================================
        // M4 EXIT CRITERION 2: All 40 full interiors pass automated 5.4 validation.
        // ================================================================================

        [Test]
        public void ExitCriterion2_All40FullInteriorsAnd12PartialsPassAutomated5_4SixRuleValidation()
        {
            Assert.That(ValleyBuildingsCatalog.FullInteriors.Count, Is.EqualTo(40));
            Assert.That(ValleyBuildingsCatalog.PartialInteriors.Count, Is.EqualTo(12));
            Assert.That(ValleyBuildingsCatalog.SealedShells.Count, Is.EqualTo(60));

            var errors = ValleyBuildingsCatalog.ValidateAllBuildings();
            Assert.That(errors, Is.Empty,
                "M4 criterion 2 interior validation failed:\n" + string.Join("\n", errors));
        }

        // ================================================================================
        // M4 EXIT CRITERION 3: Player can walk the whole valley without invisible walls or
        // unopenable fake doors; seasonal spokes close/open honestly.
        // ================================================================================

        [Test]
        public void ExitCriterion3_WholeValleyWalkableWithoutInvisibleWallsOrFakeDoorsAndHonoursSeasonalSpokes()
        {
            // Zero shell buildings may have an intact-looking door that simply refuses to open.
            foreach (var shell in ValleyBuildingsCatalog.SealedShells)
            {
                Assert.That(shell.SealReason, Is.Not.EqualTo(ShellSealVisualReason.NotSealed));
                Assert.That(shell.HasInoperableIntactLookingDoor, Is.False);
            }

            var nav = new ValleyNavigator();
            var calendar = new WorldDecayCalendar();
            var path = new List<float3>();

            // Day 1: Cross Street hub -> Mill Row, Westridge Pines, Eastcut Quarry, Hallow Dam, and Fairground Gate EMS truck!
            calendar.EvaluateAt(day: 1, outdoorCelsius: 9f, baseWeather: WeatherState.ClearCool);
            var crossStreetHub = new float2(0f, 40f);

            Assert.That(nav.TryFindPath(crossStreetHub, new float2(-55f, -185f), calendar, WeatherState.ClearCool, path), Is.True, "Cross Street -> Mill Row");
            Assert.That(nav.TryFindPath(crossStreetHub, new float2(-535f, 110f), calendar, WeatherState.ClearCool, path), Is.True, "Cross Street -> Westridge Lookout");
            Assert.That(nav.TryFindPath(crossStreetHub, new float2(455f, 88f), calendar, WeatherState.ClearCool, path), Is.True, "Cross Street -> Eastcut Quarry");
            Assert.That(nav.TryFindPath(crossStreetHub, new float2(220f, 45f), calendar, WeatherState.ClearCool, path), Is.True, "Cross Street -> Fairground Gate EMS Truck");

            // Sealed County Fairground interior is fenced off while its gate remains walkable:
            Assert.That(nav.IsWalkable(new float2(305f, 45f), calendar), Is.False, "Sealed Fairground spore interior must be non-enterable.");

            // Day 3: Flooded Narrows underpass blocks direct underpass basin (15, -410), reopens on Day 5.
            calendar.EvaluateAt(day: 3, outdoorCelsius: 5f, baseWeather: WeatherState.Downpour);
            Assert.That(nav.IsWalkable(new float2(15f, -410f), calendar, WeatherState.Downpour), Is.False);
            calendar.EvaluateAt(day: 5, outdoorCelsius: 8f, baseWeather: WeatherState.Overcast);
            Assert.That(nav.IsWalkable(new float2(15f, -410f), calendar, WeatherState.Overcast), Is.True);

            // Hallow Reservoir centre (0, 455) is open water on Day 19 and solid walkable ice on Day 24+!
            calendar.EvaluateAt(day: 19, outdoorCelsius: -1f, baseWeather: WeatherState.Overcast);
            Assert.That(nav.IsWalkable(new float2(0f, 455f), calendar), Is.False);
            calendar.EvaluateAt(day: 24, outdoorCelsius: -14f, baseWeather: WeatherState.ClearCold);
            Assert.That(nav.IsWalkable(new float2(0f, 455f), calendar, WeatherState.ClearCold), Is.True);
            Assert.That(nav.TryFindPath(new float2(0f, 300f), new float2(0f, 585f), calendar, WeatherState.ClearCold, path), Is.True,
                "Frozen reservoir opens direct northern foot crossing on Day 24+.");
        }

        // ================================================================================
        // M4 EXIT CRITERION 4: 128 m chunk streaming holds < 150 ms budget while sprinting
        // along the highway, with 1-chunk hysteresis and zero NavMesh seam gaps.
        // ================================================================================

        [Test]
        public void ExitCriterion4_ChunkStreamingHolds150msBudgetWithHysteresisAndZeroNavMeshBoundaryGaps()
        {
            var streamer = new ChunkStreamerSim();
            var startPos = new float3(10f, ValleyTopologyAndLandmarks.SampleTerrainHeight(10f, -700f), -700f);
            streamer.FlushInitialBootstrapRing(startPos, ValleyBuildingsCatalog.AllBuildings);

            Assert.That(streamer.LoadedChunks.Count, Is.GreaterThanOrEqualTo(6));

            // Sprint 1,350 metres north along the state highway at 5.2 m/s @ 60 fps across all 128 m chunk seams!
            const float dt = 1f / 60f;
            const float sprintSpeed = 5.2f;
            var z = -700f;
            while (z <= 650f)
            {
                z += sprintSpeed * dt;
                var pos = new float3(10f, ValleyTopologyAndLandmarks.SampleTerrainHeight(10f, z), z);
                streamer.StepFrame(pos, ValleyBuildingsCatalog.AllBuildings);
            }

            Assert.That(streamer.WorstSingleChunkMainThreadMs, Is.LessThan(ChunkStreamerSim.MaxChunkLoadBudgetMs),
                $"Chunk load {streamer.WorstSingleChunkMainThreadMs:F1} ms exceeded 150 ms budget!");
            Assert.That(streamer.WorstSingleFrameMainThreadMs, Is.LessThanOrEqualTo(ChunkStreamerSim.MaxPerFrameSliceMs + 0.01f));

            // Position at the 128 m chunk seam first, then verify 1-chunk hysteresis prevents thrash when oscillating across it.
            streamer.FlushInitialBootstrapRing(new float3(10f, 16f, 126f));
            var unloadsBeforeOscillation = streamer.TotalChunkUnloads;
            for (var step = 0; step < 20; step++)
            {
                var seamZ = (step % 2 == 0) ? 126f : 130f; // crosses 128 m boundary repeatedly
                streamer.StepFrame(new float3(10f, 16f, seamZ));
            }

            Assert.That(streamer.TotalChunkUnloads, Is.EqualTo(unloadsBeforeOscillation),
                "1-chunk unload hysteresis must prevent boundary unload/reload thrash.");

            // Verify continuous navigation path crosses multiple 128 m chunk boundaries with zero gaps.
            var nav = new ValleyNavigator();
            var cal = new WorldDecayCalendar();
            cal.EvaluateAt(day: 6);
            var highwayPath = new List<float3>();
            Assert.That(nav.TryFindPath(new float2(10f, -650f), new float2(10f, 580f), cal, WeatherState.ClearCool, highwayPath), Is.True);
            Assert.That(highwayPath.Count, Is.GreaterThan(20));
        }

        // ================================================================================
        // M4 EXIT CRITERION 5: Fixed decay calendar fires on exact days across 40 days.
        // ================================================================================

        [Test]
        public void ExitCriterion5_DecayCalendarFiresOnExactAuthoritativeDaysAcross40Days()
        {
            var calendar = new WorldDecayCalendar(gridFailureDay: 7);

            for (var day = 1; day <= 40; day++)
            {
                var baseWeather = day >= 20 ? WeatherState.ClearCold : WeatherState.Overcast;
                var temp = day >= 20 ? -9f : 7f;
                calendar.Step(86400.0, day, hourOfDay: 10f, outdoorCelsius: temp, baseWeather: baseWeather);

                if (day < 7)
                {
                    Assert.That(calendar.IsGridPowered, Is.True);
                }
                else
                {
                    Assert.That(calendar.IsGridPowered, Is.False, "Grid must fail permanently on day 6-8.");
                }

                Assert.That(calendar.IsWaterMainsActive, Is.EqualTo(day < 10));
                Assert.That(calendar.IsVehicleFuelDegraded, Is.EqualTo(day >= 12));
                Assert.That(calendar.IsTransitionPeriod, Is.EqualTo(day >= 15 && day <= 19));
                Assert.That(calendar.IsWinterSeason, Is.EqualTo(day >= 20));
                Assert.That(calendar.IsLakeFrozen, Is.EqualTo(day >= 24));
                Assert.That(calendar.IsConsolidationActive, Is.EqualTo(day >= 28));
            }

            var firedByKind = calendar.FiredEvents.ToDictionary(e => e.Kind, e => e.Day);
            Assert.That(firedByKind[WorldDecayEventKind.UnderpassFloodStarted], Is.EqualTo(3));
            Assert.That(firedByKind[WorldDecayEventKind.GridFailed], Is.InRange(6, 8));
            Assert.That(firedByKind[WorldDecayEventKind.WaterMainsFailed], Is.EqualTo(10));
            Assert.That(firedByKind[WorldDecayEventKind.SeasonTransitionStarted], Is.EqualTo(15));
            Assert.That(firedByKind[WorldDecayEventKind.WinterArrived], Is.EqualTo(20));
            Assert.That(firedByKind[WorldDecayEventKind.LakeFrozenAndFirstBlizzard], Is.EqualTo(24));
            Assert.That(firedByKind[WorldDecayEventKind.HordeConsolidationStarted], Is.EqualTo(28));
            Assert.That(calendar.HasFirstBlizzardTriggered, Is.True);
        }

        // ================================================================================
        // M4 EXIT CRITERION 6: Day 19 vs Day 21 season switch & <= 25 winter meshes.
        // ================================================================================

        [Test]
        public void ExitCriterion6_Day19AndDay21SeasonSwitchUsesAtMost25SharedWinterMeshes()
        {
            var calendar = new WorldDecayCalendar();

            calendar.EvaluateAt(day: 19, hourOfDay: 14f, outdoorCelsius: 1f, baseWeather: WeatherState.Overcast);
            Assert.That(calendar.IsWinterSeason, Is.False);
            Assert.That(calendar.SnowAmount, Is.LessThanOrEqualTo(WorldDecayCalendar.MaxTransitionSnowBlend));
            Assert.That(calendar.ActiveWinterMeshCount, Is.EqualTo(0));

            calendar.EvaluateAt(day: 21, hourOfDay: 14f, outdoorCelsius: -7f, baseWeather: WeatherState.ClearCold);
            Assert.That(calendar.IsWinterSeason, Is.True);
            Assert.That(calendar.SnowAmount, Is.EqualTo(1f).Within(1e-5f));
            Assert.That(calendar.ActiveWinterMeshCount, Is.GreaterThan(0).And.LessThanOrEqualTo(25),
                "M4 criterion 6: Winter dressing must add no more than 25 new meshes.");
        }

        // ================================================================================
        // M4 EXIT CRITERION 7: Four candidate shelters are each viable for a full run,
        // and each loses for a different systemic reason.
        // ================================================================================

        [Test]
        public void ExitCriterion7_FourCandidateSheltersAreEachViableAndEachLosesForADistinctReason()
        {
            var reports = ValleyBuildingsCatalog.EvaluateCandidateShelters();
            Assert.That(reports.Count, Is.EqualTo(4));

            var distinctLossReasons = new HashSet<ShelterFailureArchetype>();
            foreach (var r in reports)
            {
                Assert.That(r.IsViableForFullRun, Is.True, $"Candidate shelter {r.Shelter} was not viable!");
                Assert.That(distinctLossReasons.Add(r.PrimaryLossReason), Is.True,
                    $"Candidate shelter {r.Shelter} shared a duplicate failure reason {r.PrimaryLossReason}!");
            }

            Assert.That(distinctLossReasons.Count, Is.EqualTo(4));
        }

        // ================================================================================
        // M4 EXIT CRITERION 8: Restoring the Hallow Dam generator works, costs diesel,
        // and produces the continuous 40 m noise event raising district attraction.
        // ================================================================================

        [Test]
        public void ExitCriterion8_RestoringDamGeneratorBurnsDieselAndEmits40mMachineNoiseRaisingDistrictAttraction()
        {
            ValleyTopologyAndLandmarks.BuildCanonicalDistrictGraph(out var nodes, out _, out _, out var nodeDistricts);
            var calendar = new WorldDecayCalendar(gridFailureDay: 7);
            calendar.EvaluateAt(day: 14, outdoorCelsius: 3f, baseWeather: WeatherState.Overcast);

            var generator = new DamGeneratorSim();
            var noise = new NoiseBuffer();

            // Missing quarry part or wrench fails honestly.
            Assert.That(generator.TryRestore(hasQuarryGeneratorPart: false, hasWrench: true),
                Is.EqualTo(DamGeneratorActionStatus.MissingQuarryGeneratorPart));
            Assert.That(generator.TryRestore(hasQuarryGeneratorPart: true, hasWrench: false),
                Is.EqualTo(DamGeneratorActionStatus.MissingWrench));

            // Restore with quarry part + wrench + 10 L diesel and start!
            Assert.That(generator.TryRestoreFuelAndStart(
                hasQuarryGeneratorPart: true, hasWrench: true, dieselLitresToAdd: 10f,
                noiseBuffer: noise, currentGameTimeSeconds: 100d),
                Is.EqualTo(DamGeneratorActionStatus.Success));
            Assert.That(generator.DoesDamControlBuildingHavePower(calendar), Is.True);

            var damNodeIdx = -1;
            for (var i = 0; i < nodes.Length; i++)
            {
                if (nodeDistricts[i] == ValleyDistrictKind.HallowDam
                    && (damNodeIdx < 0 || math.distance(nodes[i].Centre, generator.Position) < math.distance(nodes[damNodeIdx].Centre, generator.Position)))
                {
                    damNodeIdx = i;
                }
            }

            var attractionBefore = nodes[damNodeIdx].Attraction;
            var dieselBefore = generator.DieselLitres;

            // Run 30 one-minute world ticks.
            for (var m = 1; m <= 30; m++)
            {
                generator.StepWorldTick(60.0, 100d + m * 60d, calendar, noise, nodes);
            }

            Assert.That(generator.DieselLitres, Is.LessThan(dieselBefore), "Running generator must consume diesel.");
            Assert.That(nodes[damNodeIdx].Attraction, Is.GreaterThan(attractionBefore + 10f),
                "Running generator must continuously raise Hallow Dam's district attraction.");

            var found40mMachineNoise = false;
            for (var i = 0; i < noise.Count; i++)
            {
                if (noise[i].Type == NoiseType.Machine && math.abs(noise[i].Radius - 40f) < 0.01f)
                {
                    found40mMachineNoise = true;
                    break;
                }
            }

            Assert.That(found40mMachineNoise, Is.True,
                "Running generator must emit a 40 m NoiseType.Machine event.");
        }

        [Test]
        public void PaperMap_NeverShowsPlayerDotOccupiesBothHandsAndRestrictsPencilMarkersToStandingOrLookout()
        {
            var map = new PaperMapSim();
            Assert.That(map.HasPlayerPositionDot, Is.False, "docs/05, 5.6: No player position dot.");

            map.SetHeldOpen(true);
            Assert.That(map.OccupiesBothHands, Is.True);

            // Cannot mark a distant Cross Street spot while standing in Mill Row:
            Assert.That(map.TryPlacePencilMarker(
                PaperMapGlyph.Danger, new float2(0f, 40f), new float3(-55f, 16f, -185f)), Is.False);

            // Can mark locally where standing:
            Assert.That(map.TryPlacePencilMarker(
                PaperMapGlyph.Shelter, new float2(-55f, -185f), new float3(-55f, 16f, -185f)), Is.True);

            // Can mark distant Fairground Ferris Wheel while standing in the Westridge Fire Lookout Tower cab:
            var lookout = ValleyTopologyAndLandmarks.Landmarks[(int)ValleyLandmarkKind.FireLookoutTower];
            var ferris = ValleyTopologyAndLandmarks.Landmarks[(int)ValleyLandmarkKind.FairgroundFerrisWheel];
            Assert.That(map.TryPlacePencilMarker(
                PaperMapGlyph.Danger,
                new float2(ferris.BasePosition.x, ferris.BasePosition.z),
                lookout.BasePosition,
                WeatherState.ClearCool), Is.True);
        }
    }
}
