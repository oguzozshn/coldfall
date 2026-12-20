using System.Collections.Generic;
using System.IO;
using Coldfall.Sim;
using UnityEditor;
using UnityEngine;

namespace Coldfall.Editor.Art
{
    /// <summary>
    /// Hand-authors the first-person arms, bandage wrap, all held melee weapon meshes, shotgun,
    /// antifungal dose vial and timber barricade plank assets (docs/07-art-direction.md, 7.7 and
    /// 7.12 Rule 5: first-person arms and every held item are made for Coldfall).
    /// </summary>
    public static class FirstPersonAndWeaponAssetBuilder
    {
        public const string FirstPersonFolder = "Assets/Art/FirstPerson";
        public const string WeaponsFolder = "Assets/Art/Weapons";
        public const string ItemPrefabsFolder = "Assets/Art/Prefabs/Items";

        [MenuItem("Coldfall/Setup/Build first-person arms, weapons and item prefabs")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(FirstPersonFolder);
            Directory.CreateDirectory(WeaponsFolder);
            Directory.CreateDirectory(ItemPrefabsFolder);

            ColdfallMaterialLibraryBuilder.BuildAll();

            var matWood = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimWood");
            var matMetal = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimMetal");
            var matRust = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_TrimRust");
            var matSkin = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_PlayerSkin");
            var matSleeve = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_PlayerSleeve");
            var matBandage = ColdfallMaterialLibraryBuilder.LoadMaterial("Mat_BandageCloth");

            // First-person forearm, wrist, palm & fingers + bandage wrap.
            var armMesh = BuildFirstPersonArmMesh();
            SaveMesh(armMesh, $"{FirstPersonFolder}/FirstPersonArmMesh.asset");

            var bandageMesh = BuildBandageWrapMesh();
            SaveMesh(bandageMesh, $"{FirstPersonFolder}/FirstPersonBandageMesh.asset");

            BuildSingleMeshPrefab("FirstPersonArm", armMesh, matSkin, $"{ItemPrefabsFolder}/FirstPersonArm.prefab", subMat1: matSleeve);
            BuildSingleMeshPrefab("FirstPersonBandage", bandageMesh, matBandage, $"{ItemPrefabsFolder}/FirstPersonBandage.prefab");

            // Melee weapons (docs/04, 4.7).
            SaveWeapon("Weapon_Crowbar", BuildCrowbarMesh(), matMetal, matRust);
            SaveWeapon("Weapon_FireAxe", BuildFireAxeMesh(), matWood, matRust);
            SaveWeapon("Weapon_Hatchet", BuildHatchetMesh(), matWood, matMetal);
            SaveWeapon("Weapon_BaseballBat", BuildBaseballBatMesh(), matWood, matWood);
            SaveWeapon("Weapon_KitchenKnife", BuildKitchenKnifeMesh(), matWood, matMetal);
            SaveWeapon("Weapon_Sledgehammer", BuildSledgehammerMesh(), matWood, matMetal);
            SaveWeapon("Weapon_Pitchfork", BuildPitchforkMesh(), matWood, matMetal);
            SaveWeapon("Weapon_Spear", BuildSpearMesh(), matWood, matRust);

            // Firearm (docs/04, 4.8).
            SaveWeapon("Weapon_Shotgun", BuildShotgunMesh(), matWood, matMetal);

            // Antifungal vial & barricade plank.
            var vialMesh = BuildAntifungalVialMesh();
            SaveMesh(vialMesh, $"{WeaponsFolder}/AntifungalVialMesh.asset");
            BuildSingleMeshPrefab("AntifungalVial", vialMesh, matRust, $"{ItemPrefabsFolder}/AntifungalVial.prefab", subMat1: matMetal);

            var plankMesh = BuildBarricadePlankMesh();
            SaveMesh(plankMesh, $"{WeaponsFolder}/BarricadePlankMesh.asset");
            BuildSingleMeshPrefab("BarricadePlank", plankMesh, matWood, $"{ItemPrefabsFolder}/BarricadePlank.prefab", subMat1: matMetal);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void SaveWeapon(string name, Mesh mesh, Material primary, Material secondary)
        {
            SaveMesh(mesh, $"{WeaponsFolder}/{name}.asset");
            var loaded = AssetDatabase.LoadAssetAtPath<Mesh>($"{WeaponsFolder}/{name}.asset");
            BuildSingleMeshPrefab(name, loaded, primary, $"{ItemPrefabsFolder}/{name}.prefab", secondary);
        }

        private static GameObject BuildSingleMeshPrefab(
            string name, Mesh mesh, Material mat0, string prefabPath, Material subMat1 = null)
        {
            var go = new GameObject(name);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(AssetDatabase.GetAssetPath(mesh)) ?? mesh;

            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mf.sharedMesh != null && mf.sharedMesh.subMeshCount > 1 && subMat1 != null
                ? new[] { mat0, subMat1 }
                : new[] { mat0 };

            var prefab = PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
            Object.DestroyImmediate(go);
            return prefab;
        }

        private static Mesh BuildFirstPersonArmMesh()
        {
            var b = new PropMeshBuilder();
            // Submesh 0: exposed palm, thumb and four fingers (driven by HandsView colour block).
            b.AddTube(0, new Vector3(0f, 0f, -0.02f), new Vector3(0f, 0f, 0.08f), 0.044f, 0.048f, 10, flattenY: 0.55f);
            // Thumb
            b.AddTube(0, new Vector3(-0.042f, -0.005f, 0.01f), new Vector3(-0.072f, 0.005f, 0.065f), 0.016f, 0.012f, 8);
            // Four slightly curled fingers
            for (var f = 0; f < 4; f++)
            {
                var x = -0.030f + f * 0.020f;
                var len = f == 1 || f == 2 ? 0.082f : 0.070f;
                var mid = new Vector3(x, 0.002f, 0.08f + len * 0.52f);
                var tip = new Vector3(x, -0.010f, 0.08f + len);
                b.AddTube(0, new Vector3(x, 0f, 0.078f), mid, 0.011f, 0.0095f, 7);
                b.AddTube(0, mid, tip, 0.0095f, 0.0075f, 7);
            }

            // Submesh 1: heavy jacket forearm sleeve & cuff.
            b.AddTube(1, new Vector3(0f, -0.01f, -0.34f), new Vector3(0f, 0f, -0.015f), 0.064f, 0.054f, 12);
            return b.ToMesh("FirstPersonArmMesh");
        }

        private static Mesh BuildBandageWrapMesh()
        {
            var b = new PropMeshBuilder();
            b.AddTube(0, new Vector3(0f, -0.005f, -0.14f), new Vector3(0f, 0f, -0.02f), 0.060f, 0.058f, 12);
            return b.ToMesh("FirstPersonBandageMesh");
        }

        private static Mesh BuildCrowbarMesh()
        {
            var b = new PropMeshBuilder();
            // Hexagonal steel shaft along Z (-0.22 to +0.46) matching MeleeSwing bladeHilt..bladeTip.
            b.AddTube(0, new Vector3(0f, 0f, -0.22f), new Vector3(0f, 0f, 0.42f), 0.016f, 0.016f, 6);
            // Gloved hand & jacket forearm gripping the crowbar shaft so the first-person silhouette feels grounded.
            b.AddTube(1, new Vector3(0.06f, -0.14f, -0.24f), new Vector3(0.01f, -0.02f, -0.02f), 0.052f, 0.044f, 10);
            b.AddBox(1, new Vector3(0f, -0.004f, 0.01f), new Vector3(0.062f, 0.058f, 0.088f));
            // Curved gooseneck hook & slotted pry claw at the tip.
            b.AddTube(1, new Vector3(0f, 0f, 0.42f), new Vector3(0f, 0.045f, 0.50f), 0.016f, 0.018f, 6);
            b.AddTube(1, new Vector3(0f, 0.045f, 0.50f), new Vector3(0f, 0.085f, 0.45f), 0.018f, 0.022f, 6, flattenY: 0.35f);
            // Flat chisel pry foot at the rear.
            b.AddBox(1, new Vector3(0f, -0.01f, -0.25f), new Vector3(0.028f, 0.008f, 0.07f));
            return b.ToMesh("Weapon_Crowbar");
        }

        private static Mesh BuildFireAxeMesh()
        {
            var b = new PropMeshBuilder();
            b.AddTube(0, new Vector3(0f, 0f, -0.26f), new Vector3(0f, 0f, 0.54f), 0.020f, 0.018f, 10, flattenY: 0.72f);
            // Flared axe cheek & cutting bit + rear pick spike.
            b.AddBox(1, new Vector3(0f, 0.04f, 0.48f), new Vector3(0.028f, 0.11f, 0.12f));
            b.AddBox(1, new Vector3(0f, 0.095f, 0.49f), new Vector3(0.012f, 0.09f, 0.16f));
            b.AddTube(1, new Vector3(0f, -0.01f, 0.48f), new Vector3(0f, -0.11f, 0.47f), 0.018f, 0.004f, 6);
            return b.ToMesh("Weapon_FireAxe");
        }

        private static Mesh BuildHatchetMesh()
        {
            var b = new PropMeshBuilder();
            b.AddTube(0, new Vector3(0f, 0f, -0.16f), new Vector3(0f, 0f, 0.36f), 0.018f, 0.016f, 10, flattenY: 0.70f);
            b.AddBox(1, new Vector3(0f, 0.045f, 0.31f), new Vector3(0.022f, 0.10f, 0.10f));
            b.AddBox(1, new Vector3(0f, 0.085f, 0.32f), new Vector3(0.008f, 0.06f, 0.13f));
            return b.ToMesh("Weapon_Hatchet");
        }

        private static Mesh BuildBaseballBatMesh()
        {
            var b = new PropMeshBuilder();
            b.AddTube(0, new Vector3(0f, 0f, -0.24f), new Vector3(0f, 0f, -0.21f), 0.028f, 0.028f, 12); // Pommel knob
            b.AddTube(0, new Vector3(0f, 0f, -0.21f), new Vector3(0f, 0f, 0.12f), 0.016f, 0.020f, 12);  // Grip
            b.AddTube(0, new Vector3(0f, 0f, 0.12f), new Vector3(0f, 0f, 0.56f), 0.020f, 0.036f, 12);   // Barrel
            return b.ToMesh("Weapon_BaseballBat");
        }

        private static Mesh BuildKitchenKnifeMesh()
        {
            var b = new PropMeshBuilder();
            b.AddBox(0, new Vector3(0f, 0f, -0.08f), new Vector3(0.022f, 0.030f, 0.14f));
            b.AddBox(1, new Vector3(0f, 0.005f, 0.11f), new Vector3(0.004f, 0.040f, 0.24f));
            return b.ToMesh("Weapon_KitchenKnife");
        }

        private static Mesh BuildSledgehammerMesh()
        {
            var b = new PropMeshBuilder();
            b.AddTube(0, new Vector3(0f, 0f, -0.28f), new Vector3(0f, 0f, 0.54f), 0.021f, 0.020f, 10);
            b.AddTube(1, new Vector3(0f, -0.09f, 0.50f), new Vector3(0f, 0.09f, 0.50f), 0.048f, 0.048f, 8);
            return b.ToMesh("Weapon_Sledgehammer");
        }

        private static Mesh BuildPitchforkMesh()
        {
            var b = new PropMeshBuilder();
            b.AddTube(0, new Vector3(0f, 0f, -0.35f), new Vector3(0f, 0f, 0.65f), 0.018f, 0.017f, 10);
            b.AddBox(1, new Vector3(0f, 0f, 0.66f), new Vector3(0.22f, 0.016f, 0.020f));
            for (var t = 0; t < 4; t++)
            {
                var x = -0.09f + t * 0.06f;
                b.AddTube(1, new Vector3(x, 0f, 0.66f), new Vector3(x, 0.015f, 0.94f), 0.006f, 0.002f, 6);
            }

            return b.ToMesh("Weapon_Pitchfork");
        }

        private static Mesh BuildSpearMesh()
        {
            var b = new PropMeshBuilder();
            b.AddTube(0, new Vector3(0f, 0f, -0.35f), new Vector3(0f, 0f, 0.76f), 0.017f, 0.015f, 10);
            b.AddTube(1, new Vector3(0f, 0f, 0.74f), new Vector3(0f, 0f, 0.98f), 0.020f, 0.002f, 6, flattenY: 0.25f);
            return b.ToMesh("Weapon_Spear");
        }

        private static Mesh BuildShotgunMesh()
        {
            var b = new PropMeshBuilder();
            // Wooden stock & fore-end pump.
            b.AddBox(0, new Vector3(0f, -0.03f, -0.18f), new Vector3(0.042f, 0.095f, 0.28f));
            b.AddTube(0, new Vector3(0f, -0.018f, 0.16f), new Vector3(0f, -0.018f, 0.40f), 0.024f, 0.024f, 10);
            // Steel receiver, barrel & magazine tube.
            b.AddBox(1, new Vector3(0f, 0.01f, 0.04f), new Vector3(0.044f, 0.068f, 0.20f));
            b.AddTube(1, new Vector3(0f, 0.028f, 0.14f), new Vector3(0f, 0.028f, 0.68f), 0.013f, 0.013f, 10);
            b.AddTube(1, new Vector3(0f, 0.004f, 0.14f), new Vector3(0f, 0.004f, 0.56f), 0.011f, 0.011f, 10);
            return b.ToMesh("Weapon_Shotgun");
        }

        private static Mesh BuildAntifungalVialMesh()
        {
            var b = new PropMeshBuilder();
            // Amber glass vial body + neck + crimped aluminium cap.
            b.AddTube(0, new Vector3(0f, 0f, 0f), new Vector3(0f, 0.085f, 0f), 0.024f, 0.024f, 12);
            b.AddTube(0, new Vector3(0f, 0.085f, 0f), new Vector3(0f, 0.105f, 0f), 0.024f, 0.013f, 12);
            b.AddTube(1, new Vector3(0f, 0.105f, 0f), new Vector3(0f, 0.125f, 0f), 0.015f, 0.015f, 12);
            return b.ToMesh("AntifungalVialMesh");
        }

        private static Mesh BuildBarricadePlankMesh()
        {
            var b = new PropMeshBuilder();
            b.AddBox(0, Vector3.zero, new Vector3(1.28f, 0.17f, 0.035f));
            // Four iron nail heads at the ends.
            b.AddBox(1, new Vector3(-0.54f, 0.04f, 0f), new Vector3(0.02f, 0.02f, 0.048f));
            b.AddBox(1, new Vector3(-0.52f, -0.04f, 0f), new Vector3(0.02f, 0.02f, 0.048f));
            b.AddBox(1, new Vector3(0.54f, 0.04f, 0f), new Vector3(0.02f, 0.02f, 0.048f));
            b.AddBox(1, new Vector3(0.52f, -0.04f, 0f), new Vector3(0.02f, 0.02f, 0.048f));
            return b.ToMesh("BarricadePlankMesh");
        }

        private static void SaveMesh(Mesh mesh, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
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
            }
            else
            {
                AssetDatabase.CreateAsset(mesh, path);
            }
        }

