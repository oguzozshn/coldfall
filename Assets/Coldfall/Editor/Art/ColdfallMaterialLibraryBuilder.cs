using System.IO;
using Coldfall.Sim;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Coldfall.Editor.Art
{
    /// <summary>
    /// Builds Coldfall's three master trim sheets (<c>trim_wood</c>, <c>trim_metal</c>,
    /// <c>trim_concrete</c>), ground and fungal spore maps, and the palette-locked URP material
    /// library of docs/07-art-direction.md, 7.1, 7.2, 7.8 and 7.9.
    /// <para>
    /// Every pixel of every opaque albedo texture is passed through
    /// <see cref="ColdfallPalette.ClampAlbedoLuminance"/> so Law 1 (20-70% luminance, zero pure
    /// black or white) holds by construction.
    /// </para>
    /// </summary>
    public static class ColdfallMaterialLibraryBuilder
    {
        public const string TexturesDir = "Assets/Art/Textures";
        public const string MaterialsDir = "Assets/Art/Materials";

        [MenuItem("Coldfall/Setup/Build trim sheets and material library")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(TexturesDir);
            Directory.CreateDirectory(MaterialsDir);

            var texWood = WriteTrimTexture("trim_wood.png", 512, BuildWoodTrimPixel);
            var texMetal = WriteTrimTexture("trim_metal.png", 512, BuildMetalTrimPixel);
            var texConcrete = WriteTrimTexture("trim_concrete.png", 512, BuildConcreteTrimPixel);
            var texGround = WriteTrimTexture("ground_autumn.png", 512, BuildAutumnGroundPixel);
            var texCloth = WriteTrimTexture("cloth_weave.png", 256, BuildClothWeavePixel);
            var texSpore = WriteRawGrayscaleTexture("fungal_spore.png", 256, BuildSporeMaskPixel);

            AssetDatabase.Refresh();

            texWood = LoadTex("trim_wood.png");
            texMetal = LoadTex("trim_metal.png");
            texConcrete = LoadTex("trim_concrete.png");
            texGround = LoadTex("ground_autumn.png");
            texCloth = LoadTex("cloth_weave.png");
            texSpore = LoadTex("fungal_spore.png");

            var trimShader = Shader.Find("Coldfall/SeasonTrimLit") ?? Shader.Find("Universal Render Pipeline/Lit");
            var zombieShader = Shader.Find("Coldfall/ZombieFungalLit") ?? trimShader;
            var particleShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");

            // World and architecture materials (all clamped inside 20-70% luminance).
            SaveTrimMat("Mat_TrimWood", trimShader, texWood, new float3(0.58f, 0.50f, 0.41f), smoothness: 0.14f, snowReceive: 1f);
            SaveTrimMat("Mat_TrimSiding", trimShader, texWood, ColdfallPalette.FadedSiding, smoothness: 0.16f, snowReceive: 0.45f);
            SaveTrimMat("Mat_TrimBark", trimShader, texWood, ColdfallPalette.ClampAlbedoLuminance(ColdfallPalette.BarkAndMud * 1.35f), smoothness: 0.10f, snowReceive: 0.85f);
            SaveTrimMat("Mat_TrimMetal", trimShader, texMetal, new float3(0.46f, 0.48f, 0.50f), smoothness: 0.36f, snowReceive: 0.85f);
            SaveTrimMat("Mat_TrimRust", trimShader, texMetal, ColdfallPalette.ClampAlbedoLuminance(ColdfallPalette.MapleRust), smoothness: 0.20f, snowReceive: 0.90f);
            SaveTrimMat("Mat_TrimConcrete", trimShader, texConcrete, new float3(0.48f, 0.49f, 0.48f), smoothness: 0.12f, snowReceive: 1f);
            SaveTrimMat("Mat_WetAsphalt", trimShader, texConcrete, ColdfallPalette.ClampAlbedoLuminance(ColdfallPalette.WetAsphalt * 1.30f), smoothness: 0.32f, snowReceive: 1f);
            SaveTrimMat("Mat_AutumnGround", trimShader, texGround, ColdfallPalette.ClampAlbedoLuminance(ColdfallPalette.DeadGrass), smoothness: 0.12f, snowReceive: 1f);
            SaveTrimMat("Mat_OakFoliage", trimShader, texGround, ColdfallPalette.ClampAlbedoLuminance(ColdfallPalette.OakLeaf), smoothness: 0.10f, snowReceive: 1f);
            SaveTrimMat("Mat_PineFoliage", trimShader, texGround, ColdfallPalette.ClampAlbedoLuminance(new float3(0.24f, 0.31f, 0.24f)), smoothness: 0.10f, snowReceive: 1f);

            // First-person arms & bandage materials.
            SaveTrimMat("Mat_PlayerSkin", trimShader, texCloth, ColdfallPalette.ClampAlbedoLuminance(new float3(0.62f, 0.50f, 0.44f)), smoothness: 0.18f, snowReceive: 0f);
            SaveTrimMat("Mat_PlayerSleeve", trimShader, texCloth, ColdfallPalette.ClampAlbedoLuminance(new float3(0.32f, 0.35f, 0.33f)), smoothness: 0.12f, snowReceive: 0f);
            SaveTrimMat("Mat_BandageCloth", trimShader, texCloth, ColdfallPalette.ClampAlbedoLuminance(new float3(0.66f, 0.64f, 0.58f)), smoothness: 0.08f, snowReceive: 0f);

            // Four zombie clothing sets on Coldfall/ZombieFungalLit (docs/07, 7.9 & docs/10, M2):
            // 1. Work (denim/canvas), 2. Casual (muted flannel/grey), 3. Outdoor (olive parka), 4. Uniform (navy/utility).
            SaveZombieMat("Mat_Zombie_Work", zombieShader, texCloth, texSpore, new float3(0.34f, 0.39f, 0.44f));
            SaveZombieMat("Mat_Zombie_Casual", zombieShader, texCloth, texSpore, new float3(0.46f, 0.38f, 0.35f));
            SaveZombieMat("Mat_Zombie_Outdoor", zombieShader, texCloth, texSpore, new float3(0.35f, 0.40f, 0.32f));
            SaveZombieMat("Mat_Zombie_Uniform", zombieShader, texCloth, texSpore, new float3(0.29f, 0.34f, 0.41f));
            SaveZombieMat("Mat_Zombie_Flesh", zombieShader, texCloth, texSpore, new float3(0.46f, 0.44f, 0.41f));

            // Particle & decal materials using the imported CC0 alpha masks + palette colours.
            var smokeSprite = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Packs/Particles/smoke_04.png");
            var flameSprite = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Packs/Particles/flame_02.png");
            var bloodSprite = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Packs/Particles/scorch_02.png");

            SaveParticleMat("Mat_SporeCloud", particleShader, smokeSprite,
                new Color(ColdfallPalette.FungalSpore.x, ColdfallPalette.FungalSpore.y, ColdfallPalette.FungalSpore.z, 0.48f), additive: false);

            // Visual Law 2: the single warm accent #E08A2E is reserved for fire and human lamps.
            SaveParticleMat("Mat_WarmFireFlame", particleShader, flameSprite,
                new Color(ColdfallPalette.WarmHumanAccent.x, ColdfallPalette.WarmHumanAccent.y, ColdfallPalette.WarmHumanAccent.z, 0.85f), additive: true);

            SaveParticleMat("Mat_BloodDecal", particleShader, bloodSprite,
                new Color(ColdfallPalette.AutumnDangerBlood.x, ColdfallPalette.AutumnDangerBlood.y, ColdfallPalette.AutumnDangerBlood.z, 0.88f), additive: false);

            // Glowing #E08A2E coal bed material for lit stoves and campfires (Visual Law 2).
            SaveTrimMat("Mat_WarmEmbers", trimShader, texWood, ColdfallPalette.ClampAlbedoLuminance(ColdfallPalette.MapleRust), smoothness: 0.05f, snowReceive: 0f);
            var emberMat = LoadMaterial("Mat_WarmEmbers");
            if (emberMat != null && emberMat.HasProperty("_EmissionColor"))
            {
                emberMat.SetColor("_EmissionColor", new Color(
                    ColdfallPalette.WarmHumanAccent.x * 2.2f,
                    ColdfallPalette.WarmHumanAccent.y * 1.7f,
                    ColdfallPalette.WarmHumanAccent.z * 0.9f,
                    1f));
                EditorUtility.SetDirty(emberMat);
            }

            AssetDatabase.SaveAssets();
        }

        public static Material LoadMaterial(string name) =>
            AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/{name}.mat");

        private static Texture2D LoadTex(string fileName) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>($"{TexturesDir}/{fileName}");

        private delegate float3 PixelFunc(float u, float v);

        private static Texture2D WriteTrimTexture(string fileName, int size, PixelFunc generator)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true);
            var pixels = new Color32[size * size];

            for (var y = 0; y < size; y++)
            {
                var v = y / (float)size;
                for (var x = 0; x < size; x++)
                {
                    var u = x / (float)size;
                    var clamped = ColdfallPalette.ClampAlbedoLuminance(generator(u, v));
                    pixels[y * size + x] = new Color32(
                        (byte)Mathf.RoundToInt(clamped.x * 255f),
                        (byte)Mathf.RoundToInt(clamped.y * 255f),
                        (byte)Mathf.RoundToInt(clamped.z * 255f),
                        255);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(TexturesDir, fileName), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return null;
        }

        private static Texture2D WriteRawGrayscaleTexture(string fileName, int size, System.Func<float, float, float> generator)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true);
            var pixels = new Color32[size * size];

            for (var y = 0; y < size; y++)
            {
                var v = y / (float)size;
                for (var x = 0; x < size; x++)
                {
                    var u = x / (float)size;
                    var val = (byte)Mathf.RoundToInt(Mathf.Clamp(generator(u, v), 0.22f, 0.68f) * 255f);
                    pixels[y * size + x] = new Color32(val, val, val, 255);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(TexturesDir, fileName), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            return null;
        }

        // Four horizontal bands per trim sheet (siding, framing planks, decking, weathered fence).
        private static float3 BuildWoodTrimPixel(float u, float v)
        {
            var band = Mathf.Floor(v * 4f);
            var plankRows = band < 1f ? 16f : band < 2f ? 8f : 12f;
            var seam = Mathf.Abs(math.frac(v * plankRows) - 0.5f) > 0.46f ? 0.82f : 1.0f;
            var grain = 0.90f + 0.14f * Fbm(u * 6f, v * 42f);
            var knot = 0.96f + 0.08f * Mathf.Sin(u * 25f + Fbm(u * 4f, v * 4f) * 5f);
            var baseRgb = new float3(0.52f, 0.47f, 0.41f) * grain * knot * seam;
            return baseRgb;
        }

        // Corrugated steel, brushed sheet, pipe iron, machine casing.
        private static float3 BuildMetalTrimPixel(float u, float v)
        {
            var corrugated = v < 0.5f
                ? 0.88f + 0.16f * Mathf.Sin(u * Mathf.PI * 32f)
                : 0.94f + 0.08f * Fbm(u * 18f, v * 18f);
            var wear = 0.92f + 0.10f * Fbm(u * 8f + 3.1f, v * 8f + 1.7f);
            return new float3(0.45f, 0.47f, 0.49f) * corrugated * wear;
        }

        // Foundation block, trowelled plaster, road kerb, dam concrete.
        private static float3 BuildConcreteTrimPixel(float u, float v)
        {
            var aggregate = 0.90f + 0.16f * Fbm(u * 24f, v * 24f);
            var joint = (Mathf.Abs(math.frac(v * 6f) - 0.5f) > 0.47f || Mathf.Abs(math.frac(u * 4f) - 0.5f) > 0.48f)
                ? 0.86f
                : 1.0f;
            return new float3(0.48f, 0.49f, 0.48f) * aggregate * joint;
        }

        private static float3 BuildAutumnGroundPixel(float u, float v)
        {
            var patch = Fbm(u * 10f, v * 10f);
            var leaf = Fbm(u * 28f + 5f, v * 28f + 2f);
            var mudToGrass = math.lerp(ColdfallPalette.BarkAndMud * 1.35f, ColdfallPalette.DeadGrass, patch);
            return math.lerp(mudToGrass, ColdfallPalette.OakLeaf * 0.88f, leaf * 0.35f);
        }

        private static float3 BuildClothWeavePixel(float u, float v)
        {
            var weave = 0.94f + 0.06f * Mathf.Sin(u * Mathf.PI * 64f) * Mathf.Sin(v * Mathf.PI * 64f);
            var grime = 0.88f + 0.15f * Fbm(u * 9f, v * 9f);
            return new float3(0.50f, 0.50f, 0.48f) * weave * grime;
        }

        private static float BuildSporeMaskPixel(float u, float v)
        {
            var cluster = Fbm(u * 12f + 1.3f, v * 12f + 7.1f);
            var fine = Fbm(u * 36f, v * 36f);
            return 0.25f + 0.42f * Mathf.Clamp01(cluster * 0.7f + fine * 0.3f);
        }

        private static float Fbm(float x, float y)
        {
            var a = Mathf.PerlinNoise(x, y);
            var b = Mathf.PerlinNoise(x * 2.03f + 13.7f, y * 2.03f + 9.2f) * 0.5f;
            var c = Mathf.PerlinNoise(x * 4.07f + 3.1f, y * 4.07f + 21.4f) * 0.25f;
            return (a + b + c) / 1.75f;
        }

        private static void SaveTrimMat(
            string name, Shader shader, Texture2D tex, float3 tint, float smoothness, float snowReceive)
        {
            var clamped = ColdfallPalette.ClampAlbedoLuminance(tint);
            var path = $"{MaterialsDir}/{name}.mat";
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

            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", new Color(clamped.x, clamped.y, clamped.z, 1f));
            mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_SnowReceive"))
            {
                mat.SetFloat("_SnowReceive", snowReceive);
            }

            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
        }

        private static void SaveZombieMat(
            string name, Shader shader, Texture2D clothTex, Texture2D sporeTex, float3 tint)
        {
            var clamped = ColdfallPalette.ClampAlbedoLuminance(tint);
            var path = $"{MaterialsDir}/{name}.mat";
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

            mat.SetTexture("_BaseMap", clothTex);
            mat.SetColor("_BaseColor", new Color(clamped.x, clamped.y, clamped.z, 1f));
            if (mat.HasProperty("_SporeMap"))
            {
                mat.SetTexture("_SporeMap", sporeTex);
                mat.SetColor("_SporeColor", new Color(
                    ColdfallPalette.FungalSpore.x,
                    ColdfallPalette.FungalSpore.y,
                    ColdfallPalette.FungalSpore.z,
                    1f));
                mat.SetFloat("_FungalGrowth", 0.45f);
            }

            mat.SetFloat("_Smoothness", 0.14f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
        }

        private static void SaveParticleMat(
            string name, Shader shader, Texture2D sprite, Color tint, bool additive)
        {
            var path = $"{MaterialsDir}/{name}.mat";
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

            if (sprite != null)
            {
                if (mat.HasProperty("_BaseMap"))
                {
                    mat.SetTexture("_BaseMap", sprite);
                }

                if (mat.HasProperty("_MainTex"))
                {
                    mat.SetTexture("_MainTex", sprite);
                }
            }

            if (mat.HasProperty("_BaseColor"))
            {
                mat.SetColor("_BaseColor", tint);
            }

            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", tint);
            }

            if (mat.HasProperty("_Surface"))
            {
                mat.SetFloat("_Surface", 1f); // Transparent
                mat.SetFloat("_Blend", additive ? 2f : 0f);
                mat.SetFloat("_ZWrite", 0f);
                mat.renderQueue = 3000;
            }

            EditorUtility.SetDirty(mat);
        }
    }
}
