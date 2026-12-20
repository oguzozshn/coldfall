using System.IO;
using Coldfall.Agents;
using Coldfall.Presentation;
using Coldfall.Sim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Coldfall.Editor.Tools
{
    /// <summary>
    /// Renders diagnostic D3D11 URP camera shots of the built scene and zombie variants into
    /// <c>Logs/VisualVerification/</c> so asset scale, trim-sheet luminance, fog bands, warm fire
    /// accents and zombie clothing/fungal shaders can be audited headlessly.
    /// </summary>
    public static class SceneVisualPreviewCapture
    {
        private const string OutputDir = "Logs/VisualVerification";

        public static void RebuildAndCapture()
        {
            Setup.GreyboxSceneSetup.BuildAllAssetsAndScene();
            CaptureAll();
        }

        [MenuItem("Coldfall/Tools/Render visual verification shots")]
        public static void CaptureAll()
        {
            Directory.CreateDirectory(OutputDir);
            EditorSceneManager.OpenScene("Assets/Scenes/M0_Greybox.unity", OpenSceneMode.Single);

            // Push autumn overcast fog and zero snow globals for the preview shots.
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.014f;
            var fogRgb = ColdfallPalette.FogColourFor(WeatherState.Overcast, isWinter: false);
            var fogCol = new Color(fogRgb.x, fogRgb.y, fogRgb.z, 1f);
            RenderSettings.fogColor = fogCol;
            Shader.SetGlobalFloat("_SnowAmount", 0f);
            Shader.SetGlobalFloat("_Wetness", 0.25f);

            // 1. Exterior overview: shelter house, campfire (#E08A2E), trees, pickup truck & EMS ambulance.
            RenderShot(
                "01_exterior_valley_shelter.png",
                new Vector3(-11f, 4.8f, 9.5f),
                Quaternion.LookRotation(new Vector3(0.44f, -0.20f, -0.87f).normalized, Vector3.up),
                fogCol);

            // 2. Interior shelter: warm #E08A2E wood stove, table, radio, fridge, chokepoint & pharmacy cabinet.
            RenderShot(
                "02_interior_shelter_stove.png",
                new Vector3(-3.8f, 1.72f, -15.2f),
                Quaternion.LookRotation(new Vector3(0.86f, -0.14f, 0.49f).normalized, Vector3.up),
                fogCol);

            // 3. First-person camera view (sculpted hand + held Crowbar + yard & campfire).
            var mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.SolidColor;
                mainCam.backgroundColor = fogCol;
                RenderFromExistingCamera(mainCam, "03_first_person_arms_crowbar.png");
            }

            // 4. Temporary lineup of the 4 zombie variants & 4 clothing sets in clear light, then discard without saving scene.
            var zombiePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Zombie.prefab");
            if (zombiePrefab != null)
            {
                ZombieVariantKind[] kinds =
                {
                    ZombieVariantKind.Fresh,
                    ZombieVariantKind.Walker,
                    ZombieVariantKind.Bloated,
                    ZombieVariantKind.Crawler,
                };
                float[] days = { 0.4f, 14f, 25f, 18f };

                string[] clothNames = { "Work", "Casual", "Outdoor", "Uniform" };

                for (var i = 0; i < 4; i++)
                {
                    var z = (GameObject)PrefabUtility.InstantiatePrefab(zombiePrefab);
                    z.transform.position = new Vector3(38f + i * 1.25f, 0f, 38f);
                    z.transform.rotation = Quaternion.Euler(0f, 180f, 0f);

                    var agent = z.GetComponent<ZombieAgent>();
                    agent.Configure(kinds[i], (uint)(i + 1), days[i]);

                    var clothSmr = z.transform.Find("ClothingMesh")?.GetComponent<SkinnedMeshRenderer>();
                    if (clothSmr != null)
                    {
                        clothSmr.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(
                            $"Assets/Art/Characters/Zombie/ZombieCloth_{clothNames[i]}.asset");
                        clothSmr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
                            $"Assets/Art/Materials/Mat_Zombie_{clothNames[i]}.mat");
                    }

                    var vis = ZombieVisualParameters.Evaluate(agent.Brain);
                    var smrs = z.GetComponentsInChildren<SkinnedMeshRenderer>();
                    var mpb = new MaterialPropertyBlock();
                    foreach (var smr in smrs)
                    {
                        if (smr.sharedMesh != null && smr.sharedMesh.blendShapeCount >= 2)
                        {
                            smr.SetBlendShapeWeight(0, vis.SwellingBlendWeight);
                            smr.SetBlendShapeWeight(1, vis.CorpseSlumpBlendWeight);
                        }

                        smr.GetPropertyBlock(mpb);
                        mpb.SetFloat("_FungalGrowth", vis.FungalGrowth);
                        smr.SetPropertyBlock(mpb);
                    }

                    if (kinds[i] == ZombieVariantKind.Crawler)
                    {
                        z.transform.Find("Rig/Hips")!.localPosition = new Vector3(0f, 0.25f, 0f);
                        z.transform.Find("Rig/Hips")!.localRotation = Quaternion.Euler(82f, 0f, 0f);
                    }
                }

                RenderShot(
                    "04_zombie_variants_and_fungal_growth.png",
                    new Vector3(40.0f, 1.45f, 35.1f),
                    Quaternion.LookRotation(new Vector3(0f, -0.08f, 1f).normalized, Vector3.up),
                    fogCol);
            }

            // Re-open saved scene cleanly so temporary lineup objects are discarded.
            EditorSceneManager.OpenScene("Assets/Scenes/M0_Greybox.unity", OpenSceneMode.Single);
            Debug.Log("Coldfall preview: wrote 4 verification screenshots to " + OutputDir);
        }

        private static void RenderShot(string fileName, Vector3 pos, Quaternion rot, Color bg)
        {
            var camGo = new GameObject("PreviewCam");
            camGo.transform.SetPositionAndRotation(pos, rot);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 400f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bg;

            RenderFromExistingCamera(cam, fileName);
            Object.DestroyImmediate(camGo);
        }

        private static void RenderFromExistingCamera(Camera cam, string fileName)
        {
            const int width = 1280;
            const int height = 720;

            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;

            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, mipChain: false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            File.WriteAllBytes(Path.Combine(OutputDir, fileName), tex.EncodeToPNG());

            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(rt);
        }
    }
}
