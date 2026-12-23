using System.Collections.Generic;
using System.IO;
using System.Linq;
using Coldfall.Presentation;
using Coldfall.Sim;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Coldfall.Editor.Art
{
    /// <summary>
    /// Integrates the licensed CC0 asset set fetched by <c>Tools/fetch_licensed_assets.ps1</c>
    /// (see CREDITS.md and docs/07-art-direction.md, 7.12):
    /// <list type="bullet">
    /// <item>Poly Haven PBR albedo + normal textures, luminance-clamped to 20-70% (7.1 Law 1) and bound to the
    /// Coldfall world materials using object-space metric triplanar mapping on <c>SeasonTrimLit</c>.</item>
    /// <item>Quaternius town buildings re-materialled to Coldfall materials as sealed shell prefabs.</item>
    /// <item>Poly Haven / Quaternius hero weapons fitted into the existing weapon prefabs (GUIDs preserved).</item>
    /// <item>The Quaternius rigged, animated zombie re-materialled onto <c>ZombieFungalLit</c> inside <c>Zombie.prefab</c>.</item>
    /// </list>
    /// </summary>
    public static class LicensedAssetIntegrator
    {
        public const string LicensedDir = "Assets/Art/Licensed";
        public const string PbrDir = "Assets/Art/Textures/PBR";
        public const string RawTexturesDir = "Library/ColdfallLicensedRaw/Textures";
        public const string TownPrefabDir = "Assets/Art/Prefabs/Valley/Town";
        public const string ZombieLicensedDir = "Assets/Art/Characters/Zombie/Licensed";
        public const string ZombieModelPath = LicensedDir + "/Bachosoft/Characters/BachosoftZombie.glb";
        public const string ModelChildName = "LicensedModel";

        private struct PbrBinding
        {
            public string TextureId;
            public string Material;
            public float TileMetres;
            public Color Tint;
            public float Smoothness;
            public float SnowReceive;
            public float BumpScale;

            public PbrBinding(string id, string mat, float tile, Color tint, float smooth, float snow, float bump)
            {
                TextureId = id;
                Material = mat;
                TileMetres = tile;
                Tint = tint;
                Smoothness = smooth;
                SnowReceive = snow;
                BumpScale = bump;
            }
        }

        private static readonly PbrBinding[] Bindings =
        {
            new PbrBinding("brown_mud_leaves_01", "Mat_AutumnGround", 3.5f, new Color(0.92f, 0.90f, 0.86f), 0.12f, 1f, 1.1f),
            new PbrBinding("asphalt_02", "Mat_WetAsphalt", 4.0f, new Color(0.86f, 0.87f, 0.88f), 0.30f, 1f, 0.9f),
            new PbrBinding("weathered_plank_siding", "Mat_TrimSiding", 2.4f, new Color(0.88f, 0.90f, 0.88f), 0.14f, 0.45f, 1.0f),
            new PbrBinding("weathered_brown_planks", "Mat_TrimWood", 2.0f, new Color(0.95f, 0.92f, 0.88f), 0.14f, 1f, 1.0f),
            new PbrBinding("concrete_layers_02", "Mat_TrimConcrete", 3.0f, new Color(0.92f, 0.92f, 0.92f), 0.10f, 1f, 0.9f),
            new PbrBinding("rusty_metal_02", "Mat_TrimRust", 2.0f, new Color(0.68f, 0.62f, 0.58f), 0.22f, 0.9f, 0.85f),
            new PbrBinding("bark_brown_02", "Mat_TrimBark", 1.5f, new Color(0.95f, 0.92f, 0.90f), 0.08f, 0.85f, 1.2f),
            new PbrBinding("corrugated_iron_02", "Mat_CorrugatedMetal", 2.0f, new Color(0.88f, 0.90f, 0.92f), 0.30f, 0.85f, 1.0f),
            new PbrBinding("concrete_layers_02", "Mat_TrimMetal", 2.5f, new Color(0.76f, 0.80f, 0.84f), 0.38f, 0.85f, 0.35f),
            new PbrBinding("roof_slates_02", "Mat_Roof", 2.5f, new Color(0.82f, 0.84f, 0.86f), 0.16f, 1f, 1.1f),
            new PbrBinding("red_brick_03", "Mat_Brick", 2.5f, new Color(0.86f, 0.80f, 0.78f), 0.10f, 0.6f, 1.0f),
            new PbrBinding("weathered_plank_siding", "Mat_PaintedTrim", 1.6f, new Color(1.15f, 1.15f, 1.12f), 0.16f, 0.6f, 0.6f),
            new PbrBinding("weathered_brown_planks", "Mat_DarkTrim", 1.6f, new Color(0.55f, 0.52f, 0.50f), 0.14f, 0.6f, 0.8f),
        };

        [MenuItem("Coldfall/Setup/Integrate licensed CC0 models and PBR textures")]
        public static void IntegrateAll()
        {
            AssetDatabase.Refresh();
            ProcessPbrTextures();
            BindWorldMaterials();
            BuildTownBuildingPrefabs();
            IntegrateWeapons();
            IntegrateZombie();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Coldfall: licensed CC0 models and PBR textures integrated.");
        }

        /// <summary>Runs the integration only when the zombie prefab is not yet wired to the licensed model.</summary>
        public static void EnsureIntegrated()
        {
            var zombie = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Zombie.prefab");
            var weapon = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/Weapon_Crowbar.prefab");
            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ZombieLicensedDir}/zombie_atlas_coldfall.png");
            if (zombie == null || zombie.GetComponent<ZombieModelAnimator>() == null ||
                atlas == null ||
                weapon == null || weapon.transform.Find(ModelChildName) == null ||
                AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Materials/Mat_Roof.mat") == null)
            {
                IntegrateAll();
            }
        }

        // ------------------------------------------------------------------ textures & materials

        private static void ProcessPbrTextures()
        {
            Directory.CreateDirectory(PbrDir);
            var ids = Bindings.Select(b => b.TextureId).Distinct().ToArray();
            var wrote = false;

            foreach (var id in ids)
            {
                var albedoPath = $"{PbrDir}/{id}_albedo.jpg";
                var normalPath = $"{PbrDir}/{id}_normal.jpg";
                var rawDiff = Path.Combine(RawTexturesDir, $"{id}_diff.jpg");
                var rawNor = Path.Combine(RawTexturesDir, $"{id}_nor.jpg");

                if (!File.Exists(albedoPath) && File.Exists(rawDiff))
                {
                    var tex = new Texture2D(2, 2, TextureFormat.RGB24, mipChain: false);
                    tex.LoadImage(File.ReadAllBytes(rawDiff));
                    var px = tex.GetPixels32();
                    for (var i = 0; i < px.Length; i++)
                    {
                        var c = new float3(px[i].r, px[i].g, px[i].b) / 255f;
                        var clamped = ColdfallPalette.ClampAlbedoLuminance(c);
                        px[i] = new Color32(
                            (byte)Mathf.RoundToInt(math.saturate(clamped.x) * 255f),
                            (byte)Mathf.RoundToInt(math.saturate(clamped.y) * 255f),
                            (byte)Mathf.RoundToInt(math.saturate(clamped.z) * 255f),
                            255);
                    }

                    tex.SetPixels32(px);
                    tex.Apply();
                    File.WriteAllBytes(albedoPath, tex.EncodeToJPG(90));
                    Object.DestroyImmediate(tex);
                    wrote = true;
                }

                if (!File.Exists(normalPath) && File.Exists(rawNor))
                {
                    File.Copy(rawNor, normalPath);
                    wrote = true;
                }
            }

            if (wrote)
            {
                AssetDatabase.Refresh();
            }

            foreach (var id in ids)
            {
                ConfigureTextureImporter($"{PbrDir}/{id}_albedo.jpg", normalMap: false);
                ConfigureTextureImporter($"{PbrDir}/{id}_normal.jpg", normalMap: true);
            }
        }

        private static void ConfigureTextureImporter(string path, bool normalMap)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter ti)
            {
                return;
            }

            var dirty = false;
            var wantType = normalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (ti.textureType != wantType) { ti.textureType = wantType; dirty = true; }
            if (ti.sRGBTexture == normalMap) { ti.sRGBTexture = !normalMap; dirty = true; }
            if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; dirty = true; }
            if (ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; dirty = true; }
            if (ti.anisoLevel != 4) { ti.anisoLevel = 4; dirty = true; }
            if (dirty)
            {
                ti.SaveAndReimport();
            }
        }

        private static void BindWorldMaterials()
        {
            var shader = Shader.Find("Coldfall/SeasonTrimLit");
            foreach (var b in Bindings)
            {
                var mat = EnsureMaterial(b.Material, shader);
                var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrDir}/{b.TextureId}_albedo.jpg");
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{PbrDir}/{b.TextureId}_normal.jpg");
                if (albedo == null)
                {
                    Debug.LogWarning($"Coldfall: missing PBR albedo for {b.TextureId}; run Tools/fetch_licensed_assets.ps1");
                    continue;
                }

                mat.shader = shader;
                mat.SetTexture("_BaseMap", albedo);
                if (normal != null) mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", b.BumpScale);
                mat.SetFloat("_Triplanar", 1f);
                mat.SetFloat("_TileMetres", b.TileMetres);
                mat.SetColor("_BaseColor", b.Tint);
                mat.SetFloat("_Smoothness", b.Smoothness);
                mat.SetFloat("_SnowReceive", b.SnowReceive);
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }

            var glass = EnsureMaterial("Mat_WindowGlass", shader);
            glass.SetTexture("_BaseMap", Texture2D.whiteTexture);
            glass.SetColor("_BaseColor", new Color(0.21f, 0.24f, 0.27f));
            glass.SetFloat("_Smoothness", 0.78f);
            glass.SetFloat("_SnowReceive", 0f);
            glass.SetFloat("_Triplanar", 0f);
            EditorUtility.SetDirty(glass);
        }

        private static Material EnsureMaterial(string name, Shader shader)
        {
            var path = $"{ColdfallMaterialLibraryBuilder.MaterialsDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(mat, path);
            }

            return mat;
        }

        private static Material Mat(string name) => ColdfallMaterialLibraryBuilder.LoadMaterial(name);

        // ------------------------------------------------------------------ town buildings

        /// <summary>Paths of the generated town building prefabs, in a stable order.</summary>
        public static string[] TownBuildingPrefabPaths()
        {
            if (!Directory.Exists(TownPrefabDir))
            {
                return new string[0];
            }

            return Directory.GetFiles(TownPrefabDir, "*.prefab")
                .Select(p => p.Replace('\\', '/'))
                .OrderBy(p => p)
                .ToArray();
        }

        private static void BuildTownBuildingPrefabs()
        {
            Directory.CreateDirectory(TownPrefabDir);
            var dir = $"{LicensedDir}/Quaternius/Buildings";
            if (!Directory.Exists(dir))
            {
                return;
            }

            foreach (var file in Directory.GetFiles(dir, "*.glb"))
            {
                var path = file.Replace('\\', '/');
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (src == null)
                {
                    continue;
                }

                var baseName = Path.GetFileNameWithoutExtension(path).Replace("_Mat", string.Empty);
                var root = new GameObject($"Town_{baseName}");
                var model = Object.Instantiate(src, root.transform);
                model.name = ModelChildName;
                StripColliders(model);

                foreach (var r in model.GetComponentsInChildren<Renderer>())
                {
                    var mats = r.sharedMaterials;
                    for (var m = 0; m < mats.Length; m++)
                    {
                        mats[m] = MapBuildingMaterial(mats[m] != null ? mats[m].name : string.Empty);
                    }

                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    if (r is SkinnedMeshRenderer smr)
                    {
                        smr.updateWhenOffscreen = false;
                    }
                }

                // Fit: footprint ~ 10-12 m, ground at y = 0, centred on the root.
                var b = LocalBounds(root.transform, model);
                var storeys = baseName.StartsWith("2Story") ? 2 : 1;
                var targetFootprint = storeys == 2 ? 11.5f : 10f;
                var scale = targetFootprint / Mathf.Max(0.01f, Mathf.Max(b.size.x, b.size.z));
                model.transform.localScale *= scale;
                b = LocalBounds(root.transform, model);
                model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
                b = LocalBounds(root.transform, model);

                var col = root.AddComponent<BoxCollider>();
                col.center = b.center;
                col.size = b.size;
                SetStaticRecursive(root);

                PrefabUtility.SaveAsPrefabAsset(root, $"{TownPrefabDir}/Town_{baseName}.prefab");
                Object.DestroyImmediate(root);
            }
        }

        private static Material MapBuildingMaterial(string gltfName)
        {
            var n = gltfName.ToLowerInvariant();
            if (n.Contains("roof")) return Mat("Mat_Roof");
            if (n.Contains("brick")) return Mat("Mat_Brick");
            if (n.Contains("glass") || n.Contains("light")) return Mat("Mat_WindowGlass");
            if (n.Contains("darkwood") || n == "dark" || n.StartsWith("dark")) return Mat("Mat_DarkTrim");
            if (n.Contains("wood")) return Mat("Mat_TrimWood");
            if (n.Contains("white")) return Mat("Mat_PaintedTrim");
            if (n.Contains("metal")) return Mat("Mat_CorrugatedMetal");
            return Mat("Mat_TrimSiding");
        }

        // ------------------------------------------------------------------ weapons

        private static void IntegrateWeapons()
        {
            var map = new (string prefab, string source)[]
            {
                ("Weapon_Crowbar", $"{LicensedDir}/PolyHaven/Models/crowbar_01/crowbar_01.gltf"),
                ("Weapon_Hatchet", $"{LicensedDir}/PolyHaven/Models/hatchet/hatchet.gltf"),
                ("Weapon_Sledgehammer", $"{LicensedDir}/PolyHaven/Models/sledgehammer_01/sledgehammer_01.gltf"),
                ("Weapon_FireAxe", $"{LicensedDir}/PolyHaven/Models/wooden_axe/wooden_axe.gltf"),
                ("Weapon_Shotgun", $"{LicensedDir}/Quaternius/Survival/Shotgun_1.glb"),
                ("Weapon_KitchenKnife", $"{LicensedDir}/Quaternius/Survival/Knife.glb"),
            };

            foreach (var (prefab, source) in map)
            {
                var prefabPath = $"{FirstPersonAndWeaponAssetBuilder.ItemPrefabsFolder}/{prefab}.prefab";
                var src = AssetDatabase.LoadAssetAtPath<GameObject>(source);
                if (src == null || AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
                {
                    Debug.LogWarning($"Coldfall: cannot integrate {prefab} (source {source} missing)");
                    continue;
                }

                var contents = PrefabUtility.LoadPrefabContents(prefabPath);
                try
                {
                    var old = contents.transform.Find(ModelChildName);
                    if (old != null) Object.DestroyImmediate(old.gameObject);

                    var mf = contents.GetComponent<MeshFilter>();
                    var targetBounds = mf != null && mf.sharedMesh != null
                        ? mf.sharedMesh.bounds
                        : new Bounds(new Vector3(0f, 0f, 0.12f), new Vector3(0.05f, 0.05f, 0.7f));

                    if (contents.TryGetComponent<MeshRenderer>(out var mr))
                    {
                        mr.enabled = false;
                    }

                    var model = Object.Instantiate(src, contents.transform);
                    model.name = ModelChildName;
                    StripColliders(model);
                    FitLongestAxisToZ(contents.transform, model, targetBounds);
                    var finalBounds = LocalBounds(contents.transform, model);
                    Debug.Log($"Coldfall weapon fit {prefab}: target={targetBounds.size} final={finalBounds.size} center={finalBounds.center}");

                    foreach (var r in model.GetComponentsInChildren<Renderer>())
                    {
                        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }

                    PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }
        }

        private static void FitLongestAxisToZ(Transform root, GameObject model, Bounds target)
        {
            var b = LocalBounds(root, model);
            if (b.size.x >= b.size.y && b.size.x >= b.size.z)
            {
                model.transform.localRotation = Quaternion.Euler(0f, 90f, 0f) * model.transform.localRotation;
            }
            else if (b.size.y >= b.size.x && b.size.y >= b.size.z)
            {
                // Rotate +Y tip towards +Z forward (handle at -Z, hook/head at +Z).
                model.transform.localRotation = Quaternion.Euler(90f, 0f, 0f) * model.transform.localRotation;
            }

            b = LocalBounds(root, model);
            var targetLength = Mathf.Max(target.size.z, 0.05f);
            model.transform.localScale *= targetLength / Mathf.Max(0.001f, b.size.z);
            b = LocalBounds(root, model);
            model.transform.localPosition += target.center - b.center;
        }

        // ------------------------------------------------------------------ zombie

        private static void IntegrateZombie()
        {
            const string zombiePrefabPath = "Assets/Art/Prefabs/Zombie.prefab";
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(ZombieModelPath);
            if (src == null || AssetDatabase.LoadAssetAtPath<GameObject>(zombiePrefabPath) == null)
            {
                Debug.LogWarning("Coldfall: licensed zombie model or Zombie.prefab missing");
                return;
            }

            Directory.CreateDirectory(ZombieLicensedDir);
            var clothMats = BuildZombieMaterials(src);
            var clips = FindZombieClips();

            var contents = PrefabUtility.LoadPrefabContents(zombiePrefabPath);
            try
            {
                var old = contents.transform.Find(ModelChildName);
                if (old != null) Object.DestroyImmediate(old.gameObject);

                // Hide the hand-authored mannequin renderers but keep them (tests & ZombieVisualView bindings).
                foreach (var r in contents.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is SkinnedMeshRenderer || r is MeshRenderer)
                    {
                        r.enabled = false;
                    }
                }

                var model = Object.Instantiate(src, contents.transform);
                model.name = ModelChildName;
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                StripColliders(model);

                var b = LocalBounds(contents.transform, model);
                model.transform.localScale *= 1.78f / Mathf.Max(0.01f, b.size.y);
                b = LocalBounds(contents.transform, model);
                model.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);

                var renderers = model.GetComponentsInChildren<SkinnedMeshRenderer>(true).Cast<Renderer>().ToArray();
                foreach (var r in renderers)
                {
                    var mats = r.sharedMaterials;
                    for (var m = 0; m < mats.Length; m++) mats[m] = clothMats[1];
                    r.sharedMaterials = mats;
                    if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
                }

                if (!contents.TryGetComponent<ZombieModelAnimator>(out var zma))
                {
                    zma = contents.AddComponent<ZombieModelAnimator>();
                }

                zma.Configure(model.transform, clips, renderers, clothMats);
                zma.Sample(ZombieModelClip.Idle, 0f);
                PrefabUtility.SaveAsPrefabAsset(contents, zombiePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static AnimationClip[] FindZombieClips()
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(ZombieModelPath)
                .OfType<AnimationClip>()
                .Where(c => !c.name.StartsWith("__preview__"))
                .ToArray();

            AnimationClip Pick(string n) =>
                all.FirstOrDefault(c => c.name == n) ??
                all.FirstOrDefault(c => c.name.EndsWith("|" + n)) ??
                all.FirstOrDefault(c => c.name.ToLowerInvariant().Contains(n.ToLowerInvariant()));

            var result = new[]
            {
                Pick("Idle"),
                Pick("Walk"),
                Pick("Walk2") ?? Pick("Running_Crawl") ?? Pick("Run"),
                Pick("Crawl"),
                Pick("Attack") ?? Pick("Punch"),
                Pick("Hit_reaction") ?? Pick("HitReact") ?? Pick("Scream"),
                Pick("Die") ?? Pick("Death"),
            };

            Debug.Log("Coldfall: licensed zombie clips = " + string.Join(", ", result.Select(c => c != null ? c.name : "<missing>")) +
                      $" (of {all.Length} imported)");
            return result;
        }

        private static Material[] BuildZombieMaterials(GameObject src)
        {
            var atlasPath = $"{ZombieLicensedDir}/zombie_atlas_coldfall.png";
            if (!File.Exists(atlasPath))
            {
                var srcTex = src.GetComponentsInChildren<Renderer>(true)
                    .SelectMany(r => r.sharedMaterials)
                    .Where(m => m != null)
                    .Select(m => m.mainTexture ?? (m.HasProperty("baseColorTexture") ? m.GetTexture("baseColorTexture") : null))
                    .FirstOrDefault(t => t != null);

                var readable = ReadableCopy(srcTex, 512);
                var px = readable.GetPixels32();
                for (var i = 0; i < px.Length; i++)
                {
                    var c = new float3(px[i].r, px[i].g, px[i].b) / 255f;
                    var grey = math.dot(c, new float3(0.299f, 0.587f, 0.114f));
                    // Desaturate strongly towards cold grey-olive corpse tones (docs/07, 7.2 palette).
                    var corpse = math.lerp(c, new float3(grey * 0.94f, grey * 0.96f, grey * 0.89f), 0.72f);
                    corpse = ColdfallPalette.ClampAlbedoLuminance(corpse);
                    px[i] = new Color32(
                        (byte)Mathf.RoundToInt(math.saturate(corpse.x) * 255f),
                        (byte)Mathf.RoundToInt(math.saturate(corpse.y) * 255f),
                        (byte)Mathf.RoundToInt(math.saturate(corpse.z) * 255f),
                        255);
                }

                readable.SetPixels32(px);
                readable.Apply();
                File.WriteAllBytes(atlasPath, readable.EncodeToPNG());
                Object.DestroyImmediate(readable);
                AssetDatabase.ImportAsset(atlasPath);
                if (AssetImporter.GetAtPath(atlasPath) is TextureImporter ti)
                {
                    ti.filterMode = FilterMode.Bilinear;
                    ti.mipmapEnabled = false;
                    ti.wrapMode = TextureWrapMode.Clamp;
                    ti.SaveAndReimport();
                }
            }

            var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(atlasPath);
            var spore = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ColdfallMaterialLibraryBuilder.TexturesDir}/fungal_spore.png");
            var shader = Shader.Find("Coldfall/ZombieFungalLit");
            var names = new[] { "Work", "Casual", "Outdoor", "Uniform" };
            var tints = new[]
            {
                new Color(0.86f, 0.90f, 1.00f),
                new Color(1.00f, 0.92f, 0.86f),
                new Color(0.90f, 0.98f, 0.84f),
                new Color(0.82f, 0.86f, 0.98f),
            };

            var mats = new Material[4];
            for (var i = 0; i < 4; i++)
            {
                var path = $"{ZombieLicensedDir}/Mat_LicensedZombie_{names[i]}.mat";
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    m = new Material(shader) { name = $"Mat_LicensedZombie_{names[i]}" };
                    AssetDatabase.CreateAsset(m, path);
                }

                m.shader = shader;
                m.SetTexture("_BaseMap", atlas);
                if (spore != null) m.SetTexture("_SporeMap", spore);
                m.SetColor("_BaseColor", tints[i]);
                m.SetFloat("_Smoothness", 0.12f);
                m.SetFloat("_BloodStain", 0.35f);
                m.enableInstancing = true;
                EditorUtility.SetDirty(m);
                mats[i] = m;
            }

            return mats;
        }

        private static Texture2D ReadableCopy(Texture src, int fallbackSize)
        {
            var w = src != null ? src.width : fallbackSize;
            var h = src != null ? src.height : fallbackSize;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            if (src != null)
            {
                Graphics.Blit(src, rt);
            }
            else
            {
                RenderTexture.active = rt;
                GL.Clear(true, true, new Color(0.45f, 0.44f, 0.40f));
            }

            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            return tex;
        }

        // ------------------------------------------------------------------ helpers

        private static void StripColliders(GameObject go)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
            {
                Object.DestroyImmediate(c);
            }
        }

        private static void SetStaticRecursive(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.isStatic = true;
            }
        }

        /// <summary>Combined renderer bounds of <paramref name="model"/> expressed in <paramref name="root"/> local space.</summary>
        public static Bounds LocalBounds(Transform root, GameObject model)
        {
            var has = false;
            var result = new Bounds();
            var toRoot = root.worldToLocalMatrix;

            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                Mesh mesh = null;
                if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
                else if (r.TryGetComponent<MeshFilter>(out var mf)) mesh = mf.sharedMesh;
                if (mesh == null) continue;

                var m = toRoot * r.transform.localToWorldMatrix;
                var mb = mesh.bounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = mb.center + Vector3.Scale(mb.extents, new Vector3(
                        (i & 1) == 0 ? -1f : 1f,
                        (i & 2) == 0 ? -1f : 1f,
                        (i & 4) == 0 ? -1f : 1f));
                    var p = m.MultiplyPoint3x4(corner);
                    if (!has)
                    {
                        result = new Bounds(p, Vector3.zero);
                        has = true;
                    }
                    else
                    {
                        result.Encapsulate(p);
                    }
                }
            }

            return has ? result : new Bounds(Vector3.zero, Vector3.one * 0.1f);
        }
    }
}