        private sealed class PropMeshBuilder
        {
            private readonly List<Vector3> _verts = new List<Vector3>();
            private readonly List<Vector3> _normals = new List<Vector3>();
            private readonly List<Vector2> _uvs = new List<Vector2>();
            private readonly List<Color> _colors = new List<Color>();
            private readonly List<int>[] _subTris = { new List<int>(), new List<int>() };

            public void AddTube(
                int submesh,
                Vector3 a,
                Vector3 b,
                float radiusA,
                float radiusB,
                int sides,
                float flattenY = 1f)
            {
                var axis = b - a;
                var len = axis.magnitude;
                var fwd = len > 1e-5f ? axis / len : Vector3.forward;
                var up = Mathf.Abs(Vector3.Dot(fwd, Vector3.up)) < 0.92f ? Vector3.up : Vector3.right;
                var right = Vector3.Cross(up, fwd).normalized;
                var orthoUp = Vector3.Cross(fwd, right).normalized;

                var startIdx = _verts.Count;
                for (var ring = 0; ring <= 1; ring++)
                {
                    var p = ring == 0 ? a : b;
                    var rad = ring == 0 ? radiusA : radiusB;

                    for (var s = 0; s <= sides; s++)
                    {
                        var u = s / (float)sides;
                        var ang = u * Mathf.PI * 2f;
                        var offset = right * (Mathf.Cos(ang) * rad) + orthoUp * (Mathf.Sin(ang) * rad * flattenY);
                        _verts.Add(p + offset);
                        _normals.Add(offset.sqrMagnitude > 1e-7f ? offset.normalized : orthoUp);
                        _uvs.Add(new Vector2(u, ring));
                        _colors.Add(Color.white);
                    }
                }

                var tris = _subTris[Mathf.Clamp(submesh, 0, 1)];
                var stride = sides + 1;
                for (var s = 0; s < sides; s++)
                {
                    var i0 = startIdx + s;
                    var i1 = i0 + 1;
                    var i2 = i0 + stride;
                    var i3 = i2 + 1;

                    tris.Add(i0);
                    tris.Add(i2);
                    tris.Add(i1);

                    tris.Add(i1);
                    tris.Add(i2);
                    tris.Add(i3);
                }

                // End caps
                AddDiscCap(tris, a, -fwd, right, orthoUp, radiusA, sides, flattenY);
                AddDiscCap(tris, b, fwd, right, orthoUp, radiusB, sides, flattenY);
            }

