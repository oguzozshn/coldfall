using System.Collections.Generic;
using System.IO;
using Coldfall.Agents;
using Coldfall.Editor.Art;
using Coldfall.Editor.Validation;
using Coldfall.Player;
using Coldfall.Presentation;
using Coldfall.Sim;
using Coldfall.World;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Coldfall.Editor.Setup
{
    /// <summary>
    /// Assembles the complete playable vertical-slice scene (<c>Assets/Scenes/HallowValley.unity</c>)
    /// integrating M0 through M5:
    /// <list type="bullet">
    /// <item>1.5 x 1.5 km bowl terrain mesh sampled from <see cref="ValleyTopologyAndLandmarks.SampleTerrainHeight"/> using <c>SeasonTrimLit</c> (<c>_SnowAmount</c>).</item>
    /// <item>All 7 named skyline landmarks visible across the bowl (M4 criterion 1).</item>
    /// <item>All 4 candidate long-term shelters (14 Mill Row House, Westridge Hunting Cabin, Hallow Dam Control Building, St. Jude Cross Street Church) with multi-room thermal volumes, boardable portals, flickering <c>#E08A2E</c> fires, CC0 props, and searchable containers (M4 criterion 7).</item>
    /// <item>Key district interiors (Cross Street Pharmacy, Hardware Store, Diner, Gas Station; Mill Row Vet Clinic; Eastcut Quarry Site Office) plus honest visually sealed shells (M4 criteria 2 &amp; 3).</item>
    /// <item>Hallow Dam interactive diesel generator puzzle (<see cref="DamGeneratorComponent"/>) and the sealed County Fairground with <c>#9FB08A</c> spore haze and gate EMS ambulance holding Dose #4 (exact 4 <see cref="AntifungalVialPickup"/>s in the region).</item>
    /// <item>Shared winter dressing root (&lt;= 25 unique meshes, M4 criterion 6), 40-node <see cref="HordeMetaSimHost"/>, live zombies, full first-person player rig, <see cref="ColdfallGameSession"/>, <see cref="ColdfallAudioDirector"/>, and <see cref="ColdfallDiegeticAndAccessibilityUI"/>.</item>
    /// </list>
    /// </summary>
    public static class HallowValleySceneSetup
    {
        public const string ScenesFolder = "Assets/Scenes";
        public const string ValleyScenePath = ScenesFolder + "/HallowValley.unity";
        public const string GreyboxScenePath = ScenesFolder + "/M0_Greybox.unity";
        public const string BowlTerrainMeshPath = "Assets/Art/Valley/Meshes/HallowValleyTerrainBowl.asset";

        [MenuItem("Coldfall/Setup/Build full Hallow Valley vertical slice")]
        public static void BuildFullVerticalSlice()
        {
            ColdfallMaterialLibraryBuilder.BuildAll();
            ZombieRigAndAssetBuilder.BuildAll();
            FirstPersonAndWeaponAssetBuilder.BuildAll();
            ValleyLandmarkAndWinterAssetBuilder.BuildAll();
            LicensedAssetIntegrator.IntegrateAll();
            ColdfallAuthoringValidator.EnsureDataAssets();

            // Keep M0_Greybox up to date as well.
            GreyboxSceneSetup.Build();
            BuildValleyScene();
        }

        public static void BuildValleyScene()
        {
            Directory.CreateDirectory(ScenesFolder);
            Directory.CreateDirectory("Assets/Art/Valley/Meshes");

            if (AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Valley/Landmark_HallowDamWall.prefab") == null)
            {
                ValleyLandmarkAndWinterAssetBuilder.BuildAll();
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Zombie.prefab") == null)
            {
                ZombieRigAndAssetBuilder.BuildAll();
                FirstPersonAndWeaponAssetBuilder.BuildAll();
            }

            var matGround = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_AutumnGround");
            var matAsphalt = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_WetAsphalt");
            var matSiding = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimSiding");
            var matWood = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimWood");
            var matBark = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimBark");
            var matConcrete = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimConcrete");
            var matMetal = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimMetal");
            var matRust = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimRust");
            var matPine = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_PineFoliage");
            var matOak = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_OakFoliage");
            var matIce = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_WinterGreyIce") ?? matConcrete;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = CreateDirectionalSun();
            CreateValleyBowlTerrainAndHighway(matGround, matAsphalt, matIce);
            CreateSevenSkylineLandmarks();

            var buildingsRoot = new GameObject("ValleyBuildings").transform;
            var firesRoot = new GameObject("ValleyThermalAndFires").transform;
            var containersRoot = new GameObject("ValleyContainers").transform;

            // Build the 4 Candidate Shelters + key district interiors with real thermal volumes & portals:
            BuildShelter01_MillRowHouse(buildingsRoot, firesRoot, containersRoot, matSiding, matWood, matConcrete, matMetal);
            BuildShelter02_WestridgeCabin(buildingsRoot, firesRoot, containersRoot, matWood, matBark, matConcrete, matMetal);
            var damControlRoom = BuildShelter03_HallowDamComplex(buildingsRoot, firesRoot, containersRoot, matConcrete, matMetal, matRust);
            BuildShelter04_CrossStreetChurchAndTown(buildingsRoot, firesRoot, containersRoot, matSiding, matWood, matConcrete, matMetal, matRust);
            BuildEastcutQuarryAndNarrows(buildingsRoot, containersRoot, matConcrete, matMetal, matRust, matWood);
            BuildSealedCountyFairground(buildingsRoot, containersRoot, matMetal, matRust, matWood);
            ScatterHonestSealedShellsAndForest(buildingsRoot, matWood, matBark, matConcrete, matPine, matOak, matMetal);

            // Exact 4 Regional Antifungal Doses (Cross Street Pharmacy, Hallow Dam Control Building, Mill Row Vet Clinic, Fairground Gate EMS Truck):
            CreateExactFourRegionalAntifungalVials();

            // Shared Winter Dressing Root (<= 25 unique meshes, toggled on Day 20):
            var winterRoot = BuildWinterDressingHierarchy();

            // 40-Node District Graph, Bootstrap Hosts, Session, Audio, UI, Live Zombies & Player:
            CreateFortyNodeDistrictGraph();
            CreateBootstrapAndSessionHosts(sun, winterRoot, damControlRoom);
            PopulateDistrictZombies();
            CreatePlayableFirstPersonSurvivor();

            // Default saved scene state: Day 1 autumn start (_SnowAmount = 0, winter props inactive).
            Shader.SetGlobalFloat(WorldDecayCalendar.SnowAmountShaderProperty, 0f);
            winterRoot.SetActive(false);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ValleyScenePath);
            UpdateBuildSettingsScenes();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var errors = ColdfallAuthoringValidator.ValidateAll(includeActiveScene: true);
            foreach (var err in errors)
            {
                Debug.LogError($"HallowValley authoring validation error: {err}");
            }

            Debug.Log($"Coldfall setup: built playable Hallow Valley vertical slice at {ValleyScenePath} (validation errors: {errors.Count}).");
        }

        private static Light CreateDirectionalSun()
        {
            var sunGo = new GameObject("ValleySun");
            var light = sunGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(0.92f, 0.84f, 0.72f);
            light.shadows = LightShadows.Soft;
            sunGo.transform.rotation = Quaternion.Euler(32f, 148f, 0f);
            return light;
        }

        private static void CreateValleyBowlTerrainAndHighway(Material groundMat, Material asphaltMat, Material waterMat)
        {
            var root = new GameObject("TerrainAndRoads").transform;

            var bowlMesh = BuildOrUpdateBowlTerrainMesh(gridResolution: 120);
            var terrainGo = new GameObject("HallowValley_BowlTerrain_1500m");
            terrainGo.transform.SetParent(root, false);
            terrainGo.isStatic = true;
            var mf = terrainGo.AddComponent<MeshFilter>();
            mf.sharedMesh = bowlMesh;
            var mr = terrainGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = groundMat;
            var mc = terrainGo.AddComponent<MeshCollider>();
            mc.sharedMesh = bowlMesh;

            // State Highway running N-S from The Narrows (-720 m) through Mill Row & Cross Street up toward Hallow Dam (+580 m):
            for (var seg = 0; seg < 26; seg++)
            {
                var z0 = -700f + seg * 50f;
                var zMid = z0 + 25f;
                var yMid = ValleyTopologyAndLandmarks.SampleTerrainHeight(10f, zMid) + 0.08f;
                var roadSeg = Box($"StateHighway_Seg_{seg:D2}", new Vector3(10f, yMid, zMid), new Vector3(8.5f, 0.16f, 52f), asphaltMat, root);
                roadSeg.isStatic = true;
            }

            // Cross Street E-W town avenue & Mill Row E-W residential street:
            var crossAveY = ValleyTopologyAndLandmarks.SampleTerrainHeight(0f, 40f) + 0.10f;
            Box("CrossStreet_Avenue", new Vector3(15f, crossAveY, 40f), new Vector3(240f, 0.18f, 8.2f), asphaltMat, root).isStatic = true;

            var millAveY = ValleyTopologyAndLandmarks.SampleTerrainHeight(-40f, -195f) + 0.10f;
            Box("MillRow_Street", new Vector3(-30f, millAveY, -195f), new Vector3(230f, 0.16f, 7.0f), asphaltMat, root).isStatic = true;

            // Hallow Reservoir water surface at Y = 14.0 m (covered by Winter_FrozenLakeSheet on Day 20/24):
            var reservoir = Box(
                "HallowReservoir_OpenWater",
                new Vector3(0f, ValleyTopologyAndLandmarks.ReservoirSurfaceElevationY - 0.15f, 455f),
                new Vector3(360f, 0.30f, 210f),
                waterMat,
                root);
            reservoir.isStatic = true;
        }

        private static Mesh BuildOrUpdateBowlTerrainMesh(int gridResolution)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(BowlTerrainMeshPath);
            var mesh = existing != null ? existing : new Mesh { name = "HallowValleyTerrainBowl" };
            mesh.Clear();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;

            var vertsPerSide = gridResolution + 1;
            var vertices = new Vector3[vertsPerSide * vertsPerSide];
            var uvs = new Vector2[vertices.Length];
            var tris = new int[gridResolution * gridResolution * 6];

            for (var z = 0; z < vertsPerSide; z++)
            {
                var fz = -ValleyTopologyAndLandmarks.HalfExtentMetres + (z / (float)gridResolution) * ValleyTopologyAndLandmarks.RegionExtentMetres;
                for (var x = 0; x < vertsPerSide; x++)
                {
                    var fx = -ValleyTopologyAndLandmarks.HalfExtentMetres + (x / (float)gridResolution) * ValleyTopologyAndLandmarks.RegionExtentMetres;
                    var fy = ValleyTopologyAndLandmarks.SampleTerrainHeight(fx, fz);
                    var idx = z * vertsPerSide + x;
                    vertices[idx] = new Vector3(fx, fy, fz);
                    uvs[idx] = new Vector2(fx * 0.12f, fz * 0.12f);
                }
            }

            var ti = 0;
            for (var z = 0; z < gridResolution; z++)
            {
                for (var x = 0; x < gridResolution; x++)
                {
                    var i0 = z * vertsPerSide + x;
                    var i1 = i0 + 1;
                    var i2 = i0 + vertsPerSide;
                    var i3 = i2 + 1;

                    tris[ti++] = i0;
                    tris[ti++] = i2;
                    tris[ti++] = i1;

                    tris[ti++] = i1;
                    tris[ti++] = i2;
                    tris[ti++] = i3;
                }
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, BowlTerrainMeshPath);
            }
            else
            {
                EditorUtility.SetDirty(mesh);
            }

            return mesh;
        }

        private static void CreateSevenSkylineLandmarks()
        {
            var root = new GameObject("SkylineLandmarks_Seven").transform;
            string[] prefabNames =
            {
                "Landmark_HallowDamWall",
                "Landmark_FireLookoutTower",
                "Landmark_ChurchSteeple",
                "Landmark_QuarryCrane",
                "Landmark_GrainSilo",
                "Landmark_PinewoodWaterTower",
                "Landmark_FairgroundFerrisWheel",
            };

            var specs = ValleyTopologyAndLandmarks.Landmarks;
            for (var i = 0; i < specs.Count && i < prefabNames.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/Prefabs/Valley/{prefabNames[i]}.prefab");
                if (prefab == null)
                {
                    continue;
                }

                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                inst.name = specs[i].DisplayName;
                inst.transform.position = (Vector3)specs[i].BasePosition;
                inst.isStatic = true;
            }
        }

        private static void BuildShelter01_MillRowHouse(
            Transform buildingsRoot,
            Transform firesRoot,
            Transform containersRoot,
            Material siding,
            Material wood,
            Material concrete,
            Material metal)
        {
            var pos = TerrainPos(-55f, -185f);
            var house = BuildModularEnterableShell(
                "CandidateShelter_01_MillRowHouse",
                pos,
                new Vector3(11f, 3.2f, 12f),
                siding, wood, concrete,
                buildingsRoot,
                out var mainRoom,
                out var backRoom,
                insulation: 0.72f);

            // Fireplace (#E08A2E reserved warm fire light + FireComponent) framed by stone hearth & logs:
            var hearthPos = pos + new Vector3(-3.8f, 0.05f, -2.5f);
            PlacePackProp(house.transform, "Assets/Art/Packs/Nature/campfire_stones.fbx", hearthPos, 0f, 0.32f, concrete, concrete);
            PlacePackProp(house.transform, "Assets/Art/Packs/Nature/campfire_logs.fbx", hearthPos + Vector3.up * 0.05f, 18f, 0.28f, wood, wood);
            PlacePackProp(house.transform, "Assets/Art/Packs/Furniture/kitchenStove.fbx", pos + new Vector3(-3.3f, 0.05f, -4.6f), 90f, 0.92f, metal, metal);
            CreateLitHeatSource(
                "MillRow_Fireplace",
                pos + new Vector3(-3.8f, 0.45f, -2.5f),
                HeatSourceKind.Fireplace,
                startingFuel: 14f,
                startLit: true,
                mainRoom,
                firesRoot);

            // Furniture & unglamorous containers + outdoor Rain Barrel:
            PlacePackProp(house.transform, "Assets/Art/Packs/Furniture/bedSingle.fbx", pos + new Vector3(3.2f, 0.05f, 3.5f), 0f, 0.95f, wood, siding);
            PlacePackProp(house.transform, "Assets/Art/Packs/Furniture/table.fbx", pos + new Vector3(-1.4f, 0.05f, -1.6f), 0f, 0.78f, wood, wood);
            PlacePackProp(house.transform, "Assets/Art/Packs/Furniture/chair.fbx", pos + new Vector3(-1.4f, 0.05f, -2.6f), 0f, 0.90f, wood, wood);
            PlacePackProp(house.transform, "Assets/Art/Packs/Furniture/lampRoundTable.fbx", pos + new Vector3(-1.8f, 0.83f, -1.6f), 0f, 0.42f, metal, siding);
            PlacePackProp(house.transform, "Assets/Art/Packs/Furniture/radio.fbx", pos + new Vector3(-1.0f, 0.83f, -1.5f), -25f, 0.26f, wood, metal);
            PlacePackProp(house.transform, "Assets/Art/Packs/Furniture/bookcaseClosedDoors.fbx", pos + new Vector3(-4.6f, 0.05f, -0.5f), 90f, 1.90f, wood, wood);
            PlacePackProp(house.transform, "Assets/Art/Packs/Furniture/kitchenFridge.fbx", pos + new Vector3(3.8f, 0.05f, -4.2f), 180f, 1.85f, metal, metal);
            PlacePackProp(house.transform, "Assets/Art/Packs/Furniture/cardboardBoxClosed.fbx", pos + new Vector3(-4.4f, 0.05f, -4.9f), 12f, 0.48f, wood, wood);

            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_FirstAidLocker.prefab",
                pos + new Vector3(4.1f, 1.25f, 2.0f),
                "mill_row_shelter_bathroom_cabinet", "Bathroom Medicine Cabinet", "mill_row", 2.0f, true, false, false,
                new[] { "sterile_bandage", "painkillers_bottle", "bath_towel", "sewing_kit" });

            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_Workbench.prefab",
                pos + new Vector3(-4.0f, 0.05f, 3.6f),
                "mill_row_shelter_pantry", "Pantry & Work Table", "mill_row", 3.0f, true, false, false,
                new[] { "canned_soup", "rolled_oats", "cooking_pot", "claw_hammer", "wood_plank", "box_of_nails", "dry_firewood", "pump_shotgun", "shotgun_shells", "shotgun_shells", "shotgun_shells", "shotgun_shells" });

            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_RainBarrel.prefab",
                pos + new Vector3(6.2f, 0f, -4.5f),
                "mill_row_rain_barrel", "Eave Rainwater Barrel", "mill_row", 2.0f, false, false, false,
                new[] { "water_bottle_tainted", "water_bottle_tainted" });

            // Neighbouring Mill Row houses & Veterinary Clinic (holds Dose #3):
            var vetPos = TerrainPos(38f, -155f);
            BuildModularEnterableShell(
                "MillRow_VeterinaryClinic",
                vetPos,
                new Vector3(10f, 3.2f, 11f),
                siding, wood, concrete,
                buildingsRoot,
                out _,
                out _,
                insulation: 0.70f);
            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_FirstAidLocker.prefab",
                vetPos + new Vector3(2.8f, 1.1f, 3.2f),
                "mill_row_vet_clinic_supply", "Vet Surgical Cabinet", "mill_row", 3.5f, true, false, false,
                new[] { "suture_kit", "antiseptic_bottle", "antibiotics_pack", "manual_first_aid" });
        }

        private static void BuildShelter02_WestridgeCabin(
            Transform buildingsRoot,
            Transform firesRoot,
            Transform containersRoot,
            Material wood,
            Material bark,
            Material concrete,
            Material metal)
        {
            var cabinPos = TerrainPos(-470f, 145f);
            var cabin = BuildModularEnterableShell(
                "CandidateShelter_02_WestridgeHuntingCabin",
                cabinPos,
                new Vector3(8.5f, 3.0f, 9.0f),
                wood, bark, concrete,
                buildingsRoot,
                out var stoveRoom,
                out _,
                insulation: 0.78f);

            CreateLitHeatSource(
                "WestridgeCabin_WoodStove",
                cabinPos + new Vector3(-2.2f, 0.45f, 0f),
                HeatSourceKind.WoodStove,
                startingFuel: 18f,
                startLit: true,
                stoveRoom,
                firesRoot);

            PlacePackProp(cabin.transform, "Assets/Art/Packs/Furniture/bedSingle.fbx", cabinPos + new Vector3(2.2f, 0.05f, 2.2f), 90f, 0.92f, wood, wood);
            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_Workbench.prefab",
                cabinPos + new Vector3(2.0f, 0.05f, -2.5f),
                "westridge_cabin_footlocker", "Trapper Workbench & Footlocker", "westridge_pines", 3.5f, true, false, false,
                new[] { "down_winter_parka", "fur_ushanka", "wire_snare", "rifle_cartridges", "hunting_rifle", "manual_outdoorsman", "dry_firewood" });

            // Lookout Tower map-table crate with the Orienteering Compass!
            var lookoutPos = TerrainPos(-545f, 110f);
            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_FirstAidLocker.prefab",
                lookoutPos + new Vector3(0f, 1.2f, 1.8f),
                "westridge_lookout_compass_drawer", "Lookout Osborne Map Drawer", "westridge_pines", 2.0f, false, false, false,
                new[] { "magnetic_compass", "thermos_hot_tea", "beef_jerky" });
        }

        private static ThermalVolumeComponent BuildShelter03_HallowDamComplex(
            Transform buildingsRoot,
            Transform firesRoot,
            Transform containersRoot,
            Material concrete,
            Material metal,
            Material rust)
        {
            var damPos = TerrainPos(-32f, 592f);
            BuildModularEnterableShell(
                "CandidateShelter_03_HallowDamControlBuilding",
                damPos,
                new Vector3(14f, 3.6f, 13f),
                concrete, metal, concrete,
                buildingsRoot,
                out var controlRoom,
                out _,
                insulation: 0.80f);

            CreateLitHeatSource(
                "DamControl_ElectricHeater",
                damPos + new Vector3(0f, 0.5f, 0f),
                HeatSourceKind.ElectricHeater,
                startingFuel: 0f,
                startLit: true,
                controlRoom,
                firesRoot);

            // Interactive Dam Auxiliary Diesel Generator (M4 criterion 8):
            var genPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Valley/Prop_DamGenerator.prefab");
            var genPos = (Vector3)ValleyTopologyAndLandmarks.DamGeneratorWorldPosition;
            var genGo = genPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(genPrefab, buildingsRoot)
                : Box("DamAuxiliaryGenerator", genPos, new Vector3(2.2f, 1.5f, 1.4f), rust, buildingsRoot);
            genGo.name = "HallowDam_AuxiliaryDieselGenerator";
            genGo.transform.position = genPos;
            if (!genGo.TryGetComponent<DamGeneratorComponent>(out var genComp))
            {
                genComp = genGo.AddComponent<DamGeneratorComponent>();
            }

            genComp.Configure(controlRoom);

            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_FirstAidLocker.prefab",
                damPos + new Vector3(-4.2f, 1.2f, 3.8f),
                "hallow_dam_control_locker", "Dam Control Emergency Locker", "hallow_dam", 3.0f, true, false, false,
                new[] { "heavy_cable", "electrical_tape", "leather_work_gloves", "pocket_flashlight", "canned_corned_beef" });

            return controlRoom;
        }

        private static void BuildShelter04_CrossStreetChurchAndTown(
            Transform buildingsRoot,
            Transform firesRoot,
            Transform containersRoot,
            Material siding,
            Material wood,
            Material concrete,
            Material metal,
            Material rust)
        {
            // Candidate Shelter #4: St. Jude Church (huge 780 m^3 volume next to Landmark_ChurchSteeple):
            var churchPos = TerrainPos(-25f, 52f);
            var church = BuildModularEnterableShell(
                "CandidateShelter_04_CrossStreetChurchNave",
                churchPos,
                new Vector3(15f, 5.8f, 18f),
                siding, wood, concrete,
                buildingsRoot,
                out var naveRoom,
                out _,
                insulation: 0.48f);

            CreateLitHeatSource(
                "Church_VestryWoodStove",
                churchPos + new Vector3(4.5f, 0.45f, 5.5f),
                HeatSourceKind.WoodStove,
                startingFuel: 10f,
                startLit: false,
                naveRoom,
                firesRoot);

            // Stacked oak pews barricading the narthex from the inside (docs/05, 5.8):
            PlacePackProp(church.transform, "Assets/Art/Packs/Furniture/chair.fbx", churchPos + new Vector3(-1.2f, 0.05f, -7.2f), 25f, 0.9f, wood, wood);
            PlacePackProp(church.transform, "Assets/Art/Packs/Furniture/chair.fbx", churchPos + new Vector3(0.9f, 0.05f, -7.1f), -40f, 0.9f, wood, wood);

            // Cross Street Pharmacy (holds Dose #1), Hardware Store, and Bluebird Diner:
            var pharmPos = TerrainPos(24f, 52f);
            BuildModularEnterableShell("CrossStreet_RexallPharmacy", pharmPos, new Vector3(11f, 3.4f, 12f), concrete, metal, concrete, buildingsRoot, out _, out _, 0.64f);
            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_FirstAidLocker.prefab",
                pharmPos + new Vector3(3.0f, 1.2f, 3.4f),
                "cross_street_pharmacy_narcotics_cabinet", "Controlled-Substances Steel Cabinet", "cross_street", 5.5f, true, false, false,
                new[] { "antibiotics_pack", "sterile_bandage", "antiseptic_bottle", "rehydration_salts", "water_purification_tabs" });

            var hwPos = TerrainPos(32f, 22f);
            BuildModularEnterableShell("CrossStreet_HardwareStore", hwPos, new Vector3(12f, 3.5f, 13f), siding, wood, concrete, buildingsRoot, out _, out _, 0.60f);
            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_Workbench.prefab",
                hwPos + new Vector3(0f, 0.05f, 3.2f),
                "cross_street_hardware_workbench", "Hardware Store Pegboard & Bench", "cross_street", 4.0f, true, false, false,
                new[] { "handsaw", "pipe_wrench", "duct_tape", "box_of_nails", "yellow_rain_shell", "hiking_pack", "manual_carpentry" });

            var dinerPos = TerrainPos(-28f, 18f);
            BuildModularEnterableShell("CrossStreet_BluebirdDiner", dinerPos, new Vector3(11f, 3.3f, 12f), siding, metal, concrete, buildingsRoot, out _, out _, 0.58f);
            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_Workbench.prefab",
                dinerPos + new Vector3(-2.5f, 0.05f, 2.5f),
                "cross_street_diner_kitchen", "Diner Prep Table & Walk-In Fridge", "cross_street", 3.5f, true, true, false,
                new[] { "canned_chili", "dry_lentils", "potato", "print_diner_recipe_card", "kitchen_knife", "can_opener" });

            // Parked rural vehicles on Cross Street:
            PlacePackProp(buildingsRoot, "Assets/Art/Packs/Vehicles/truck.fbx", TerrainPos(10f, 28f), 14f, 1.95f, rust, metal, addCollider: true);
            PlacePackProp(buildingsRoot, "Assets/Art/Packs/Vehicles/ambulance.fbx", TerrainPos(-6f, 42f), -32f, 2.20f, metal, rust, addCollider: true);
        }

        private static void BuildEastcutQuarryAndNarrows(
            Transform buildingsRoot,
            Transform containersRoot,
            Material concrete,
            Material metal,
            Material rust,
            Material wood)
        {
            // Eastcut Quarry Site Office (holds quarry_generator_part + diesel + service binder):
            var quarryPos = TerrainPos(455f, 88f);
            BuildModularEnterableShell("EastcutQuarry_SiteOffice", quarryPos, new Vector3(11f, 3.2f, 10f), metal, rust, concrete, buildingsRoot, out _, out _, 0.60f);
            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_Workbench.prefab",
                quarryPos + new Vector3(2.2f, 0.05f, 2.0f),
                "eastcut_quarry_site_office_locker", "Quarry Engineering Parts Cage", "eastcut_quarry", 4.5f, true, false, false,
                new[] { "quarry_generator_part", "diesel_jerrycan", "pipe_wrench", "print_generator_binder", "sledgehammer", "hard_hat" });

            // The Narrows Lakeshore Boat House (holds Ice Auger & fishing tackle) + Failed Bridge Roadblock:
            var boatPos = TerrainPos(-95f, 315f);
            BuildModularEnterableShell("TheNarrows_ReservoirBoathouse", boatPos, new Vector3(9.5f, 3.2f, 11f), wood, wood, concrete, buildingsRoot, out _, out _, 0.55f);
            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_Workbench.prefab",
                boatPos + new Vector3(0f, 0.05f, 2.4f),
                "narrows_boathouse_tackle_chest", "Boathouse Tackle & Auger Chest", "the_narrows", 3.5f, true, false, false,
                new[] { "ice_auger", "fishing_tackle", "duffel_bag", "leather_boots_wool_socks" });

            var roadblockPos = TerrainPos(14f, -530f);
            PlacePackProp(buildingsRoot, "Assets/Art/Packs/Vehicles/ambulance.fbx", roadblockPos + new Vector3(-3.2f, 0f, 0f), 64f, 2.20f, metal, rust, addCollider: true);
            PlacePackProp(buildingsRoot, "Assets/Art/Packs/Vehicles/truck.fbx", roadblockPos + new Vector3(3.4f, 0f, 4.5f), -52f, 1.95f, rust, metal, addCollider: true);
        }

        private static void BuildSealedCountyFairground(
            Transform buildingsRoot,
            Transform containersRoot,
            Material metal,
            Material rust,
            Material wood)
        {
            var fgRoot = new GameObject("CountyFairground_SealedSporeZone").transform;
            fgRoot.SetParent(buildingsRoot, false);

            var fgSpec = ValleyTopologyAndLandmarks.Districts[(int)ValleyDistrictKind.CountyFairground];
            var cx = fgSpec.CentreXZ.x;
            var cz = fgSpec.CentreXZ.y;
            var hx = fgSpec.SizeXZ.x * 0.5f;
            var hz = fgSpec.SizeXZ.y * 0.5f;

            // Continuous perimeter fence & locked steel gate sealing the fairground interior (docs/05, 5.2):
            Box("FairgroundFence_West", TerrainPos(cx - hx, cz) + Vector3.up * 1.3f, new Vector3(0.35f, 2.6f, fgSpec.SizeXZ.y), metal, fgRoot).isStatic = true;
            Box("FairgroundFence_East", TerrainPos(cx + hx, cz) + Vector3.up * 1.3f, new Vector3(0.35f, 2.6f, fgSpec.SizeXZ.y), metal, fgRoot).isStatic = true;
            Box("FairgroundFence_North", TerrainPos(cx, cz + hz) + Vector3.up * 1.3f, new Vector3(fgSpec.SizeXZ.x, 2.6f, 0.35f), metal, fgRoot).isStatic = true;
            Box("FairgroundFence_South", TerrainPos(cx, cz - hz) + Vector3.up * 1.3f, new Vector3(fgSpec.SizeXZ.x, 2.6f, 0.35f), metal, fgRoot).isStatic = true;

            // Spore bloom haze (#9FB08A reserved sage spore cloud) rising behind the fence:
            var hazePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Valley/FairgroundSporeHaze.prefab");
            if (hazePrefab != null)
            {
                var haze = (GameObject)PrefabUtility.InstantiatePrefab(hazePrefab, fgRoot);
                haze.transform.position = TerrainPos(cx - 25f, cz) + Vector3.up * 3.5f;
            }

            // EMS Ambulance parked OUTSIDE the western gate (holds Antifungal Dose #4 + medical loot):
            var emsPos = (Vector3)ValleyTopologyAndLandmarks.FairgroundGateEmsTruckPosition;
            PlacePackProp(fgRoot, "Assets/Art/Packs/Vehicles/ambulance.fbx", emsPos, -18f, 2.35f, metal, rust, addCollider: true);
            PlaceWorldContainer(
                containersRoot, "Assets/Art/Prefabs/Valley/Prop_FirstAidLocker.prefab",
                emsPos + new Vector3(-2.65f, 0.05f, -1.0f),
                "county_fairground_gate_ems_truck", "Fairground Gate EMS Rear Cabinet", "county_fairground", 4.5f, false, false, false,
                new[] { "sterile_bandage", "antiseptic_bottle", "suture_kit", "print_clinic_leaflet" });
        }

        private static void ScatterHonestSealedShellsAndForest(
            Transform buildingsRoot,
            Material wood,
            Material bark,
            Material concrete,
            Material pineMat,
            Material oakMat,
            Material metal)
        {
            var shellsRoot = new GameObject("SealedBuildingShells").transform;
            shellsRoot.SetParent(buildingsRoot, false);
            var shellPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Valley/Prop_SealedBuildingShell.prefab");
            // Licensed CC0 town houses (Quaternius, re-materialled) replace the box shell where available.
            var townPrefabs = new List<GameObject>();
            foreach (var townPath in LicensedAssetIntegrator.TownBuildingPrefabPaths())
            {
                var tp = AssetDatabase.LoadAssetAtPath<GameObject>(townPath);
                if (tp != null) townPrefabs.Add(tp);
            }

            var shells = ValleyBuildingsCatalog.SealedShells;
            for (var i = 0; i < Mathf.Min(28, shells.Count); i++)
            {
                var s = shells[i];
                if (shellPrefab == null)
                {
                    break;
                }

                var pos = TerrainPos(s.WorldPosition.x, s.WorldPosition.z);
                // Keep roads clear.
                if (Mathf.Abs(pos.x - 10f) < 12f)
                {
                    pos.x += 22f;
                    pos.y = ValleyTopologyAndLandmarks.SampleTerrainHeight(pos.x, pos.z);
                }

                var chosen = townPrefabs.Count > 0 ? townPrefabs[(i * 5 + 3) % townPrefabs.Count] : shellPrefab;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(chosen, shellsRoot);
                go.name = s.Id;
                go.transform.position = pos;
                go.transform.rotation = Quaternion.Euler(0f, (i % 4) * 90f, 0f);
                go.isStatic = true;
            }

            // Town-side & ridge trees (CC0 Nature Kit, re-materialled to SeasonTrimLit):
            var forestRoot = new GameObject("ValleyForestAndStreetProps").transform;
            forestRoot.SetParent(buildingsRoot, false);

            var townTreeSpots = new[]
            {
                new float2(-66f, -172f), new float2(-42f, -198f), new float2(-24f, -174f),
                new float2(-18f, -120f), new float2(24f, -135f),  new float2(-38f, -45f),
                new float2(28f, -35f),   new float2(-46f, 32f),   new float2(-14f, 82f),
                new float2(46f, 68f),    new float2(175f, 34f),   new float2(186f, 58f),
                new float2(-455f, 132f), new float2(-484f, 156f), new float2(-522f, 118f),
                // Denser Pacific Northwest backdrop directly visible outside Mill Row's shelter doorway:
                new float2(-68f, -206f), new float2(-58f, -212f), new float2(-46f, -218f),
                new float2(-76f, -218f), new float2(-35f, -214f), new float2(-84f, -198f),
                new float2(-74f, -190f), new float2(-32f, -196f), new float2(-24f, -208f),
                new float2(-62f, -228f), new float2(-48f, -234f), new float2(-36f, -228f),
            };
            for (var tt = 0; tt < townTreeSpots.Length; tt++)
            {
                var p = townTreeSpots[tt];
                var pine = tt % 2 == 0;
                PlacePackProp(
                    forestRoot,
                    pine
                        ? (tt % 4 == 0 ? "Assets/Art/Packs/Nature/tree_pineTallA_detailed.fbx" : "Assets/Art/Packs/Nature/tree_pineRoundA.fbx")
                        : (tt % 4 == 1 ? "Assets/Art/Packs/Nature/tree_oak_fall.fbx" : "Assets/Art/Packs/Nature/tree_detailed_fall.fbx"),
                    TerrainPos(p.x, p.y),
                    (tt * 67f) % 360f,
                    pine ? 9.5f : 7.8f,
                    bark,
                    pine ? pineMat : oakMat);
            }

            // Ground clutter kept clear of roads/walkways (firewood stacks, crates, weathered fences, debris):
            PlacePackProp(forestRoot, "Assets/Art/Packs/Nature/log_stack.fbx", TerrainPos(-61.5f, -189f), 90f, 0.95f, bark, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Nature/log_stack.fbx", TerrainPos(-47.5f, -183f), 0f, 0.85f, bark, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Nature/rock_largeA.fbx", TerrainPos(-66f, -184f), 32f, 1.1f, concrete, concrete);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Nature/rock_largeC.fbx", TerrainPos(-18f, 6f), 115f, 0.95f, concrete, concrete);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Nature/fence_planks.fbx", TerrainPos(-49.5f, -191.5f), 0f, 1.2f, wood, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Nature/fence_planks.fbx", TerrainPos(-60.5f, -191.5f), 0f, 1.2f, wood, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Nature/fence_planksDouble.fbx", TerrainPos(-44f, -191.5f), 0f, 1.2f, wood, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Street/debrisWood.fbx", TerrainPos(-50f, -196f), 28f, 0.45f, wood, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Street/debrisWood.fbx", TerrainPos(2f, 22f), -42f, 0.5f, wood, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Street/ironFence.fbx", TerrainPos(-16f, 44f), 0f, 1.4f, metal, metal);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Street/ironFenceDamaged.fbx", TerrainPos(-11f, 44f), 6f, 1.4f, metal, metal);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Furniture/cardboardBoxClosed.fbx", TerrainPos(19f, 44f), 18f, 0.55f, wood, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Furniture/cardboardBoxOpen.fbx", TerrainPos(20.2f, 44.3f), -30f, 0.48f, wood, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Nature/stump_old.fbx", TerrainPos(-63f, -181f), 45f, 0.65f, bark, wood);
            PlacePackProp(forestRoot, "Assets/Art/Packs/Street/lanternGlass.fbx", TerrainPos(-53.2f, -191.4f), 0f, 0.36f, metal, metal);

            for (var t = 0; t < 240; t++)
            {
                var angle = t * 2.39996f;
                var radius = 62f + (t * 2.65f);
                var tx = Mathf.Cos(angle) * radius;
                var tz = Mathf.Sin(angle) * radius;
                if (Mathf.Abs(tx) > 700f || Mathf.Abs(tz) > 700f)
                {
                    continue;
                }

                if (Mathf.Abs(tx - 10f) < 16f || ValleyTopologyAndLandmarks.IsOnHallowReservoir(new float2(tx, tz)))
                {
                    continue;
                }

                var isPine = tx < -120f || tz > 180f || (t % 2 == 0);
                var fbx = isPine
                    ? (t % 4 == 0 ? "Assets/Art/Packs/Nature/tree_pineTallA_detailed.fbx" : "Assets/Art/Packs/Nature/tree_pineRoundA.fbx")
                    : (t % 4 == 1 ? "Assets/Art/Packs/Nature/tree_oak_fall.fbx" : "Assets/Art/Packs/Nature/tree_detailed_fall.fbx");
                var foliage = isPine ? pineMat : oakMat;
                var h = isPine ? 8.5f + (t % 4) * 1.4f : 7.2f + (t % 3) * 1.2f;
                PlacePackProp(forestRoot, fbx, TerrainPos(tx, tz), (t * 47f) % 360f, h, bark, foliage);
            }

            // Streetlights along Cross Street & Mill Row:
            for (var l = -3; l <= 3; l++)
            {
                PlacePackProp(forestRoot, "Assets/Art/Packs/Street/lightpostSingle.fbx", TerrainPos(15.2f, l * 38f), 0f, 4.6f, metal, metal);
            }
        }

        private static GameObject BuildModularEnterableShell(
            string name,
            Vector3 origin,
            Vector3 size,
            Material wallMat,
            Material trimMat,
            Material floorMat,
            Transform parent,
            out ThermalVolumeComponent frontRoom,
            out ThermalVolumeComponent rearRoom,
            float insulation)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = origin;

            var hx = size.x * 0.5f;
            var hz = size.z * 0.5f;
            var h = size.y;

            Box("Floor", origin + new Vector3(0f, 0.08f, 0f), new Vector3(size.x, 0.16f, size.z), floorMat, root.transform).isStatic = true;
            Box("CeilingRoof", origin + new Vector3(0f, h + 0.12f, 0f), new Vector3(size.x + 0.6f, 0.24f, size.z + 0.6f), trimMat, root.transform).isStatic = true;
            AddPitchedRoofAndTrims(root.transform, origin, size, wallMat);

            // West wall (solid) & East wall (back window opening for Rule 1 second entry):
            Box("Wall_West", origin + new Vector3(-hx, h * 0.5f, 0f), new Vector3(0.24f, h, size.z), wallMat, root.transform).isStatic = true;
            Box("Wall_East_Lower", origin + new Vector3(hx, 0.45f, 0f), new Vector3(0.24f, 0.9f, size.z), wallMat, root.transform).isStatic = true;
            Box("Wall_East_NorthPier", origin + new Vector3(hx, h * 0.5f, hz * 0.55f), new Vector3(0.24f, h, size.z * 0.45f), wallMat, root.transform).isStatic = true;
            Box("Wall_East_SouthPier", origin + new Vector3(hx, h * 0.5f, -hz * 0.55f), new Vector3(0.24f, h, size.z * 0.45f), wallMat, root.transform).isStatic = true;

            // North wall (solid dead-end back wall) & South wall (front doorway opening):
            Box("Wall_North", origin + new Vector3(0f, h * 0.5f, hz), new Vector3(size.x, h, 0.24f), wallMat, root.transform).isStatic = true;
            Box("Wall_South_Left", origin + new Vector3(-hx * 0.58f, h * 0.5f, -hz), new Vector3(size.x * 0.42f, h, 0.24f), wallMat, root.transform).isStatic = true;
            Box("Wall_South_Right", origin + new Vector3(hx * 0.58f, h * 0.5f, -hz), new Vector3(size.x * 0.42f, h, 0.24f), wallMat, root.transform).isStatic = true;

            // Interior chokepoint partition wall with 1.15 m single-zombie doorway (Rule 2):
            Box("Chokepoint_Left", origin + new Vector3(-hx * 0.58f, h * 0.5f, 0.8f), new Vector3(size.x * 0.42f, h, 0.20f), trimMat, root.transform).isStatic = true;
            Box("Chokepoint_Right", origin + new Vector3(hx * 0.58f, h * 0.5f, 0.8f), new Vector3(size.x * 0.42f, h, 0.20f), trimMat, root.transform).isStatic = true;

            // Two ThermalVolumeComponents + three ThermalPortalComponents (front door, back window with barricade view, interior chokepoint):
            frontRoom = CreateThermalRoom($"{name}_FrontVolume", origin + new Vector3(0f, h * 0.5f, -hz * 0.45f), new Vector3(size.x - 0.3f, h, size.z * 0.52f), insulation, root.transform);
            rearRoom = CreateThermalRoom($"{name}_RearVolume", origin + new Vector3(0f, h * 0.5f, hz * 0.48f), new Vector3(size.x - 0.3f, h, size.z * 0.46f), insulation, root.transform);

            var frontPortal = CreateThermalPortal($"{name}_Portal_FrontDoor", origin + new Vector3(0f, 1.1f, -hz), frontRoom, null, PortalState.Closed, 2.0f, root.transform, addBarricadeView: true);
            CreateHingedDoorLeaf($"{name}_HingedFrontDoor", origin + new Vector3(-hx * 0.16f, 0f, -hz), hx * 0.32f, 2.18f, trimMat, frontPortal, root.transform);
            CreateThermalPortal($"{name}_Portal_EastWindow", origin + new Vector3(hx, 1.35f, 0f), frontRoom, null, PortalState.Boarded, 1.3f, root.transform, addBarricadeView: true);
            CreateThermalPortal($"{name}_Portal_Chokepoint", origin + new Vector3(0f, 1.1f, 0.8f), frontRoom, rearRoom, PortalState.Open, 2.0f, root.transform, addBarricadeView: false);

            return root;
        }

        private static Mesh _unitGableMesh;

        /// <summary>
        /// Pitched slate roof with gable ends, door/window headers and painted trim posts so every
        /// enterable shell reads as a house silhouette (docs/07, 7.1 silhouette-first rule).
        /// </summary>
        private static void AddPitchedRoofAndTrims(Transform parent, Vector3 origin, Vector3 size, Material wallMat)
        {
            var roofMat = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_Roof") ?? wallMat;
            var trimMat = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_PaintedTrim") ?? wallMat;
            var hx = size.x * 0.5f;
            var hz = size.z * 0.5f;
            var h = size.y;

            _unitGableMesh ??= LoadOrBuildUnitGableMesh();
            var ridgeAlongX = size.x >= size.z;
            var span = ridgeAlongX ? size.z : size.x;
            var length = ridgeAlongX ? size.x : size.z;
            var roofGo = new GameObject("PitchedRoof");
            roofGo.transform.SetParent(parent, false);
            roofGo.transform.position = origin + new Vector3(0f, h + 0.24f, 0f);
            roofGo.transform.rotation = ridgeAlongX ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;
            roofGo.transform.localScale = new Vector3(span + 0.9f, Mathf.Clamp(span * 0.36f, 1.4f, 4.2f), length + 0.9f);
            roofGo.AddComponent<MeshFilter>().sharedMesh = _unitGableMesh;
            roofGo.AddComponent<MeshRenderer>().sharedMaterials = new[] { roofMat, wallMat };
            roofGo.isStatic = true;

            // Door header (front opening becomes a 2.2 m doorway) and painted posts.
            var doorHalf = hx * 0.16f;
            Box("DoorHeader", origin + new Vector3(0f, (h + 2.2f) * 0.5f, -hz), new Vector3(doorHalf * 2f + 0.1f, h - 2.2f, 0.24f), wallMat, parent).isStatic = true;
            Box("DoorPost_L", origin + new Vector3(-doorHalf, 1.1f, -hz - 0.06f), new Vector3(0.12f, 2.2f, 0.12f), trimMat, parent).isStatic = true;
            Box("DoorPost_R", origin + new Vector3(doorHalf, 1.1f, -hz - 0.06f), new Vector3(0.12f, 2.2f, 0.12f), trimMat, parent).isStatic = true;
            Box("DoorLintel", origin + new Vector3(0f, 2.26f, -hz - 0.06f), new Vector3(doorHalf * 2f + 0.24f, 0.12f, 0.12f), trimMat, parent).isStatic = true;

            // East window header + frame + recessed dark glass pane (opening 0.9 - 2.1 m).
            var winHalf = hz * 0.1f;
            var glassMat = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_WindowGlass") ?? trimMat;
            Box("WindowHeader", origin + new Vector3(hx, (h + 2.1f) * 0.5f, 0f), new Vector3(0.24f, h - 2.1f, winHalf * 2f + 0.1f), wallMat, parent).isStatic = true;
            Box("WindowSill", origin + new Vector3(hx + 0.06f, 0.92f, 0f), new Vector3(0.14f, 0.08f, winHalf * 2f + 0.24f), trimMat, parent).isStatic = true;
            Box("WindowFrameTop", origin + new Vector3(hx + 0.06f, 2.12f, 0f), new Vector3(0.12f, 0.1f, winHalf * 2f + 0.2f), trimMat, parent).isStatic = true;
            var glassPane = Box("WindowGlassPane", origin + new Vector3(hx, 1.52f, 0f), new Vector3(0.04f, 1.12f, winHalf * 1.9f), glassMat, parent);
            if (glassPane.TryGetComponent<Collider>(out var glassCol)) UnityEngine.Object.DestroyImmediate(glassCol);
            glassPane.isStatic = true;

            // Corner boards.
            foreach (var c in new[] { new Vector2(-hx, -hz), new Vector2(hx, -hz), new Vector2(-hx, hz), new Vector2(hx, hz) })
            {
                Box("CornerBoard", origin + new Vector3(c.x, h * 0.5f, c.y), new Vector3(0.3f, h, 0.3f), trimMat, parent).isStatic = true;
            }
        }

        private static Mesh LoadOrBuildUnitGableMesh()
        {
            const string path = "Assets/Art/Valley/Meshes/UnitGableRoof.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                return existing;
            }

            // Ridge along Z, eaves at x = +-0.5, y in [0, 1]. Submesh 0: two slopes, submesh 1: gable ends.
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var uv = new List<Vector2>();
            var slopes = new List<int>();
            var gables = new List<int>();

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, List<int> tris)
            {
                var normal = Vector3.Cross(b - a, d - a).normalized;
                var i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (var k = 0; k < 4; k++) n.Add(normal);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
                tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            void Tri(Vector3 a, Vector3 b, Vector3 c, List<int> tris)
            {
                var normal = Vector3.Cross(b - a, c - a).normalized;
                var i = v.Count;
                v.Add(a); v.Add(b); v.Add(c);
                for (var k = 0; k < 3; k++) n.Add(normal);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0.5f, 1)); uv.Add(new Vector2(1, 0));
                tris.AddRange(new[] { i, i + 1, i + 2 });
            }

            var eL0 = new Vector3(-0.5f, 0f, -0.5f); var eL1 = new Vector3(-0.5f, 0f, 0.5f);
            var eR0 = new Vector3(0.5f, 0f, -0.5f); var eR1 = new Vector3(0.5f, 0f, 0.5f);
            var r0 = new Vector3(0f, 1f, -0.5f); var r1 = new Vector3(0f, 1f, 0.5f);
            // Clockwise front faces (Unity): normal = cross(b - a, c - a).
            Quad(eL1, r1, r0, eL0, slopes);  // west slope
            Quad(eR0, r0, r1, eR1, slopes);  // east slope
            Tri(eL0, r0, eR0, gables);       // south gable
            Tri(eR1, r1, eL1, gables);       // north gable
            // Soffit underside so the eave reads from below.
            Quad(eL0, eR0, eR1, eL1, gables);

            var mesh = new Mesh { name = "UnitGableRoof" };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetUVs(0, uv);
            var colors = new Color[v.Count];
            for (var i = 0; i < colors.Length; i++) colors[i] = Color.white;
            mesh.colors = colors;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(slopes, 0);
            mesh.SetTriangles(gables, 1);
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static void CreateHingedDoorLeaf(
            string name,
            Vector3 hingeWorldPos,
            float width,
            float height,
            Material doorMat,
            ThermalPortalComponent portal,
            Transform parent)
        {
            var pivotGo = new GameObject(name);
            pivotGo.transform.SetParent(parent, false);
            pivotGo.transform.position = hingeWorldPos;

            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.name = "DoorLeaf";
            leaf.transform.SetParent(pivotGo.transform, false);
            leaf.transform.localPosition = new Vector3(width * 0.5f, height * 0.5f, 0f);
            leaf.transform.localScale = new Vector3(Mathf.Max(0.95f, width), height, 0.08f);
            leaf.GetComponent<MeshRenderer>().sharedMaterial = doorMat;

            var knob = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            knob.name = "DoorKnob";
            if (knob.TryGetComponent<Collider>(out var kCol)) UnityEngine.Object.DestroyImmediate(kCol);
            knob.transform.SetParent(pivotGo.transform, false);
            knob.transform.localPosition = new Vector3(Mathf.Max(0.8f, width - 0.14f), 1.02f, -0.07f);
            knob.transform.localScale = Vector3.one * 0.09f;
            var metalMat = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimMetal") ?? doorMat;
            knob.GetComponent<MeshRenderer>().sharedMaterial = metalMat;

            var door = pivotGo.AddComponent<InteractableDoor>();
            door.Configure(pivotGo.transform, portal, angle: 95f, open: false);
        }

        private static ThermalVolumeComponent CreateThermalRoom(
            string name, Vector3 centre, Vector3 size, float insulation, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = size;

            var vol = go.AddComponent<ThermalVolumeComponent>();
            // Pad vertical extent downward so feet resting on floor/terrain (y + 0.15 m) are always enclosed.
            vol.Configure(new Vector3(size.x, size.y + 1.0f, size.z), insulation, 0f, 0f, 15f);
            var so = new SerializedObject(vol);
            SetPropFloat(so, "insulation", insulation);
            SetPropFloat(so, "startCelsius", 15f);
            so.ApplyModifiedPropertiesWithoutUndo();
            return vol;
        }

        private static ThermalPortalComponent CreateThermalPortal(
            string name,
            Vector3 pos,
            ThermalVolumeComponent volA,
            ThermalVolumeComponent volB,
            PortalState initialState,
            float areaSqM,
            Transform parent,
            bool addBarricadeView)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var bc = go.AddComponent<BoxCollider>();
            bc.isTrigger = true;
            bc.size = new Vector3(1.2f, 2.1f, 0.5f);

            var portal = go.AddComponent<ThermalPortalComponent>();
            var so = new SerializedObject(portal);
            var pVolA = so.FindProperty("volumeA");
            var pVolB = so.FindProperty("volumeB");
            var pState = so.FindProperty("state");
            var pArea = so.FindProperty("areaSquareMetres");
            if (pVolA != null) pVolA.objectReferenceValue = volA;
            if (pVolB != null) pVolB.objectReferenceValue = volB;
            if (pState != null) pState.enumValueIndex = (int)initialState;
            if (pArea != null) pArea.floatValue = areaSqM;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (addBarricadeView)
            {
                var view = go.AddComponent<PortalBarricadeView>();
                var plankPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/BarricadePlank.prefab");
                if (plankPrefab != null)
                {
                    var vso = new SerializedObject(view);
                    var pp = vso.FindProperty("plankPrefab");
                    if (pp != null)
                    {
                        pp.objectReferenceValue = plankPrefab;
                        vso.ApplyModifiedPropertiesWithoutUndo();
                    }
                }
            }

            return portal;
        }

        private static FireComponent CreateLitHeatSource(
            string name,
            Vector3 pos,
            HeatSourceKind kind,
            float startingFuel,
            bool startLit,
            ThermalVolumeComponent room,
            Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.95f, 0.95f, 0.95f);

            var fire = go.AddComponent<FireComponent>();
            var so = new SerializedObject(fire);
            var pKind = so.FindProperty("kind");
            var pFuel = so.FindProperty("startingFuel");
            var pLit = so.FindProperty("startLit");
            var pRoom = so.FindProperty("room");
            if (pKind != null) pKind.enumValueIndex = (int)kind;
            if (pFuel != null) pFuel.floatValue = startingFuel;
            if (pLit != null) pLit.boolValue = startLit;
            if (pRoom != null) pRoom.objectReferenceValue = room;
            so.ApplyModifiedPropertiesWithoutUndo();

            if (kind != HeatSourceKind.ElectricHeater)
            {
                var vfxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Effects/WarmFireVFX.prefab");
                if (vfxPrefab != null)
                {
                    var vfx = (GameObject)PrefabUtility.InstantiatePrefab(vfxPrefab, go.transform);
                    // Seat embers & flame emitter directly on the hearth logs (fire host sits at y + 0.45 m).
                    vfx.transform.localPosition = new Vector3(0f, -0.34f, 0f);
                }

                // Reserved #E08A2E warm human fire point light (docs/07, 7.3 & 7.7).
                var lightGo = new GameObject("WarmFirePointLight");
                lightGo.transform.SetParent(go.transform, false);
                lightGo.transform.localPosition = new Vector3(0f, 0.75f, 0.15f);
                var pt = lightGo.AddComponent<Light>();
                pt.type = LightType.Point;
                pt.color = new Color(ColdfallPalette.WarmHumanAccent.x, ColdfallPalette.WarmHumanAccent.y, ColdfallPalette.WarmHumanAccent.z, 1f);
                pt.range = 12.5f;
                pt.intensity = startLit ? 2.8f : 0f;
                pt.shadows = LightShadows.Soft;
                lightGo.AddComponent<FireLightFlicker>();
            }

            return fire;
        }

        private static void CreateExactFourRegionalAntifungalVials()
        {
            var root = new GameObject("RegionalAntifungalSupply_ExactFour").transform;
            var vialPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/AntifungalVial.prefab");

            var sites = new (AntifungalDoseLocation loc, Vector3 pos)[]
            {
                (AntifungalDoseLocation.CrossStreetPharmacyCabinet, TerrainPos(24f, 52f) + new Vector3(2.8f, 1.15f, 3.1f)),
                (AntifungalDoseLocation.HallowDamFirstAidLocker,    TerrainPos(-32f, 592f) + new Vector3(-3.9f, 1.15f, 3.5f)),
                (AntifungalDoseLocation.MillRowVetClinicColdStore,  TerrainPos(38f, -155f) + new Vector3(2.5f, 1.10f, 2.9f)),
                (AntifungalDoseLocation.FairgroundGateEmsTruck,     (Vector3)ValleyTopologyAndLandmarks.FairgroundGateEmsTruckPosition + new Vector3(-1.1f, 0.95f, 0.2f)),
            };

            for (var i = 0; i < sites.Length; i++)
            {
                var go = vialPrefab != null
                    ? (GameObject)PrefabUtility.InstantiatePrefab(vialPrefab, root)
                    : new GameObject($"AntifungalVial_{i + 1}");
                go.name = $"AntifungalVial_{sites[i].loc}";
                go.transform.SetParent(root, true);
                go.transform.position = sites[i].pos;

                if (!go.TryGetComponent<BoxCollider>(out var col))
                {
                    col = go.AddComponent<BoxCollider>();
                    col.size = new Vector3(0.25f, 0.25f, 0.25f);
                }

                if (!go.TryGetComponent<AntifungalVialPickup>(out var pickup))
                {
                    pickup = go.AddComponent<AntifungalVialPickup>();
                }

                var so = new SerializedObject(pickup);
                var pOrigin = so.FindProperty("origin");
                if (pOrigin != null)
                {
                    pOrigin.enumValueIndex = (int)sites[i].loc;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        private static GameObject BuildWinterDressingHierarchy()
        {
            var root = new GameObject("WinterDressing_Day20_SharedMeshes");

            var pWallDrift = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Winter/Winter_WallSnowDrift.prefab");
            var pCornerDrift = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Winter/Winter_CornerSnowDrift.prefab");
            var pIcicles = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Winter/Winter_EaveIcicles.prefab");
            var pLakeIce = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Winter/Winter_FrozenLakeSheet.prefab");
            var pSnowTarp = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Winter/Winter_SnowLoadedTarp.prefab");
            var pBranches = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Winter/Winter_BareBranchCluster.prefab");

            // Frozen Hallow Reservoir ice sheet at Y = 14.05 m:
            if (pLakeIce != null)
            {
                var lake = (GameObject)PrefabUtility.InstantiatePrefab(pLakeIce, root.transform);
                lake.name = "HallowReservoir_FrozenIceSheet";
                lake.transform.position = new Vector3(0f, ValleyTopologyAndLandmarks.ReservoirSurfaceElevationY + 0.05f, 455f);
                lake.transform.localScale = new Vector3(6.5f, 1f, 3.8f);
            }

            // Place shared drifts, eave icicles, snow-loaded tarps & bare branches at all 5 key verification sites!
            var keySites = new[]
            {
                TerrainPos(-55f, -185f), // 1. Mill Row Shelter House
                TerrainPos(0f, 42f),     // 2. Cross Street & Church/Pharmacy
                TerrainPos(-28f, 592f),  // 3. Hallow Dam Control Building
                TerrainPos(-470f, 145f), // 4. Westridge Hunting Cabin
                (Vector3)ValleyTopologyAndLandmarks.FairgroundGateEmsTruckPosition, // 5. Fairground Gate
            };

            for (var i = 0; i < keySites.Length; i++)
            {
                var s = keySites[i];
                SpawnWinterInstance(pWallDrift, root.transform, s + new Vector3(0f, 0.02f, -6.2f), 0f);
                SpawnWinterInstance(pCornerDrift, root.transform, s + new Vector3(5.4f, 0.02f, -5.4f), 35f);
                SpawnWinterInstance(pIcicles, root.transform, s + new Vector3(0f, 3.05f, -6.0f), 0f);
                SpawnWinterInstance(pSnowTarp, root.transform, s + new Vector3(-6.4f, 0.02f, 1.5f), 18f);
                SpawnWinterInstance(pBranches, root.transform, s + new Vector3(8.5f, 0.02f, 4.0f), i * 55f);
            }

            return root;
        }

        private static void SpawnWinterInstance(GameObject prefab, Transform parent, Vector3 pos, float yaw)
        {
            if (prefab == null)
            {
                return;
            }

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            inst.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        }

        private static void CreateFortyNodeDistrictGraph()
        {
            var graphRoot = new GameObject("ValleyDistrictGraph_40Nodes");
            var host = graphRoot.AddComponent<HordeMetaSimHost>();

            ValleyTopologyAndLandmarks.BuildCanonicalDistrictGraph(
                out var nodes, out _, out var anchors, out var districts);

            for (var i = 0; i < nodes.Length; i++)
            {
                var nGo = new GameObject($"DistrictNode_{i:D2}_{districts[i]}");
                nGo.transform.SetParent(graphRoot.transform, false);
                nGo.transform.position = (Vector3)nodes[i].Centre;

                var comp = nGo.AddComponent<DistrictNodeComponent>();
                var so = new SerializedObject(comp);
                SetPropFloat(so, "radiusMetres", nodes[i].RadiusMetres);
                SetPropInt(so, "initialPopulation", nodes[i].Population);
                SetPropFloat(so, "altitudeOffsetCelsius", nodes[i].AltitudeOffsetCelsius);
                var pSink = so.FindProperty("isConsolidationSink");
                if (pSink != null) pSink.boolValue = nodes[i].IsConsolidationSink != 0;
                so.ApplyModifiedPropertiesWithoutUndo();

                if (anchors[i] != null)
                {
                    for (var a = 0; a < anchors[i].Length; a++)
                    {
                        var anchorGo = new GameObject($"SpawnAnchor_{a}");
                        anchorGo.transform.SetParent(nGo.transform, true);
                        anchorGo.transform.position = (Vector3)anchors[i][a];
                    }
                }
            }

            EditorUtility.SetDirty(host);
        }

        private static void CreateBootstrapAndSessionHosts(
            Light sun,
            GameObject winterRoot,
            ThermalVolumeComponent damControlRoom)
        {
            var bootstrap = new GameObject("BootstrapServices");
            bootstrap.AddComponent<SimClockHost>();
            bootstrap.AddComponent<WeatherHost>();
            bootstrap.AddComponent<ThermalWorld>();
            bootstrap.AddComponent<NoiseWorld>();
            bootstrap.AddComponent<WeatherAtmospherePresenter>();

            var session = bootstrap.AddComponent<ColdfallGameSession>();
            session.ConfigureSceneBindings(winterRoot, sun);

            bootstrap.AddComponent<ColdfallAudioDirector>();
            bootstrap.AddComponent<ColdfallDiegeticAndAccessibilityUI>();
        }

        private static void PopulateDistrictZombies()
        {
            var root = new GameObject("InitialLiveZombies").transform;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Zombie.prefab");
            if (prefab == null)
            {
                return;
            }

            // Includes 1 walker audible outside the Mill Row spawn shelter (docs/02, 2.6) + town & dam patrols:
            var placements = new (Vector3 pos, ZombieVariantKind kind, string cloth)[]
            {
                (TerrainPos(-41f, -176f), ZombieVariantKind.Walker,  "Casual"),  // Audible outside spawn shelter!
                (TerrainPos(-18f, -192f), ZombieVariantKind.Walker,  "Work"),
                (TerrainPos(8f, 44f),     ZombieVariantKind.Walker,  "Casual"),
                (TerrainPos(20f, 38f),    ZombieVariantKind.Fresh,   "Uniform"),
                (TerrainPos(-12f, 26f),   ZombieVariantKind.Crawler, "Outdoor"),
                (TerrainPos(208f, 46f),   ZombieVariantKind.Bloated, "Uniform"), // Outside Fairground spore gate!
                (TerrainPos(-18f, 578f),  ZombieVariantKind.Walker,  "Work"),    // Hallow Dam approach
                (TerrainPos(448f, 76f),   ZombieVariantKind.Walker,  "Work"),    // Eastcut Quarry yard
            };

            for (var i = 0; i < placements.Length; i++)
            {
                var z = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                z.name = $"Zombie_{i:D2}_{placements[i].kind}";
                z.transform.position = placements[i].pos + Vector3.up * 0.05f;
                z.transform.rotation = Quaternion.Euler(0f, (i * 73f) % 360f, 0f);

                if (z.TryGetComponent<ZombieAgent>(out var agent))
                {
                    agent.Configure(placements[i].kind, (uint)(101 + i), turnedDays: placements[i].kind == ZombieVariantKind.Fresh ? 0.5f : 16f);
                }
            }
        }

        private static void CreatePlayableFirstPersonSurvivor()
        {
            // First-frame storytelling: spawn inside the warm Mill Row front room facing the lit fireplace.
            var spawnPos = TerrainPos(-54.6f, -187.8f) + Vector3.up * 0.15f;
            var body = new GameObject("Player");
            body.transform.SetPositionAndRotation(spawnPos, Quaternion.Euler(0f, -86f, 0f));

            var controller = body.AddComponent<CharacterController>();
            controller.radius = 0.3f;
            controller.height = 1.8f;
            controller.center = Vector3.up * 0.9f;

            var rig = new GameObject("PlayerCameraRig");
            rig.transform.position = spawnPos + new Vector3(0f, 1.66f, 0f);

            var cameraGo = new GameObject("PlayerCamera");
            cameraGo.transform.SetParent(rig.transform, worldPositionStays: false);
            var cam = cameraGo.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 1800f;
            cameraGo.tag = "MainCamera";
            cameraGo.AddComponent<AudioListener>();

            var fps = body.AddComponent<FirstPersonController>();
            var serialized = new SerializedObject(fps);
            serialized.FindProperty("cameraRig").objectReferenceValue = rig.transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            var weaponPaths = new[]
            {
                "Assets/Art/Prefabs/Items/Weapon_Crowbar.prefab",
                "Assets/Art/Prefabs/Items/Weapon_Hatchet.prefab",
                "Assets/Art/Prefabs/Items/Weapon_KitchenKnife.prefab",
                "Assets/Art/Prefabs/Items/Weapon_Shotgun.prefab",
            };
            var slotTransforms = new Transform[weaponPaths.Length];
            for (var w = 0; w < weaponPaths.Length; w++)
            {
                var wp = AssetDatabase.LoadAssetAtPath<GameObject>(weaponPaths[w]);
                var wGo = wp != null
                    ? (GameObject)PrefabUtility.InstantiatePrefab(wp, rig.transform)
                    : new GameObject($"WeaponSlot_{w}");
                wGo.name = $"WeaponSlot_{w}";
                wGo.transform.SetParent(rig.transform, worldPositionStays: false);
                wGo.transform.localPosition = new Vector3(0.28f, -0.26f, 0.42f);
                wGo.transform.localRotation = Quaternion.Euler(12f, -16f, 6f);
                wGo.SetActive(w == 0);
                slotTransforms[w] = wGo.transform;
            }

            var weapon = slotTransforms[0].gameObject;

            body.AddComponent<SurvivalCharacter>();
            body.AddComponent<ConditionCardView>();
            var combatComp = body.AddComponent<PlayerCombatAndInteraction>();
            combatComp.Configure(cameraGo.transform);

            rig.AddComponent<ConditionScreenEffects>();
            rig.AddComponent<BreathAndLensEffects>();

            var armPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/FirstPersonArm.prefab");
            var hand = armPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(armPrefab, rig.transform)
                : new GameObject("FirstPersonArm");
            hand.name = "FirstPersonHand";
            hand.transform.SetParent(rig.transform, worldPositionStays: false);
            hand.transform.localPosition = new Vector3(0.28f, -0.42f, 0.35f);
            hand.transform.localRotation = Quaternion.Euler(10f, -12f, 0f);

            var bandagePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/FirstPersonBandage.prefab");
            var bandage = bandagePrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(bandagePrefab, hand.transform)
                : new GameObject("Bandage");
            bandage.name = "Bandage";
            bandage.transform.SetParent(hand.transform, worldPositionStays: false);
            bandage.transform.localPosition = Vector3.zero;
            bandage.SetActive(false);

            body.AddComponent<HandsView>().Configure(
                hand.transform, hand.GetComponentInChildren<MeshRenderer>(), bandage);

            var melee = body.AddComponent<MeleeSwing>();
            var meleeSerialized = new SerializedObject(melee);
            meleeSerialized.FindProperty("weapon").objectReferenceValue = weapon.transform;
            meleeSerialized.FindProperty("controller").objectReferenceValue = fps;
            meleeSerialized.ApplyModifiedPropertiesWithoutUndo();

            body.AddComponent<WeaponSwitcher>().Configure(slotTransforms, melee, combatComp);
        }

        private static void PlaceWorldContainer(
            Transform parent,
            string prefabPath,
            Vector3 worldPos,
            string id,
            string displayName,
            string districtId,
            float searchSeconds,
            bool isIndoors,
            bool isFridge,
            bool isFreezer,
            string[] itemIds)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            var go = prefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent)
                : new GameObject(id);
            go.name = $"Container_{id}";
            go.transform.SetParent(parent, true);
            go.transform.position = worldPos;

            if (!go.TryGetComponent<BoxCollider>(out var col))
            {
                col = go.AddComponent<BoxCollider>();
                col.size = new Vector3(1.1f, 1.0f, 0.8f);
            }

            if (!go.TryGetComponent<WorldContainerComponent>(out var wc))
            {
                wc = go.AddComponent<WorldContainerComponent>();
            }

            wc.Configure(id, displayName, districtId, searchSeconds, isIndoors, isFridge, isFreezer, itemIds);
        }

        private static void PlacePackProp(
            Transform parent,
            string assetPath,
            Vector3 worldPos,
            float yawDegrees,
            float targetHeightMetres,
            Material primaryMat,
            Material secondaryMat,
            bool addCollider = false)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (model == null)
            {
                return;
            }

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(model, parent);
            inst.transform.SetPositionAndRotation(worldPos, Quaternion.Euler(0f, yawDegrees, 0f));

            var renderers = inst.GetComponentsInChildren<Renderer>();
            if (renderers.Length > 0)
            {
                var bounds = renderers[0].bounds;
                for (var i = 1; i < renderers.Length; i++)
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }

                if (bounds.size.y > 0.001f && targetHeightMetres > 0.01f)
                {
                    var scale = targetHeightMetres / bounds.size.y;
                    inst.transform.localScale *= scale;
                }

                // Re-encapsulate and snap bottom to worldPos.y!
                bounds = renderers[0].bounds;
                for (var i = 1; i < renderers.Length; i++)
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }

                var lift = worldPos.y - bounds.min.y;
                inst.transform.position += new Vector3(0f, lift, 0f);

                for (var i = 0; i < renderers.Length; i++)
                {
                    var mats = renderers[i].sharedMaterials;
                    for (var m = 0; m < mats.Length; m++)
                    {
                        mats[m] = (m % 2 == 0 || secondaryMat == null) ? primaryMat : secondaryMat;
                    }

                    renderers[i].sharedMaterials = mats;
                }

                if (addCollider && !inst.TryGetComponent<BoxCollider>(out _))
                {
                    var col = inst.AddComponent<BoxCollider>();
                    var localCenter = inst.transform.InverseTransformPoint(bounds.center);
                    var lossy = inst.transform.lossyScale;
                    col.center = localCenter;
                    col.size = new Vector3(
                        bounds.size.x / Mathf.Max(0.01f, Mathf.Abs(lossy.x)),
                        bounds.size.y / Mathf.Max(0.01f, Mathf.Abs(lossy.y)),
                        bounds.size.z / Mathf.Max(0.01f, Mathf.Abs(lossy.z)));
                }
            }

            inst.isStatic = true;
        }

        private static Vector3 TerrainPos(float x, float z) =>
            new Vector3(x, ValleyTopologyAndLandmarks.SampleTerrainHeight(x, z), z);

        private static GameObject Box(string name, Vector3 pos, Vector3 size, Material mat, Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = size;
            if (mat != null && go.TryGetComponent<MeshRenderer>(out var mr))
            {
                mr.sharedMaterial = mat;
            }

            return go;
        }

        private static void SetPropFloat(SerializedObject so, string propName, float val)
        {
            var p = so.FindProperty(propName);
            if (p != null) p.floatValue = val;
        }

        private static void SetPropInt(SerializedObject so, string propName, int val)
        {
            var p = so.FindProperty(propName);
            if (p != null) p.intValue = val;
        }

        private static void UpdateBuildSettingsScenes()
        {
            var list = new List<EditorBuildSettingsScene>();
            if (File.Exists(ValleyScenePath))
            {
                list.Add(new EditorBuildSettingsScene(ValleyScenePath, true));
            }

            if (File.Exists(GreyboxScenePath))
            {
                list.Add(new EditorBuildSettingsScene(GreyboxScenePath, true));
            }

            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
