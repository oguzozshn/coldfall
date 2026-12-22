using System.Collections.Generic;
using System.IO;
using Coldfall.Sim;
using UnityEditor;
using UnityEngine;

namespace Coldfall.Editor.Art
{
    /// <summary>
    /// Builds the 3D mesh and prefab assets for Hallow Valley's seven skyline landmarks
    /// (docs/05-world-and-map.md, 5.3), the shared winter dressing set (&lt;= 25 meshes,
    /// docs/07-art-direction.md, 7.4 and M4 exit criterion 6), and the interactive M3/M4 world
    /// props (Dam Generator, Rain Barrel, Workbench, First-Aid Locker, Fairground Spore Haze).
    /// </summary>
    public static class ValleyLandmarkAndWinterAssetBuilder
    {
        public const string LandmarksMeshDir = "Assets/Art/Valley/Meshes";
        public const string LandmarksPrefabDir = "Assets/Art/Prefabs/Valley";
        public const string WinterPrefabDir = "Assets/Art/Prefabs/Winter";

        /// <summary>Total unique meshes added for the entire winter dressing (budget: &lt;= 25).</summary>
        public const int AuthoredWinterMeshCount = 6;

        [MenuItem("Coldfall/Setup/Build Hallow Valley landmarks and winter dressing")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(LandmarksMeshDir);
            Directory.CreateDirectory(LandmarksPrefabDir);
            Directory.CreateDirectory(WinterPrefabDir);

            ColdfallMaterialLibraryBuilder.BuildAll();

            var matWood = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimWood");
            var matSiding = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimSiding");
            var matBark = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimBark");
            var matMetal = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimMetal");
            var matRust = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimRust");
            var matConcrete = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimConcrete");

            // Winter snow & grey-ice materials (strictly palette-locked to docs/07, 7.3).
            var trimShader = Shader.Find("Coldfall/SeasonTrimLit") ?? Shader.Find("Universal Render Pipeline/Lit");
            var matSnow = CreateOrUpdateSimpleMat("Mat_WinterSnowDrift", trimShader,
                ColdfallPalette.ClampAlbedoLuminance(ColdfallPalette.SnowMidtone), smoothness: 0.20f, snowReceive: 1f);
            var matIce = CreateOrUpdateSimpleMat("Mat_WinterGreyIce", trimShader,
                ColdfallPalette.ClampAlbedoLuminance(ColdfallPalette.GreyIce), smoothness: 0.68f, snowReceive: 0.35f);

            // --- 1. Seven Named Skyline Landmarks (docs/05, 5.3) ------------------------
            SaveMeshAndPrefab("Landmark_HallowDamWall", BuildDamWallMesh(), matConcrete, matMetal, LandmarksPrefabDir, addMeshCollider: true);
            SaveMeshAndPrefab("Landmark_FireLookoutTower", BuildLookoutTowerMesh(), matWood, matMetal, LandmarksPrefabDir, addMeshCollider: true);
            SaveMeshAndPrefab("Landmark_ChurchSteeple", BuildChurchSteepleMesh(), matSiding, matWood, LandmarksPrefabDir, addMeshCollider: true);
            SaveMeshAndPrefab("Landmark_QuarryCrane", BuildQuarryCraneMesh(), matRust, matMetal, LandmarksPrefabDir, addMeshCollider: false);
            SaveMeshAndPrefab("Landmark_GrainSilo", BuildGrainSiloMesh(), matMetal, matRust, LandmarksPrefabDir, addMeshCollider: true);
            SaveMeshAndPrefab("Landmark_PinewoodWaterTower", BuildWaterTowerMesh(), matMetal, matRust, LandmarksPrefabDir, addMeshCollider: false);
            SaveMeshAndPrefab("Landmark_FairgroundFerrisWheel", BuildFerrisWheelMesh(), matRust, matMetal, LandmarksPrefabDir, addMeshCollider: false);

            // --- 2. Interactive M3 / M4 World Props -------------------------------------
            SaveMeshAndPrefab("Prop_DamGenerator", BuildDamGeneratorMesh(), matRust, matMetal, LandmarksPrefabDir, addMeshCollider: false, addBoxCollider: true);
            SaveMeshAndPrefab("Prop_RainBarrel", BuildRainBarrelMesh(), matMetal, matRust, LandmarksPrefabDir, addMeshCollider: false, addBoxCollider: true);
            SaveMeshAndPrefab("Prop_Workbench", BuildWorkbenchMesh(), matWood, matMetal, LandmarksPrefabDir, addMeshCollider: false, addBoxCollider: true);
            SaveMeshAndPrefab("Prop_FirstAidLocker", BuildFirstAidLockerMesh(), matMetal, matRust, LandmarksPrefabDir, addMeshCollider: false, addBoxCollider: true);
            SaveMeshAndPrefab("Prop_SealedBuildingShell", BuildSealedShellMesh(), matSiding, matBark, LandmarksPrefabDir, addMeshCollider: false, addBoxCollider: true);

            // --- 3. Winter Dressing Meshes (6 unique meshes <= 25 budget, M4 criterion 6) -
            SaveMeshAndPrefab("Winter_WallSnowDrift", BuildSnowDriftMesh(wide: true), matSnow, matSnow, WinterPrefabDir, addMeshCollider: false);
            SaveMeshAndPrefab("Winter_CornerSnowDrift", BuildSnowDriftMesh(wide: false), matSnow, matSnow, WinterPrefabDir, addMeshCollider: false);
            SaveMeshAndPrefab("Winter_EaveIcicles", BuildIcicleRowMesh(), matIce, matIce, WinterPrefabDir, addMeshCollider: false);
            SaveMeshAndPrefab("Winter_FrozenLakeSheet", BuildFrozenLakeMesh(), matIce, matSnow, WinterPrefabDir, addMeshCollider: false, addBoxCollider: true);
            SaveMeshAndPrefab("Winter_SnowLoadedTarp", BuildSnowTarpMesh(), matSnow, matWood, WinterPrefabDir, addMeshCollider: false);
            SaveMeshAndPrefab("Winter_BareBranchCluster", BuildBareBranchesMesh(), matBark, matBark, WinterPrefabDir, addMeshCollider: false);

            BuildFairgroundSporeHazePrefab();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static Material CreateOrUpdateSimpleMat(
            string name, Shader shader, Unity.Mathematics.float3 rgb, float smoothness, float snowReceive)
        {
            var path = $"{ColdfallMaterialLibraryBuilder.MaterialsDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ColdfallMaterialLibraryBuilder.TexturesDir}/trim_concrete.png");
            if (tex != null)
            {
                mat.SetTexture("_BaseMap", tex);
            }

            mat.SetColor("_BaseColor", new Color(rgb.x, rgb.y, rgb.z, 1f));
            mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_SnowReceive"))
            {
                mat.SetFloat("_SnowReceive", snowReceive);
            }

            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void BuildFairgroundSporeHazePrefab()
        {
            var go = new GameObject("FairgroundSporeHaze");
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 18f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
            main.startSize = new ParticleSystem.MinMaxCurve(8f, 16f);
            main.startColor = new Color(
                ColdfallPalette.FungalSpore.x,
                ColdfallPalette.FungalSpore.y,
                ColdfallPalette.FungalSpore.z,
                0.34f);
            main.maxParticles = 90;

            var emission = ps.emission;
            emission.rateOverTime = 7f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(48f, 6f, 48f);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_SporeCloud");

            PrefabUtility.SaveAsPrefabAsset(go, $"{LandmarksPrefabDir}/FairgroundSporeHaze.prefab");
            Object.DestroyImmediate(go);
        }

        private static void SaveMeshAndPrefab(
            string name, Mesh mesh, Material mat0, Material mat1, string prefabFolder,
            bool addMeshCollider, bool addBoxCollider = false)
        {
            var meshPath = $"{LandmarksMeshDir}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null)
            {
                existing.Clear();
                existing.vertices = mesh.vertices;
                existing.normals = mesh.normals;
                existing.uv = mesh.uv;
                existing.colors = mesh.colors;
                existing.subMeshCount = mesh.subMeshCount;
                for (var s = 0; s < mesh.subMeshCount; s++)
                {
                    existing.SetTriangles(mesh.GetTriangles(s), s);
                }

                existing.RecalculateBounds();
                existing.UploadMeshData(markNoLongerReadable: false);
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(mesh);
                mesh = existing;
            }
            else
            {
                AssetDatabase.CreateAsset(mesh, meshPath);
            }

            var go = new GameObject(name);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mesh.subMeshCount > 1 ? new[] { mat0, mat1 } : new[] { mat0 };

            if (addMeshCollider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
            }
            else if (addBoxCollider)
            {
                var bc = go.AddComponent<BoxCollider>();
                bc.center = mesh.bounds.center;
                bc.size = mesh.bounds.size;
            }

            PrefabUtility.SaveAsPrefabAsset(go, $"{prefabFolder}/{name}.prefab");
            Object.DestroyImmediate(go);
        }

        private static Mesh BuildDamWallMesh()
        {
            var b = new KitMesh();
            // Massive 90 m wide, 26 m tall concrete gravity dam wall + buttresses + roadway crest & steel intake towers.
            b.AddBox(0, new Vector3(0f, 13f, 0f), new Vector3(92f, 26f, 10f));
            for (var i = -3; i <= 3; i++)
            {
                b.AddBox(0, new Vector3(i * 12f, 11f, -6.5f), new Vector3(2.8f, 22f, 4.5f));
            }

            b.AddBox(1, new Vector3(-22f, 29.5f, 1f), new Vector3(4.5f, 7f, 4.5f));
            b.AddBox(1, new Vector3(22f, 29.5f, 1f), new Vector3(4.5f, 7f, 4.5f));
            b.AddBox(1, new Vector3(0f, 26.6f, -4.8f), new Vector3(92f, 1.1f, 0.2f));
            return b.Build("Landmark_HallowDamWall");
        }

        private static Mesh BuildLookoutTowerMesh()
        {
            var b = new KitMesh();
            // 18 m timber legs, X-braces, climbable ramp/stair flights, catwalk deck, and cab at y = 18..22 m.
            const float h = 18f;
            Vector2[] corners = { new Vector2(-2.6f, -2.6f), new Vector2(2.6f, -2.6f), new Vector2(2.6f, 2.6f), new Vector2(-2.6f, 2.6f) };
            foreach (var c in corners)
            {
                b.AddBeam(0, new Vector3(c.x, 0f, c.y), new Vector3(c.x * 0.72f, h, c.y * 0.72f), 0.22f);
            }

            for (var tier = 1; tier <= 3; tier++)
            {
                var y = tier * 4.5f;
                var s = Mathf.Lerp(2.6f, 2.6f * 0.72f, y / h);
                b.AddBeam(0, new Vector3(-s, y, -s), new Vector3(s, y, -s), 0.14f);
                b.AddBeam(0, new Vector3(s, y, -s), new Vector3(s, y, s), 0.14f);
                b.AddBeam(0, new Vector3(s, y, s), new Vector3(-s, y, s), 0.14f);
                b.AddBeam(0, new Vector3(-s, y, s), new Vector3(-s, y, -s), 0.14f);
            }

            // Observation cab & overhanging pyramid roof.
            b.AddBox(0, new Vector3(0f, h + 0.15f, 0f), new Vector3(5.2f, 0.3f, 5.2f));
            b.AddBox(0, new Vector3(0f, h + 1.6f, 0f), new Vector3(3.8f, 2.6f, 3.8f));
            b.AddBox(1, new Vector3(0f, h + 3.2f, 0f), new Vector3(5.6f, 0.7f, 5.6f));
            return b.Build("Landmark_FireLookoutTower");
        }

        private static Mesh BuildChurchSteepleMesh()
        {
            var b = new KitMesh();
            // White clapboard nave + pitched roof + 24 m bell-tower spire visible over Cross Street rooftops.
            b.AddBox(0, new Vector3(0f, 3.2f, 0f), new Vector3(9.5f, 6.4f, 16f));
            b.AddBox(1, new Vector3(0f, 7.6f, 0f), new Vector3(10.2f, 2.4f, 16.8f));
            b.AddBox(0, new Vector3(0f, 11.5f, -6.2f), new Vector3(3.4f, 11f, 3.4f));
            b.AddCylinder(1, new Vector3(0f, 17f, -6.2f), new Vector3(0f, 24.5f, -6.2f), 1.6f, 0.08f, 8);
            return b.Build("Landmark_ChurchSteeple");
        }

        private static Mesh BuildQuarryCraneMesh()
        {
            var b = new KitMesh();
            b.AddBox(0, new Vector3(0f, 2.2f, 0f), new Vector3(4.5f, 4.4f, 5.5f));
            b.AddBeam(0, new Vector3(-0.8f, 4f, 0f), new Vector3(-0.4f, 25f, 12f), 0.35f);
            b.AddBeam(0, new Vector3(0.8f, 4f, 0f), new Vector3(0.4f, 25f, 12f), 0.35f);
            b.AddBeam(1, new Vector3(0f, 8f, -2.2f), new Vector3(0f, 25f, 12f), 0.10f);
            b.AddBeam(1, new Vector3(0f, 25f, 12f), new Vector3(0f, 9f, 12f), 0.08f);
            return b.Build("Landmark_QuarryCrane");
        }

        private static Mesh BuildGrainSiloMesh()
        {
            var b = new KitMesh();
            b.AddCylinder(0, new Vector3(0f, 0f, 0f), new Vector3(0f, 17.5f, 0f), 3.6f, 3.6f, 16);
            b.AddCylinder(1, new Vector3(0f, 17.5f, 0f), new Vector3(0f, 20.4f, 0f), 3.75f, 0.35f, 16);
            b.AddBeam(1, new Vector3(3.7f, 0f, 0f), new Vector3(3.7f, 19.5f, 0f), 0.30f);
            return b.Build("Landmark_GrainSilo");
        }

        private static Mesh BuildWaterTowerMesh()
        {
            var b = new KitMesh();
            for (var i = 0; i < 6; i++)
            {
                var ang = i * Mathf.PI / 3f;
                var baseP = new Vector3(Mathf.Cos(ang) * 4.2f, 0f, Mathf.Sin(ang) * 4.2f);
                var topP = new Vector3(Mathf.Cos(ang) * 2.5f, 16.5f, Mathf.Sin(ang) * 2.5f);
                b.AddBeam(1, baseP, topP, 0.24f);
            }

            b.AddCylinder(1, new Vector3(0f, 0f, 0f), new Vector3(0f, 16.5f, 0f), 0.65f, 0.65f, 10);
            b.AddCylinder(0, new Vector3(0f, 16.2f, 0f), new Vector3(0f, 22.0f, 0f), 3.8f, 3.8f, 16);
            b.AddCylinder(0, new Vector3(0f, 22.0f, 0f), new Vector3(0f, 24.0f, 0f), 3.9f, 0.3f, 16);
            return b.Build("Landmark_PinewoodWaterTower");
        }

        private static Mesh BuildFerrisWheelMesh()
        {
            var b = new KitMesh();
            var hub = new Vector3(0f, 14.5f, 0f);
            b.AddBeam(0, new Vector3(-6f, 0f, -1.6f), hub + new Vector3(0f, 0f, -1.2f), 0.32f);
            b.AddBeam(0, new Vector3(6f, 0f, -1.6f), hub + new Vector3(0f, 0f, -1.2f), 0.32f);
            b.AddBeam(0, new Vector3(-6f, 0f, 1.6f), hub + new Vector3(0f, 0f, 1.2f), 0.32f);
            b.AddBeam(0, new Vector3(6f, 0f, 1.6f), hub + new Vector3(0f, 0f, 1.2f), 0.32f);

            const int spokes = 12;
            const float wheelR = 11.5f;
            for (var i = 0; i < spokes; i++)
            {
                var a0 = i * Mathf.PI * 2f / spokes;
                var a1 = (i + 1) * Mathf.PI * 2f / spokes;
                var p0 = hub + new Vector3(Mathf.Cos(a0) * wheelR, Mathf.Sin(a0) * wheelR, 0f);
                var p1 = hub + new Vector3(Mathf.Cos(a1) * wheelR, Mathf.Sin(a1) * wheelR, 0f);

                b.AddBeam(1, hub, p0, 0.12f);
                b.AddBeam(1, p0, p1, 0.16f);
                b.AddBox(0, p0 + Vector3.down * 0.7f, new Vector3(1.2f, 1.1f, 1.4f));
            }

            return b.Build("Landmark_FairgroundFerrisWheel");
        }

        private static Mesh BuildDamGeneratorMesh()
        {
            var b = new KitMesh();
            b.AddBox(0, new Vector3(0f, 0.62f, 0f), new Vector3(2.1f, 1.24f, 1.1f));
            b.AddBox(1, new Vector3(-0.75f, 1.35f, 0f), new Vector3(0.55f, 0.45f, 0.85f));
            b.AddCylinder(1, new Vector3(0.65f, 1.2f, 0.25f), new Vector3(0.65f, 2.35f, 0.25f), 0.08f, 0.08f, 10);
            return b.Build("Prop_DamGenerator");
        }

        private static Mesh BuildRainBarrelMesh()
        {
            var b = new KitMesh();
            b.AddCylinder(0, Vector3.zero, new Vector3(0f, 0.96f, 0f), 0.32f, 0.34f, 14);
            b.AddCylinder(1, new Vector3(0f, 0.46f, 0f), new Vector3(0f, 0.50f, 0f), 0.35f, 0.35f, 14);
            return b.Build("Prop_RainBarrel");
        }

        private static Mesh BuildWorkbenchMesh()
        {
            var b = new KitMesh();
            b.AddBox(0, new Vector3(0f, 0.86f, 0f), new Vector3(1.8f, 0.08f, 0.82f));
            b.AddBox(0, new Vector3(-0.80f, 0.42f, -0.34f), new Vector3(0.10f, 0.84f, 0.10f));
            b.AddBox(0, new Vector3(0.80f, 0.42f, -0.34f), new Vector3(0.10f, 0.84f, 0.10f));
            b.AddBox(0, new Vector3(-0.80f, 0.42f, 0.34f), new Vector3(0.10f, 0.84f, 0.10f));
            b.AddBox(0, new Vector3(0.80f, 0.42f, 0.34f), new Vector3(0.10f, 0.84f, 0.10f));
            b.AddBox(1, new Vector3(0.65f, 0.96f, -0.32f), new Vector3(0.24f, 0.16f, 0.22f)); // Steel vice
            return b.Build("Prop_Workbench");
        }

        private static Mesh BuildFirstAidLockerMesh()
        {
            var b = new KitMesh();
            b.AddBox(0, new Vector3(0f, 0.28f, 0f), new Vector3(0.46f, 0.56f, 0.22f));
            b.AddBox(1, new Vector3(0f, 0.28f, 0.115f), new Vector3(0.18f, 0.06f, 0.02f));
            b.AddBox(1, new Vector3(0f, 0.28f, 0.115f), new Vector3(0.06f, 0.18f, 0.02f));
            return b.Build("Prop_FirstAidLocker");
        }

        private static Mesh BuildSealedShellMesh()
        {
            var b = new KitMesh();
            // Visibly collapsed roof & boarded openings so shells never read as broken fake doors (docs/05, 5.4).
            b.AddBox(0, new Vector3(0f, 1.45f, 0f), new Vector3(7.6f, 2.9f, 6.2f));
            b.AddBox(1, new Vector3(-1.4f, 3.05f, 0f), new Vector3(4.8f, 0.45f, 6.6f));
            b.AddBeam(1, new Vector3(1.2f, 3.1f, -2.8f), new Vector3(3.6f, 1.4f, 2.6f), 0.35f);
            b.AddBox(1, new Vector3(0f, 1.2f, -3.14f), new Vector3(1.3f, 2.0f, 0.08f)); // Welded/boarded shutter
            return b.Build("Prop_SealedBuildingShell");
        }

        private static Mesh BuildSnowDriftMesh(bool wide)
        {
            var b = new KitMesh();
            var w = wide ? 4.4f : 2.0f;
            b.AddCylinder(0, new Vector3(-w * 0.5f, 0f, 0f), new Vector3(w * 0.5f, 0f, 0f), 0.55f, 0.38f, 8);
            return b.Build(wide ? "Winter_WallSnowDrift" : "Winter_CornerSnowDrift");
        }

        private static Mesh BuildIcicleRowMesh()
        {
            var b = new KitMesh();
            for (var i = 0; i < 9; i++)
            {
                var x = -1.6f + i * 0.4f;
                var len = 0.28f + (i % 3) * 0.16f;
                b.AddCylinder(0, new Vector3(x, 0f, 0f), new Vector3(x, -len, 0f), 0.04f, 0.004f, 6);
            }

            return b.Build("Winter_EaveIcicles");
        }

        private static Mesh BuildFrozenLakeMesh()
        {
            var b = new KitMesh();
            b.AddBox(0, new Vector3(0f, -0.08f, 0f), new Vector3(95f, 0.16f, 65f));
            return b.Build("Winter_FrozenLakeSheet");
        }

        private static Mesh BuildSnowTarpMesh()
        {
            var b = new KitMesh();
            b.AddBox(0, new Vector3(0f, 0.65f, 0f), new Vector3(2.8f, 0.22f, 2.2f));
            b.AddBox(1, new Vector3(0f, 0.30f, 0f), new Vector3(2.5f, 0.60f, 1.9f));
            return b.Build("Winter_SnowLoadedTarp");
        }

        private static Mesh BuildBareBranchesMesh()
        {
            var b = new KitMesh();
            b.AddCylinder(0, Vector3.zero, new Vector3(0f, 4.2f, 0f), 0.18f, 0.07f, 7);
            for (var i = 0; i < 5; i++)
            {
                var ang = i * 1.25f;
                var start = new Vector3(0f, 1.8f + i * 0.42f, 0f);
                var tip = start + new Vector3(Mathf.Cos(ang) * 1.5f, 1.1f, Mathf.Sin(ang) * 1.5f);
                b.AddBeam(0, start, tip, 0.06f);
            }

            return b.Build("Winter_BareBranchCluster");
        }

        private sealed class KitMesh
        {
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<Color> _colors = new List<Color>();
            private readonly List<int>[] _tris = { new List<int>(), new List<int>() };

            public void AddBox(int sub, Vector3 c, Vector3 size)
            {
                var h = size * 0.5f;
                var t = _tris[Mathf.Clamp(sub, 0, 1)];
                Quad(t, c + new Vector3(-h.x, -h.y, h.z), c + new Vector3(h.x, -h.y, h.z), c + new Vector3(h.x, h.y, h.z), c + new Vector3(-h.x, h.y, h.z), Vector3.forward);
                Quad(t, c + new Vector3(h.x, -h.y, -h.z), c + new Vector3(-h.x, -h.y, -h.z), c + new Vector3(-h.x, h.y, -h.z), c + new Vector3(h.x, h.y, -h.z), Vector3.back);
                Quad(t, c + new Vector3(-h.x, h.y, h.z), c + new Vector3(h.x, h.y, h.z), c + new Vector3(h.x, h.y, -h.z), c + new Vector3(-h.x, h.y, -h.z), Vector3.up);
                Quad(t, c + new Vector3(-h.x, -h.y, -h.z), c + new Vector3(h.x, -h.y, -h.z), c + new Vector3(h.x, -h.y, h.z), c + new Vector3(-h.x, -h.y, h.z), Vector3.down);
                Quad(t, c + new Vector3(h.x, -h.y, h.z), c + new Vector3(h.x, -h.y, -h.z), c + new Vector3(h.x, h.y, -h.z), c + new Vector3(h.x, h.y, h.z), Vector3.right);
                Quad(t, c + new Vector3(-h.x, -h.y, -h.z), c + new Vector3(-h.x, -h.y, h.z), c + new Vector3(-h.x, h.y, h.z), c + new Vector3(-h.x, h.y, -h.z), Vector3.left);
            }

            public void AddBeam(int sub, Vector3 a, Vector3 b, float thickness) =>
                AddCylinder(sub, a, b, thickness * 0.5f, thickness * 0.5f, 6);

            public void AddCylinder(int sub, Vector3 a, Vector3 b, float radA, float radB, int sides)
            {
                var axis = b - a;
                var fwd = axis.sqrMagnitude > 1e-6f ? axis.normalized : Vector3.up;
                var refUp = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) < 0.9f ? Vector3.up : Vector3.right;
                var right = Vector3.Cross(refUp, fwd).normalized;
                var ortho = Vector3.Cross(fwd, right).normalized;

                var start = _verts.Count;
                for (var ring = 0; ring <= 1; ring++)
                {
                    var p = ring == 0 ? a : b;
                    var r = ring == 0 ? radA : radB;
                    for (var s = 0; s <= sides; s++)
                    {
                        var u = s / (float)sides;
                        var ang = u * Mathf.PI * 2f;
                        var off = right * (Mathf.Cos(ang) * r) + ortho * (Mathf.Sin(ang) * r);
                        _verts.Add(p + off);
                        _normals.Add(off.sqrMagnitude > 1e-6f ? off.normalized : ortho);
                        _uvs.Add(new Vector2(u, ring));
                        _colors.Add(Color.white);
                    }
                }

                var t = _tris[Mathf.Clamp(sub, 0, 1)];
                var stride = sides + 1;
                for (var s = 0; s < sides; s++)
                {
                    var i0 = start + s;
                    var i1 = i0 + 1;
                    var i2 = i0 + stride;
                    var i3 = i2 + 1;
                    t.Add(i0); t.Add(i2); t.Add(i1);
                    t.Add(i1); t.Add(i2); t.Add(i3);
                }
            }

            private void Quad(List<int> t, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 n)
            {
                var idx = _verts.Count;
                _verts.Add(v0); _verts.Add(v1); _verts.Add(v2); _verts.Add(v3);
                _normals.Add(n); _normals.Add(n); _normals.Add(n); _normals.Add(n);
                _uvs.Add(new Vector2(0f, 0f)); _uvs.Add(new Vector2(1f, 0f));
                _uvs.Add(new Vector2(1f, 1f)); _uvs.Add(new Vector2(0f, 1f));
                _colors.Add(Color.white); _colors.Add(Color.white); _colors.Add(Color.white); _colors.Add(Color.white);
                t.Add(idx); t.Add(idx + 2); t.Add(idx + 1);
                t.Add(idx); t.Add(idx + 3); t.Add(idx + 2);
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(_verts);
                m.SetNormals(_normals);
                m.SetUVs(0, _uvs);
                m.SetColors(_colors);
                if (_tris[1].Count > 0)
                {
                    m.subMeshCount = 2;
                    m.SetTriangles(_tris[0], 0);
                    m.SetTriangles(_tris[1], 1);
                }
                else
                {
                    m.subMeshCount = 1;
                    m.SetTriangles(_tris[0], 0);
                }

                m.RecalculateBounds();
                return m;
            }
        }
    }
}