            public void AddBox(int submesh, Vector3 centre, Vector3 size)
            {
                var h = size * 0.5f;
                var tris = _subTris[Mathf.Clamp(submesh, 0, 1)];

                AddQuad(tris, centre + new Vector3(-h.x, -h.y, h.z), centre + new Vector3(h.x, -h.y, h.z),
                    centre + new Vector3(h.x, h.y, h.z), centre + new Vector3(-h.x, h.y, h.z), Vector3.forward);
                AddQuad(tris, centre + new Vector3(h.x, -h.y, -h.z), centre + new Vector3(-h.x, -h.y, -h.z),
                    centre + new Vector3(-h.x, h.y, -h.z), centre + new Vector3(h.x, h.y, -h.z), Vector3.back);
                AddQuad(tris, centre + new Vector3(-h.x, h.y, h.z), centre + new Vector3(h.x, h.y, h.z),
                    centre + new Vector3(h.x, h.y, -h.z), centre + new Vector3(-h.x, h.y, -h.z), Vector3.up);
                AddQuad(tris, centre + new Vector3(-h.x, -h.y, -h.z), centre + new Vector3(h.x, -h.y, -h.z),
                    centre + new Vector3(h.x, -h.y, h.z), centre + new Vector3(-h.x, -h.y, h.z), Vector3.down);
                AddQuad(tris, centre + new Vector3(h.x, -h.y, h.z), centre + new Vector3(h.x, -h.y, -h.z),
                    centre + new Vector3(h.x, h.y, -h.z), centre + new Vector3(h.x, h.y, h.z), Vector3.right);
                AddQuad(tris, centre + new Vector3(-h.x, -h.y, -h.z), centre + new Vector3(-h.x, -h.y, h.z),
                    centre + new Vector3(-h.x, h.y, h.z), centre + new Vector3(-h.x, h.y, -h.z), Vector3.left);
            }

