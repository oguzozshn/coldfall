using System;
using System.Diagnostics;
using System.IO;
using Coldfall.Data;
using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Coldfall.Tests
{
    /// <summary>
    /// End-to-end verification of the remaining M2 roadmap exit criteria (3, 7 authoring data,
    /// and 8 performance/zero-allocation) plus the visual laws and asset budgets of
    /// docs/07-art-direction.md.
    /// </summary>
    [TestFixture]
    public sealed class M2ExitCriteriaAndVisualAssetTests
    {
        // --- M2 Exit Criterion 3: 20 recorded encounters across 1, 2 and 3 zombies ---------

        [Test]
        public void OneInADoorwayIsSurvivableTwoInOpenIsUsuallyFatalThreeInOpenIsAlwaysFatalAcrossTwentyEncounters()
        {
            var doorwaySurvived = 0;
            var twoOpenFatal = 0;
            var threeOpenFatal = 0;

            for (var trial = 1u; trial <= 20u; trial++)
            {
                var seed = trial * 1009u + 17u;

                var oneDoorway = CombatEncounterSimulator.RunEncounter(zombieCount: 1, inDoorway: true, seed);
                if (oneDoorway.SurvivedUnbitten)
                {
                    doorwaySurvived++;
                }

                var twoOpen = CombatEncounterSimulator.RunEncounter(zombieCount: 2, inDoorway: false, seed);
                if (twoOpen.WasFatalOrBitten)
                {
                    twoOpenFatal++;
                }

                var threeOpen = CombatEncounterSimulator.RunEncounter(zombieCount: 3, inDoorway: false, seed);
                if (threeOpen.WasFatalOrBitten)
                {
                    threeOpenFatal++;
                }
            }

            Assert.That(doorwaySurvived, Is.GreaterThanOrEqualTo(18),
                $"M2 criterion 3: one zombie in a doorway must be reliably survivable (survived {doorwaySurvived}/20)");
            Assert.That(twoOpenFatal, Is.GreaterThanOrEqualTo(12),
                $"M2 criterion 3: two zombies in an open room must usually be fatal (fatal {twoOpenFatal}/20)");
            Assert.That(threeOpenFatal, Is.EqualTo(20),
                $"M2 criterion 3: three zombies in an open room must always be fatal (fatal {threeOpenFatal}/20)");
        }

        // --- M2 Exit Criterion 8 & docs/09, 9.8: 120 live agents < 2 ms and 0 bytes GC -----

        [Test]
        public void OneHundredAndTwentyLiveAgentsHoldFrameBudgetAndAllocateZeroSteadyStateBytes()
        {
            const int agentCount = HordeMetaSim.MaxLiveAgents;
            using var batch = new ZombieBatchSimulator(agentCount, maxWalls: 64, maxEvents: 64);

            var walls = new OccluderBox[16];
            for (var w = 0; w < walls.Length; w++)
            {
                walls[w] = OccluderBox.FromCentreAndSize(new float3(w * 6f - 45f, 1.4f, 5f), new float3(0.3f, 2.8f, 5f));
            }

            batch.SetWalls(walls);

            var brains = new ZombieBrain[agentCount];
            var positions = new float3[agentCount];
            for (var i = 0; i < agentCount; i++)
            {
                // Spread across all three LOD rings (0-20 m, 20-45 m, 45-85 m).
                var ringRadius = 6f + (i / (float)agentCount) * 78f;
                var angle = i * 0.52f;
                positions[i] = new float3(math.cos(angle) * ringRadius, 0f, math.sin(angle) * ringRadius);
                brains[i] = new ZombieBrain(positions[i], ZombieVariantTable.PickFromRoll((i % 100) / 100f), (uint)(i + 500));
            }

            var noise = new NoiseBuffer(64);
            noise.Emit(new float3(2f, 0f, 3f), NoiseRadius.Run, NoiseType.Footstep, 10d);
            noise.Emit(new float3(-14f, 0f, 8f), NoiseRadius.BreakWindow, NoiseType.Breaking, 10.2d);

            // Warm up Burst compilation and JIT caches before measuring steady state.
            for (var warm = 0; warm < 8; warm++)
            {
                batch.StepCohortFrame(
                    brains, positions, agentCount, float3.zero, 0.016, 10.5d + warm * 0.016d,
                    ambientCelsius: 5f, WeatherState.Overcast, noise);
            }

            const int measuredFrames = 60;
            var allocBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();

            for (var frame = 0; frame < measuredFrames; frame++)
            {
                batch.StepCohortFrame(
                    brains, positions, agentCount, float3.zero, 0.016, 11.0d + frame * 0.016d,
                    ambientCelsius: 5f, WeatherState.Overcast, noise);
            }

            sw.Stop();
            var allocDelta = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
            var meanFrameMilliseconds = sw.Elapsed.TotalMilliseconds / measuredFrames;

            Assert.That(allocDelta, Is.EqualTo(0L),
                "docs/09, 9.8: steady-state agent and perception loop must allocate 0 bytes on the managed heap");
            Assert.That(meanFrameMilliseconds, Is.LessThan(2.0),
                $"M2 criterion 8 & docs/09, 9.8: 120 live agents must stay under the 2.0 ms hard limit (measured {meanFrameMilliseconds:F3} ms)");
        }

        // --- Docs/09, 9.6: Authored ScriptableObject definitions and 4-dose check ----------

        [Test]
        public void AuthoredDataAssetsExistAndProtectTheFourDoseEconomy()
        {
            var balance = AssetDatabase.LoadAssetAtPath<BalanceProfile>("Assets/Data/BalanceProfile.asset");
            Assert.That(balance, Is.Not.Null, "Assets/Data/BalanceProfile.asset must exist");
            Assert.That(balance.regionAntifungalDoseCount, Is.EqualTo(4));
            Assert.That(balance.freezingThresholdCelsius, Is.EqualTo(-15f));
            Assert.That(balance.normalBreakOutWindowSeconds, Is.EqualTo(0.9f).Within(1e-4f));
            Assert.That(balance.stiffenedBreakOutWindowSeconds, Is.EqualTo(2.2f).Within(1e-4f));

            var guids = AssetDatabase.FindAssets("t:ZombieVariantDefinition", new[] { "Assets/Data" });
            Assert.That(guids.Length, Is.EqualTo(4), "all four variant definitions must be authored");

            var shareSum = 0f;
            foreach (var guid in guids)
            {
                var def = AssetDatabase.LoadAssetAtPath<ZombieVariantDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                Assert.That(def, Is.Not.Null);
                shareSum += def.populationShare;
            }

            Assert.That(shareSum, Is.EqualTo(1f).Within(0.01f));
        }

        // --- Docs/07: Visual laws, custom shaders, zombie rig/blendshapes/clothes & props --

        [Test]
        public void PaletteLuminanceClampAndFogTableObeyVisualLaws()
        {
            var tooDark = ColdfallPalette.ClampAlbedoLuminance(new float3(0.01f, 0.02f, 0.01f));
            var tooBright = ColdfallPalette.ClampAlbedoLuminance(new float3(0.98f, 0.99f, 0.97f));

            Assert.That(ColdfallPalette.Luminance(tooDark),
                Is.InRange(ColdfallPalette.MinAlbedoLuminance - 0.005f, ColdfallPalette.MaxAlbedoLuminance + 0.005f));
            Assert.That(ColdfallPalette.Luminance(tooBright),
                Is.InRange(ColdfallPalette.MinAlbedoLuminance - 0.005f, ColdfallPalette.MaxAlbedoLuminance + 0.005f));

            Assert.That(ColdfallPalette.FogDensityFor(WeatherState.Blizzard), Is.EqualTo(0.140f).Within(1e-4f));
            Assert.That(ColdfallPalette.FogDensityFor(WeatherState.RiverFog), Is.EqualTo(0.080f).Within(1e-4f));
            Assert.That(ColdfallPalette.FogDensityFor(WeatherState.ClearCool), Is.EqualTo(0.004f).Within(1e-4f));
        }

        [Test]
        public void CustomShadersTrimSheetsZombieRigBlendshapesClothingWeaponsAndCC0PacksAreValid()
        {
            // 1. CREDITS.md (7.12 Rule 1).
            var creditsPath = Path.Combine(Directory.GetParent(Application.dataPath)!.FullName, "CREDITS.md");
            Assert.That(File.Exists(creditsPath), Is.True, "CREDITS.md must document CC0 asset attribution");

            // 2. Custom URP shaders compile cleanly with zero HLSL errors.
            var trimShader = Shader.Find("Coldfall/SeasonTrimLit");
            var zombieShader = Shader.Find("Coldfall/ZombieFungalLit");
            Assert.That(trimShader, Is.Not.Null, "Coldfall/SeasonTrimLit shader missing");
            Assert.That(zombieShader, Is.Not.Null, "Coldfall/ZombieFungalLit shader missing");
            Assert.That(ShaderUtil.ShaderHasError(trimShader), Is.False, "SeasonTrimLit has shader errors");
            Assert.That(ShaderUtil.ShaderHasError(zombieShader), Is.False, "ZombieFungalLit has shader errors");

            // 3. Master trim sheets exist.
            Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/trim_wood.png"), Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/trim_metal.png"), Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/trim_concrete.png"), Is.Not.Null);

            // 4. Zombie rig, 15 bones, < 12,000 triangle budget, 2 blendshapes, 4 clothing sets, 3 locomotion sets.
            var zombieMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art/Characters/Zombie/ZombieBaseMesh.asset");
            Assert.That(zombieMesh, Is.Not.Null);
            Assert.That(zombieMesh.triangles.Length / 3, Is.LessThanOrEqualTo(12_000), "docs/07, 7.7 zombie triangle budget");
            Assert.That(zombieMesh.bindposes.Length, Is.EqualTo(15), "15-bone articulated skeleton");
            Assert.That(zombieMesh.blendShapeCount, Is.EqualTo(2), "docs/07, 7.9: BloatedSwelling and CorpseSlump");
            Assert.That(zombieMesh.GetBlendShapeName(0), Is.EqualTo("BloatedSwelling"));
            Assert.That(zombieMesh.GetBlendShapeName(1), Is.EqualTo("CorpseSlump"));

            foreach (var cloth in new[] { "ZombieCloth_Work", "ZombieCloth_Casual", "ZombieCloth_Outdoor", "ZombieCloth_Uniform" })
            {
                Assert.That(
                    AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Art/Characters/Zombie/{cloth}.asset"),
                    Is.Not.Null,
                    cloth);
            }

            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Zombie.prefab"), Is.Not.Null);
            Assert.That(AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                "Assets/Art/Characters/Zombie/Animations/ZombieAnimator.controller"), Is.Not.Null);

            // 5. Fungal readability parameters (docs/07, 7.9).
            var freshBrain = new ZombieBrain(float3.zero, ZombieVariantKind.Fresh, seed: 12u, daysSinceTurned: 0.5f);
            var bloatedBrain = new ZombieBrain(float3.zero, ZombieVariantKind.Bloated, seed: 19u, daysSinceTurned: 20f);
            var freshVis = ZombieVisualParameters.Evaluate(freshBrain);
            var bloatedVis = ZombieVisualParameters.Evaluate(bloatedBrain);

            Assert.That(freshVis.FungalGrowth, Is.LessThan(0.20f), "Fresh zombies have minimal fungal crust");
            Assert.That(bloatedVis.FungalGrowth, Is.GreaterThan(0.80f));
            Assert.That(bloatedVis.SwellingBlendWeight, Is.EqualTo(100f));
            Assert.That(freshVis.ProportionScale, Is.InRange(0.94f, 1.06f));

            // 6. First-person arms, held weapons, vials, planks and CC0 world packs.
            foreach (var item in new[]
            {
                "FirstPersonArm", "FirstPersonBandage", "Weapon_Crowbar", "Weapon_FireAxe",
                "Weapon_Hatchet", "Weapon_BaseballBat", "Weapon_KitchenKnife", "Weapon_Sledgehammer",
                "Weapon_Pitchfork", "Weapon_Spear", "Weapon_Shotgun", "AntifungalVial", "BarricadePlank",
            })
            {
                Assert.That(
                    AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/Prefabs/Items/{item}.prefab"),
                    Is.Not.Null,
                    item);
            }

            var packModelGuids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Art/Packs" });
            Assert.That(packModelGuids.Length, Is.GreaterThanOrEqualTo(30), "curated CC0 world models imported");

            foreach (var guid in packModelGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                Assert.That(path.ToLowerInvariant(), Does.Not.Contain("zombie"),
                    "7.12 Rule 5: no character or creature meshes may be imported from packs");
            }
        }
        [Test]
        public void CorpseLedgerAdvancesFungalGrowthEmitsScentAndCollapsesOldestPastFortyCap()
        {
            var ledger = new DistrictCorpseLedger();
            for (var i = 0; i < 48; i++)
            {
                ledger.RecordDeath(new float3(i * 0.5f, 0f, 0f), isIndoors: true, initialFungalGrowth: 0.12f);
            }

            Assert.That(ledger.Corpses.Count, Is.EqualTo(48));
            Assert.That(ledger.DynamicCount, Is.EqualTo(DistrictCorpseLedger.DynamicCap),
                "docs/04, 4.10: beyond 40 corpses in a district, the oldest collapse to static meshes");
            Assert.That(ledger.Corpses[0].CollapsedToStaticMesh, Is.True, "oldest collapsed first");
            Assert.That(ledger.Corpses[47].CollapsedToStaticMesh, Is.False, "newest stays dynamic");
            Assert.That(ledger.EmitsSporeHaze, Is.True);

            using var scent = new ScentGrid(15, 15);
            ledger.StepHours(96f, scent); // 4 days later

            Assert.That(ledger.Corpses[0].CurrentFungalGrowth, Is.GreaterThan(0.60f),
                "docs/04, 4.10: fungal growth advances on corpses over days");
            Assert.That(scent.TotalMass(), Is.GreaterThan(0f), "indoor corpse pile becomes a scent source");

            var node = new DistrictNode { CorpseCount = 48 };
            var burned = ledger.BurnPileAt(float3.zero, radiusMetres: 4f, ref node);
            Assert.That(burned, Is.GreaterThan(0));
            Assert.That(node.Attraction, Is.EqualTo(DistrictCorpseLedger.BurnPileAttraction),
                "burning a corpse pile raises district attraction via a visible smoke plume");
        }
    }
}
