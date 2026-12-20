using System.Collections.Generic;
using System.IO;
using Coldfall.Agents;
using Coldfall.Editor.Art;
using Coldfall.Editor.Validation;
using Coldfall.Player;
using Coldfall.Presentation;
using Coldfall.Sim;
using Coldfall.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Coldfall.Editor.Setup
{
    /// <summary>
    /// Builds all authored visual/data assets and constructs the playable rural valley testbed
    /// scene (<c>Assets/Scenes/M0_Greybox.unity</c>).
    /// <para>
    /// Combines the architectural layout rules of docs/05, 5.4 (two entries of different cost,
    /// interior chokepoint, dead end, basement) with re-materialled CC0 props/trees/vehicles
    /// (docs/07, 7.12), the three master trim sheets, the reserved <c>#E08A2E</c> flickering fire
    /// lights, the rigged/animated <c>Zombie.prefab</c> across all four M2 variants, sculpted
    /// first-person arms and crowbar, boardable window planks, district meta-sim nodes, and the
    /// four fixed antifungal vials.
    /// </para>
    /// </summary>
    public static class GreyboxSceneSetup
    {
        private const string ScenesFolder = "Assets/Scenes";
        private const string ScenePath = ScenesFolder + "/M0_Greybox.unity";

        [MenuItem("Coldfall/Setup/Build all M2 assets and scene")]
        public static void BuildAllAssetsAndScene()
        {
            ColdfallMaterialLibraryBuilder.BuildAll();
            ZombieRigAndAssetBuilder.BuildAll();
            FirstPersonAndWeaponAssetBuilder.BuildAll();
            ColdfallAuthoringValidator.EnsureDataAssets();
            Build();
        }

        [MenuItem("Coldfall/Setup/Build M0 greybox scene")]
        public static void Build()
        {
            Directory.CreateDirectory(ScenesFolder);

            if (ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimWood") == null)
            {
                ColdfallMaterialLibraryBuilder.BuildAll();
                ZombieRigAndAssetBuilder.BuildAll();
                FirstPersonAndWeaponAssetBuilder.BuildAll();
                ColdfallAuthoringValidator.EnsureDataAssets();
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

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = CreateSun();
            CreateGroundAndRoad(matGround, matAsphalt);
            CreateStaircase(matWood);
            CreateVaultFenceAndYardProps(matWood, matMetal, matRust, matBark, matConcrete, matPine, matOak);
            CreateHouse(matSiding, matWood, matConcrete, matMetal);
            CreateBasement(matConcrete, matWood);
            CreateMeleeTargets(matBark);
            CreateBootstrapHosts(sun);
            CreateDistrictGraph();
            CreateThermalVolumesAndFires(matWood, matConcrete);
            CreateFourAntifungalVials(matMetal);
            CreateZombies();
            CreatePlayer();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            var validationErrors = ColdfallAuthoringValidator.ValidateAll(includeActiveScene: true);
            if (validationErrors.Count > 0)
            {
                foreach (var err in validationErrors)
                {
                    Debug.LogError($"Scene validation warning: {err}");
                }
            }

            Debug.Log($"Coldfall setup: built visual M2 scene and assets at {ScenePath}");
        }

        private static Light CreateSun()
        {
            var sun = new GameObject("Sun");
            var light = sun.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.color = new Color(0.86f, 0.88f, 0.92f);
            light.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(38f, 150f, 0f);
            return light;
        }

        private static void CreateGroundAndRoad(Material groundMat, Material asphaltMat)
        {
            var ground = Box("Ground", new Vector3(0f, -0.5f, 0f), new Vector3(120f, 1f, 120f), groundMat);
            ground.isStatic = true;

            var road = Box("CrossStreet_Asphalt", new Vector3(0f, 0.01f, 16f), new Vector3(110f, 0.04f, 7.5f), asphaltMat);
            road.isStatic = true;
        }

        private static void CreateStaircase(Material material)
        {
            var root = new GameObject("Staircase");
            root.transform.position = new Vector3(-10f, 0f, 6f);

            const int steps = 8;
            const float rise = 0.25f;
            const float run = 0.32f;

            for (var i = 0; i < steps; i++)
            {
                var height = rise * (i + 1);
                var step = Box(
                    $"Step_{i:00}",
                    root.transform.position + new Vector3(0f, height * 0.5f, i * run),
                    new Vector3(2.4f, height, run),
                    material);
                step.transform.SetParent(root.transform, worldPositionStays: true);
                step.isStatic = true;
            }

            var landing = Box(
                "Landing",
                root.transform.position + new Vector3(0f, rise * steps + 0.1f, steps * run + 1.5f),
                new Vector3(2.4f, 0.2f, 3f),
                material);
            landing.transform.SetParent(root.transform, worldPositionStays: true);
            landing.isStatic = true;
        }

        private static void CreateVaultFenceAndYardProps(
            Material wood, Material metal, Material rust, Material bark, Material rockMat, Material pineMat, Material oakMat)
        {
            var root = new GameObject("EnvironmentAndProps");

            var fence = Box("VaultFence", new Vector3(6f, 0.5f, 4f), new Vector3(6f, 1f, 0.22f), wood);
            fence.transform.SetParent(root.transform, true);
            fence.isStatic = true;

            var tooHigh = Box("WallTooHighToVault", new Vector3(6f, 0.9f, 9f), new Vector3(6f, 1.8f, 0.25f), wood);
            tooHigh.transform.SetParent(root.transform, true);
            tooHigh.isStatic = true;

            // Dress fence lines with imported CC0 wooden & iron fences (exact real-world metre heights).
            PlacePackModel(root.transform, "Assets/Art/Packs/Nature/fence_planksDouble.fbx",
                new Vector3(-7.2f, 0f, -16f), Quaternion.identity, targetHeightMetres: 1.15f, wood, wood);
            PlacePackModel(root.transform, "Assets/Art/Packs/Street/ironFence.fbx",
                new Vector3(20f, 0f, 11.5f), Quaternion.identity, targetHeightMetres: 1.75f, metal, metal);
            PlacePackModel(root.transform, "Assets/Art/Packs/Street/ironFenceDamaged.fbx",
                new Vector3(23.5f, 0f, 11.5f), Quaternion.identity, targetHeightMetres: 1.65f, metal, metal);
            PlacePackModel(root.transform, "Assets/Art/Packs/Street/lightpostSingle.fbx",
                new Vector3(-8f, 0f, 12.2f), Quaternion.identity, targetHeightMetres: 4.5f, metal, metal);
            PlacePackModel(root.transform, "Assets/Art/Packs/Street/lightpostSingle.fbx",
                new Vector3(14f, 0f, 12.2f), Quaternion.identity, targetHeightMetres: 4.5f, metal, metal);

            // Rural pickup truck & fairground-gate EMS ambulance (CC0 Car Kit, re-materialled).
            PlacePackModel(root.transform, "Assets/Art/Packs/Vehicles/truck.fbx",
                new Vector3(-12f, 0.03f, 14.8f), Quaternion.Euler(0f, 82f, 0f), targetHeightMetres: 1.95f, rust, metal, addBoxCollider: true);
            PlacePackModel(root.transform, "Assets/Art/Packs/Vehicles/ambulance.fbx",
                new Vector3(22f, 0.03f, 15.2f), Quaternion.Euler(0f, -74f, 0f), targetHeightMetres: 2.45f, metal, rust, addBoxCollider: true);

            // Firewood pile & chopping stump outside the shelter.
            PlacePackModel(root.transform, "Assets/Art/Packs/Nature/log_stack.fbx",
                new Vector3(-5.8f, 0f, -12f), Quaternion.Euler(0f, 90f, 0f), targetHeightMetres: 0.85f, bark, wood);
            PlacePackModel(root.transform, "Assets/Art/Packs/Nature/stump_old.fbx",
                new Vector3(-5.9f, 0f, -9.8f), Quaternion.identity, targetHeightMetres: 0.55f, bark, bark);

            // Surrounding autumn pine and oak tree line & boulders framing the valley floor.
            Vector3[] pinePositions =
            {
                new Vector3(-24f, 0f, -22f), new Vector3(-18f, 0f, -28f), new Vector3(8f, 0f, -30f),
                new Vector3(24f, 0f, -24f), new Vector3(28f, 0f, -6f), new Vector3(-28f, 0f, 4f),
                new Vector3(-22f, 0f, 26f), new Vector3(4f, 0f, 30f), new Vector3(26f, 0f, 27f),
            };

            for (var i = 0; i < pinePositions.Length; i++)
            {
                var path = i % 2 == 0
                    ? "Assets/Art/Packs/Nature/tree_pineTallA_detailed.fbx"
                    : "Assets/Art/Packs/Nature/tree_pineRoundA.fbx";
                PlacePackModel(root.transform, path, pinePositions[i],
                    Quaternion.Euler(0f, i * 47f, 0f), targetHeightMetres: 7.5f + (i % 3) * 1.4f, bark, pineMat);
            }

            Vector3[] oakPositions =
            {
                new Vector3(-16f, 0f, -8f), new Vector3(18f, 0f, 2f),
                new Vector3(-14f, 0f, 23f), new Vector3(16f, 0f, -26f),
            };

            for (var i = 0; i < oakPositions.Length; i++)
            {
                PlacePackModel(root.transform, "Assets/Art/Packs/Nature/tree_oak_fall.fbx", oakPositions[i],
                    Quaternion.Euler(0f, i * 73f, 0f), targetHeightMetres: 6.8f, bark, oakMat);
            }

            PlacePackModel(root.transform, "Assets/Art/Packs/Nature/rock_largeA.fbx",
                new Vector3(-20f, 0f, -16f), Quaternion.Euler(0f, 35f, 0f), targetHeightMetres: 1.75f, rockMat, rockMat);
            PlacePackModel(root.transform, "Assets/Art/Packs/Nature/rock_largeC.fbx",
                new Vector3(22f, 0f, -18f), Quaternion.Euler(0f, 140f, 0f), targetHeightMetres: 1.95f, rockMat, rockMat);
        }

        private static void CreateHouse(Material siding, Material wood, Material concrete, Material metal)
        {
            var root = new GameObject("ShelterHouse");
            var origin = new Vector3(0f, 0f, -12f);
            root.transform.position = origin;

            const float wallHeight = 2.8f;
            const float thickness = 0.25f;
            const float width = 10f;
            const float depth = 8f;

            var parts = new List<GameObject>
            {
                Box("Floorboards", origin + new Vector3(0f, 0.03f, 0f), new Vector3(width, 0.06f, depth), wood),

                // Front wall split around a 1.1 m doorway.
                Box("Wall_Front_Left", origin + new Vector3(-3.2f, wallHeight * 0.5f, -depth * 0.5f),
                    new Vector3(3.6f, wallHeight, thickness), siding),
                Box("Wall_Front_Right", origin + new Vector3(2.75f, wallHeight * 0.5f, -depth * 0.5f),
                    new Vector3(4.5f, wallHeight, thickness), siding),
                Box("Wall_Front_Header", origin + new Vector3(-0.9f, 2.5f, -depth * 0.5f),
                    new Vector3(2.3f, 0.6f, thickness), siding),

                // Back wall with a vaultable 1.05 m window sill.
                Box("Wall_Back_Left", origin + new Vector3(-3.5f, wallHeight * 0.5f, depth * 0.5f),
                    new Vector3(3f, wallHeight, thickness), siding),
                Box("Wall_Back_Right", origin + new Vector3(3.5f, wallHeight * 0.5f, depth * 0.5f),
                    new Vector3(3f, wallHeight, thickness), siding),
                Box("Wall_Back_Sill", origin + new Vector3(0f, 0.52f, depth * 0.5f),
                    new Vector3(4f, 1.05f, thickness), siding),
                Box("Wall_Back_Header", origin + new Vector3(0f, 2.4f, depth * 0.5f),
                    new Vector3(4f, 0.8f, thickness), siding),

                Box("Wall_Left", origin + new Vector3(-width * 0.5f, wallHeight * 0.5f, 0f),
                    new Vector3(thickness, wallHeight, depth), siding),
                Box("Wall_Right", origin + new Vector3(width * 0.5f, wallHeight * 0.5f, 0f),
                    new Vector3(thickness, wallHeight, depth), siding),

                // Interior chokepoint wall with 1.0 m doorway.
                Box("Wall_Interior_Left", origin + new Vector3(-3.25f, wallHeight * 0.5f, 1.5f),
                    new Vector3(3.5f, wallHeight, thickness), wood),
                Box("Wall_Interior_Right", origin + new Vector3(2.25f, wallHeight * 0.5f, 1.5f),
                    new Vector3(5.5f, wallHeight, thickness), wood),

                Box("RoofSlab", origin + new Vector3(0f, wallHeight + 0.12f, 0f),
                    new Vector3(width + 0.6f, 0.24f, depth + 0.6f), wood),
            };

            foreach (var part in parts)
            {
                part.transform.SetParent(root.transform, worldPositionStays: true);
                part.isStatic = true;
            }

            // Interior furniture scaled automatically to grounded human metre proportions (docs/07, 7.0).
            PlacePackModel(root.transform, "Assets/Art/Packs/Furniture/bedSingle.fbx",
                origin + new Vector3(3.3f, 0.06f, 2.6f), Quaternion.Euler(0f, -90f, 0f), targetHeightMetres: 0.72f, wood, siding, addBoxCollider: true);
            PlacePackModel(root.transform, "Assets/Art/Packs/Furniture/bookcaseClosedDoors.fbx",
                origin + new Vector3(-4.1f, 0.06f, -3.1f), Quaternion.Euler(0f, 90f, 0f), targetHeightMetres: 1.90f, metal, metal, addBoxCollider: true);
            PlacePackModel(root.transform, "Assets/Art/Packs/Furniture/table.fbx",
                origin + new Vector3(-2.3f, 0.06f, -1.2f), Quaternion.identity, targetHeightMetres: 0.76f, wood, wood, addBoxCollider: true);
            PlacePackModel(root.transform, "Assets/Art/Packs/Furniture/chair.fbx",
                origin + new Vector3(-2.3f, 0.06f, -2.1f), Quaternion.identity, targetHeightMetres: 0.88f, wood, wood);
            PlacePackModel(root.transform, "Assets/Art/Packs/Furniture/kitchenFridge.fbx",
                origin + new Vector3(4.1f, 0.06f, -0.4f), Quaternion.Euler(0f, -90f, 0f), targetHeightMetres: 1.76f, metal, concrete, addBoxCollider: true);
            PlacePackModel(root.transform, "Assets/Art/Packs/Furniture/coatRackStanding.fbx",
                origin + new Vector3(-1.9f, 0.06f, -3.4f), Quaternion.identity, targetHeightMetres: 1.72f, wood, metal);
            PlacePackModel(root.transform, "Assets/Art/Packs/Furniture/radio.fbx",
                origin + new Vector3(-2.3f, 0.82f, -1.2f), Quaternion.Euler(0f, 22f, 0f), targetHeightMetres: 0.24f, metal, wood);
            PlacePackModel(root.transform, "Assets/Art/Packs/Furniture/cardboardBoxClosed.fbx",
                origin + new Vector3(2.4f, 0.06f, 0.6f), Quaternion.Euler(0f, 15f, 0f), targetHeightMetres: 0.42f, wood, wood);
        }

        private static void CreateBasement(Material concrete, Material wood)
        {
            var root = new GameObject("Basement");
            var origin = new Vector3(14f, 0f, -12f);
            root.transform.position = origin;

            const float depth = 2.6f;

            var parts = new List<GameObject>
            {
                Box("Floor", origin + new Vector3(0f, -depth - 0.1f, 0f), new Vector3(8f, 0.2f, 8f), concrete),
                Box("Wall_North", origin + new Vector3(0f, -depth * 0.5f, 4f), new Vector3(8f, depth, 0.25f), concrete),
                Box("Wall_South", origin + new Vector3(0f, -depth * 0.5f, -4f), new Vector3(8f, depth, 0.25f), concrete),
                Box("Wall_East", origin + new Vector3(4f, -depth * 0.5f, 0f), new Vector3(0.25f, depth, 8f), concrete),
                Box("Wall_West", origin + new Vector3(-4f, -depth * 0.5f, 0f), new Vector3(0.25f, depth, 8f), concrete),
            };

            const int steps = 11;
            for (var i = 0; i < steps; i++)
            {
                var y = -0.25f * (i + 1);
                var slab = Box(
                    $"DownStep_{i:00}",
                    origin + new Vector3(3f, y + 0.125f, -3.5f + i * 0.32f),
                    new Vector3(1.6f, 0.25f, 0.32f),
                    wood);
                parts.Add(slab);
            }

            foreach (var part in parts)
            {
                part.transform.SetParent(root.transform, worldPositionStays: true);
                part.isStatic = true;
            }

            PlacePackModel(root.transform, "Assets/Art/Packs/Furniture/kitchenCabinet.fbx",
                origin + new Vector3(-2.6f, -depth, 2.8f), Quaternion.Euler(0f, 180f, 0f), targetHeightMetres: 0.90f, wood, concrete, addBoxCollider: true);
        }

        private static void CreateBootstrapHosts(Light sun)
        {
            var host = new GameObject("SimClock");
            host.AddComponent<SimClockHost>();
            host.AddComponent<WeatherHost>();
            host.AddComponent<ThermalWorld>();
            host.AddComponent<NoiseWorld>();
            host.AddComponent<HordeMetaSimHost>();

            var atmo = host.AddComponent<WeatherAtmospherePresenter>();
            var so = new SerializedObject(atmo);
            so.FindProperty("sunLight").objectReferenceValue = sun;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CreateDistrictGraph()
        {
            var root = new GameObject("DistrictGraph");

            var crossStreet = MakeDistrict(root.transform, "District_CrossStreet", new Vector3(0f, 0f, 14f), 45f, 18, 0f, sink: true);
            var millRow = MakeDistrict(root.transform, "District_MillRow", new Vector3(0f, 0f, -18f), 40f, 10, -0.3f, sink: false);
            var damRoad = MakeDistrict(root.transform, "District_HallowDamRoad", new Vector3(-42f, 0f, 0f), 50f, 6, -1.4f, sink: false);
            var fairground = MakeDistrict(root.transform, "District_FairgroundGate", new Vector3(42f, 0f, 14f), 48f, 14, -0.2f, sink: false);

            crossStreet.Configure("Cross Street", 45f, 18, 0f, true, new[] { millRow, damRoad, fairground });
            millRow.Configure("Mill Row", 40f, 10, -0.3f, false, new[] { crossStreet, damRoad });
            damRoad.Configure("Hallow Dam Road", 50f, 6, -1.4f, false, new[] { crossStreet, millRow });
            fairground.Configure("Fairground Gate", 48f, 14, -0.2f, false, new[] { crossStreet });
        }

        private static DistrictNodeComponent MakeDistrict(
            Transform parent, string name, Vector3 pos, float radius, int pop, float altOffset, bool sink)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var node = go.AddComponent<DistrictNodeComponent>();
            node.Configure(name, radius, pop, altOffset, sink, null);
            return node;
        }

        private static void CreateThermalVolumesAndFires(Material wood, Material concrete)
        {
            var root = new GameObject("ThermalVolumes");

            var front = Volume(
                root, "Room_House_Front", new Vector3(0f, 1.4f, -13.25f),
                new Vector3(9.5f, 2.8f, 5.3f), insulation: 0.80f, wind: 0f, heat: 0f, start: 9f);

            var back = Volume(
                root, "Room_House_Back", new Vector3(0f, 1.4f, -9.25f),
                new Vector3(9.5f, 2.8f, 2.3f), insulation: 0.75f, wind: 0.2f, heat: 0f, start: 9f);

            var basement = Volume(
                root, "Room_Basement", new Vector3(14f, -1.3f, -12f),
                new Vector3(7.5f, 2.6f, 7.5f), insulation: 0.88f, wind: 0f, heat: 0f, start: 9f);

            Portal(root, "Portal_FrontDoor", new Vector3(-0.45f, 1.25f, -16f),
                front, null, area: 1.9f, state: PortalState.Closed, attachPlankBarricade: true);

            Portal(root, "Portal_BackWindow", new Vector3(0f, 1.5f, -8f),
                back, null, area: 1.0f, state: PortalState.Broken, attachPlankBarricade: true);

            Portal(root, "Portal_InteriorDoor", new Vector3(-1f, 1.4f, -10.5f),
                front, back, area: 1.8f, state: PortalState.Open, attachPlankBarricade: false);

            Portal(root, "Portal_BasementHatch", new Vector3(14f, 0f, -15.5f),
                basement, null, area: 1.2f, state: PortalState.Open, attachPlankBarricade: false);

            var metal = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimMetal");
            var fireVfxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Effects/WarmFireVFX.prefab");

            // Indoor wood stove with CC0 stove mesh + warm #E08A2E flickering firelight.
            var stove = Fire(root, "Stove", new Vector3(3.6f, 0.06f, -15.0f),
                HeatSourceKind.WoodStove, fuel: 30f, lit: true, dryness: 1f, room: front, fireVfxPrefab);
            PlacePackModel(stove.transform, "Assets/Art/Packs/Furniture/kitchenStove.fbx",
                stove.transform.position, Quaternion.Euler(0f, 180f, 0f), targetHeightMetres: 0.92f, metal, metal);

            // Outdoor campfire with CC0 stone ring & logs + warm #E08A2E flickering firelight.
            var camp = Fire(root, "Campfire", new Vector3(4f, 0.02f, 2f),
                HeatSourceKind.Campfire, fuel: 8f, lit: true, dryness: 0.45f, room: null, fireVfxPrefab);
            PlacePackModel(camp.transform, "Assets/Art/Packs/Nature/campfire_stones.fbx",
                camp.transform.position, Quaternion.identity, targetHeightMetres: 0.22f, concrete, concrete);
            PlacePackModel(camp.transform, "Assets/Art/Packs/Nature/campfire_logs.fbx",
                camp.transform.position, Quaternion.identity, targetHeightMetres: 0.34f, wood, wood);
        }

        private static GameObject Fire(
            GameObject root, string name, Vector3 position, HeatSourceKind kind,
            float fuel, bool lit, float dryness, ThermalVolumeComponent room, GameObject vfxPrefab)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, worldPositionStays: true);
            go.transform.position = position;
            go.AddComponent<FireComponent>().Configure(kind, fuel, lit, dryness, room);

            if (vfxPrefab != null)
            {
                var vfx = (GameObject)PrefabUtility.InstantiatePrefab(vfxPrefab, go.transform);
                vfx.transform.localPosition = kind == HeatSourceKind.WoodStove
                    ? new Vector3(0f, 0.96f, 0.08f)
                    : new Vector3(0f, 0.16f, 0f);
            }

            return go;
        }

        private static ThermalVolumeComponent Volume(
            GameObject root, string name, Vector3 centre, Vector3 size,
            float insulation, float wind, float heat, float start)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, worldPositionStays: true);
            go.transform.position = centre;

            var volume = go.AddComponent<ThermalVolumeComponent>();
            volume.Configure(size, insulation, wind, heat, start);
            return volume;
        }

        private static void Portal(
            GameObject root, string name, Vector3 position,
            ThermalVolumeComponent a, ThermalVolumeComponent b, float area, PortalState state,
            bool attachPlankBarricade)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, worldPositionStays: true);
            go.transform.position = position;

            var portal = go.AddComponent<ThermalPortalComponent>();
            portal.Configure(a, b, area, state);

            if (!attachPlankBarricade)
            {
                return;
            }

            // Trigger collider so the player's 2.5 m interaction raycast and zombie barricade trace hit it.
            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(1.2f, 1.8f, 0.45f);

            var plankPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/BarricadePlank.prefab");
            var planks = new GameObject[PortalBarricade.MaxPlanks];
            float[] tilts = { -6f, 4f, -3f, 7f };

            for (var i = 0; i < PortalBarricade.MaxPlanks; i++)
            {
                GameObject plank;
                if (plankPrefab != null)
                {
                    plank = (GameObject)PrefabUtility.InstantiatePrefab(plankPrefab, go.transform);
                }
                else
                {
                    plank = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    plank.transform.SetParent(go.transform, false);
                    plank.transform.localScale = new Vector3(1.25f, 0.16f, 0.04f);
                }

                plank.name = $"Plank_{i:00}";
                plank.transform.localPosition = new Vector3(0f, -0.45f + i * 0.30f, 0f);
                plank.transform.localRotation = Quaternion.Euler(0f, 0f, tilts[i]);
                plank.SetActive(false);
                planks[i] = plank;
            }

            go.AddComponent<PortalBarricadeView>().Configure(planks);
        }

        private static void CreateFourAntifungalVials(Material fallbackMat)
        {
            var root = new GameObject("AntifungalRegionSupply");
            var vialPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/AntifungalVial.prefab");

            // Exactly four doses in the entire region (docs/03, 3.6 & M2 exit criterion 7).
            PlaceVial(root.transform, "Vial_01_PharmacyCabinet", new Vector3(-3.9f, 1.05f, -15.1f),
                AntifungalDoseLocation.CrossStreetPharmacyCabinet, vialPrefab, fallbackMat);
            PlaceVial(root.transform, "Vial_02_DamLocker", new Vector3(-10f, 2.25f, 10.1f),
                AntifungalDoseLocation.HallowDamFirstAidLocker, vialPrefab, fallbackMat);
            PlaceVial(root.transform, "Vial_03_VetColdStore", new Vector3(11.4f, -1.72f, -9.2f),
                AntifungalDoseLocation.MillRowVetClinicColdStore, vialPrefab, fallbackMat);
            PlaceVial(root.transform, "Vial_04_FairgroundEmsTruck", new Vector3(20.6f, 0.95f, 14.8f),
                AntifungalDoseLocation.FairgroundGateEmsTruck, vialPrefab, fallbackMat);
        }

        private static void PlaceVial(
            Transform parent, string name, Vector3 position, AntifungalDoseLocation loc,
            GameObject prefab, Material fallbackMat)
        {
            GameObject go;
            if (prefab != null)
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            }
            else
            {
                go = Box(name, position, new Vector3(0.06f, 0.12f, 0.06f), fallbackMat);
                go.transform.SetParent(parent, true);
            }

            go.name = name;
            go.transform.position = position;
            if (!go.TryGetComponent<SphereCollider>(out var col))
            {
                col = go.AddComponent<SphereCollider>();
            }

            col.isTrigger = true;
            col.radius = 0.22f;

            go.AddComponent<AntifungalVialPickup>().Configure(loc);
        }

        private static void CreateZombies()
        {
            var root = new GameObject("Zombies");
            var zombiePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Zombie.prefab");

            // All four M2 variants, placed out of initial forward sight or >= 25 m away (docs/04, 4.1 & 4.5).
            SpawnZombie(root.transform, zombiePrefab, "Zombie_Walker_BackYard",
                new Vector3(0f, 0.08f, -22f), ZombieVariantKind.Walker, seed: 101u, turnedDays: 14f);
            SpawnZombie(root.transform, zombiePrefab, "Zombie_Crawler_Verge",
                new Vector3(-16f, 0.08f, -20f), ZombieVariantKind.Crawler, seed: 202u, turnedDays: 18f);
            SpawnZombie(root.transform, zombiePrefab, "Zombie_Fresh_Pickup",
                new Vector3(-15f, 0.08f, 26f), ZombieVariantKind.Fresh, seed: 303u, turnedDays: 0.8f);
            SpawnZombie(root.transform, zombiePrefab, "Zombie_Bloated_EmsGate",
                new Vector3(25f, 0.08f, 24f), ZombieVariantKind.Bloated, seed: 404u, turnedDays: 26f);
        }

        private static void SpawnZombie(
            Transform parent, GameObject prefab, string name, Vector3 position,
            ZombieVariantKind kind, uint seed, float turnedDays)
        {
            if (prefab == null)
            {
                return;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            go.name = name;
            go.transform.position = position;
            go.GetComponent<ZombieAgent>()?.Configure(kind, seed, turnedDays);
        }

        private static void CreateMeleeTargets(Material barkMat)
        {
            var root = new GameObject("MeleePracticePosts");

            var placements = new[]
            {
                new Vector3(-3f, 0f, 7f),
                new Vector3(0f, 0f, 8.5f),
                new Vector3(2.5f, 0f, 7f),
                // Inside the front doorway of the house: M0 exit criterion 2 doorway-clipping post.
                new Vector3(-0.45f, 0f, -15.2f),
            };

            for (var i = 0; i < placements.Length; i++)
            {
                var post = Box(
                    $"Post_{i:00}",
                    placements[i] + new Vector3(0f, 0.9f, 0f),
                    new Vector3(0.26f, 1.8f, 0.26f),
                    barkMat);
                post.AddComponent<MeleeTarget>();
                post.transform.SetParent(root.transform, worldPositionStays: true);
            }
        }

        private static void CreatePlayer()
        {
            var body = new GameObject("Player");
            body.transform.position = new Vector3(0f, 0.1f, 0f);

            var controller = body.AddComponent<CharacterController>();
            controller.radius = 0.3f;
            controller.height = 1.8f;
            controller.center = Vector3.up * 0.9f;

            var rig = new GameObject("PlayerCameraRig");
            rig.transform.position = new Vector3(0f, 1.66f, 0f);

            var cameraGo = new GameObject("PlayerCamera");
            cameraGo.transform.SetParent(rig.transform, worldPositionStays: false);
            var cam = cameraGo.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 600f;
            cameraGo.tag = "MainCamera";

            var fps = body.AddComponent<FirstPersonController>();
            var serialized = new SerializedObject(fps);
            serialized.FindProperty("cameraRig").objectReferenceValue = rig.transform;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // Sculpted held Crowbar asset replacing the old placeholder cube.
            var crowbarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/Weapon_Crowbar.prefab");
            var weapon = crowbarPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(crowbarPrefab, rig.transform)
                : new GameObject("Weapon_Crowbar");
            weapon.name = "Weapon";
            weapon.transform.SetParent(rig.transform, worldPositionStays: false);
            weapon.transform.localPosition = new Vector3(0.28f, -0.26f, 0.42f);
            weapon.transform.localRotation = Quaternion.Euler(12f, -16f, 6f);

            body.AddComponent<SurvivalCharacter>();
            body.AddComponent<ConditionCardView>();
            body.AddComponent<SurvivalDebugReadout>();
            body.AddComponent<PlayerCombatAndInteraction>().Configure(cameraGo.transform);

            rig.AddComponent<ConditionScreenEffects>();
            rig.AddComponent<BreathAndLensEffects>();

            // Sculpted first-person arm & bandage wrap replacing the old cube placeholder.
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
        }

        private static GameObject PlacePackModel(
            Transform parent, string assetPath, Vector3 position, Quaternion rotation, float targetHeightMetres,
            Material primaryMat, Material secondaryMat, bool addBoxCollider = false)
        {
            var modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(assetPath);
            if (modelPrefab == null)
            {
                return null;
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, parent);
            instance.transform.SetPositionAndRotation(Vector3.zero, rotation);
            instance.transform.localScale = Vector3.one;
            instance.isStatic = true;

            // Docs/07, 7.12 Rule 2: everything is re-materialled; no pack keeps its own textures.
            var renderers = instance.GetComponentsInChildren<MeshRenderer>(true);
            var hasBounds = false;
            var combined = default(Bounds);

            for (var r = 0; r < renderers.Length; r++)
            {
                var mr = renderers[r];
                var slots = mr.sharedMaterials.Length;
                var remapped = new Material[Mathf.Max(1, slots)];
                for (var s = 0; s < remapped.Length; s++)
                {
                    remapped[s] = (s == 0 ? primaryMat : secondaryMat) ?? primaryMat;
                }

                mr.sharedMaterials = remapped;

                if (!hasBounds)
                {
                    combined = mr.bounds;
                    hasBounds = true;
                }
                else
                {
                    combined.Encapsulate(mr.bounds);
                }
            }

            if (hasBounds && combined.size.y > 1e-4f && targetHeightMetres > 0f)
            {
                var uniformScale = targetHeightMetres / combined.size.y;
                instance.transform.localScale = Vector3.one * uniformScale;

                // Re-measure after scaling so the bottom of the mesh sits flush on position.y
                // and horizontal XZ centres on position.xz.
                combined = renderers[0].bounds;
                for (var r = 1; r < renderers.Length; r++)
                {
                    combined.Encapsulate(renderers[r].bounds);
                }

                var offset = new Vector3(-combined.center.x, -combined.min.y, -combined.center.z);
                instance.transform.position = position + offset;
            }
            else
            {
                instance.transform.position = position;
            }

            if (addBoxCollider && instance.GetComponentInChildren<Collider>() == null)
            {
                var mf = instance.GetComponentInChildren<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    var bc = mf.gameObject.AddComponent<BoxCollider>();
                    bc.center = mf.sharedMesh.bounds.center;
                    bc.size = mf.sharedMesh.bounds.size;
                }
            }

            return instance;
        }

        private static GameObject Box(string name, Vector3 centre, Vector3 size, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.position = centre;
            box.transform.localScale = size;
            if (material != null)
            {
                box.GetComponent<MeshRenderer>().sharedMaterial = material;
            }

            return box;
        }

        private static void AddSceneToBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == ScenePath))
            {
                return;
            }

            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, enabled: true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