            private void AddDiscCap(
                List<int> tris, Vector3 centre, Vector3 normal, Vector3 right, Vector3 up, float rad, int sides, float flattenY)
            {
                var cIdx = _verts.Count;
                _verts.Add(centre);
                _normals.Add(normal);
                _uvs.Add(new Vector2(0.5f, 0.5f));
                _colors.Add(Color.white);

                for (var s = 0; s <= sides; s++)
                {
                    var ang = (s / (float)sides) * Mathf.PI * 2f;
                    var offset = right * (Mathf.Cos(ang) * rad) + up * (Mathf.Sin(ang) * rad * flattenY);
                    _verts.Add(centre + offset);
                    _normals.Add(normal);
                    _uvs.Add(new Vector2(0.5f + Mathf.Cos(ang) * 0.5f, 0.5f + Mathf.Sin(ang) * 0.5f));
                    _colors.Add(Color.white);
                }

                var flip = Vector3.Dot(Vector3.Cross(right, up), normal) < 0f;
                for (var s = 0; s < sides; s++)
                {
                    tris.Add(cIdx);
                    tris.Add(cIdx + 1 + (flip ? s + 1 : s));
                    tris.Add(cIdx + 1 + (flip ? s : s + 1));
                }
            }

            private void AddQuad(List<int> tris, Vector3 v0, Vector3 v1, Vector3 v2, Vector3 v3, Vector3 normal)
            {
                var idx = _verts.Count;
                _verts.Add(v0); _verts.Add(v1); _verts.Add(v2); _verts.Add(v3);
                _normals.Add(normal); _normals.Add(normal); _normals.Add(normal); _normals.Add(normal);
                _uvs.Add(new Vector2(0f, 0f)); _uvs.Add(new Vector2(1f, 0f));
                _uvs.Add(new Vector2(1f, 1f)); _uvs.Add(new Vector2(0f, 1f));
                _colors.Add(Color.white); _colors.Add(Color.white); _colors.Add(Color.white); _colors.Add(Color.white);

                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_verts);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                mesh.SetColors(_colors);

                if (_subTris[1].Count > 0)
                {
                    mesh.subMeshCount = 2;
                    mesh.SetTriangles(_subTris[0], 0);
                    mesh.SetTriangles(_subTris[1], 1);
                }
                else
                {
                    mesh.subMeshCount = 1;
                    mesh.SetTriangles(_subTris[0], 0);
                }

                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
