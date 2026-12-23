using System;
using System.IO;
using Coldfall.Editor.Art;
using Coldfall.Editor.Setup;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Coldfall.Editor.Tools
{
    /// <summary>
    /// Builds a standalone Windows 64-bit player (<c>COLDFALL.exe</c>) directly to the user's
    /// Desktop so the game can be launched without opening the Unity Editor.
    /// </summary>
    public static class ColdfallPlayerBuilder
    {
        public static readonly string[] BuildScenes =
        {
            "Assets/Scenes/HallowValley.unity",
            "Assets/Scenes/M0_Greybox.unity",
        };

        [MenuItem("Coldfall/Build/Build Windows player to Desktop")]
        public static void BuildWindowsToDesktop()
        {
            // Rebuild fire VFX & scenes so all MonoBehaviour script GUIDs match class-named files.
            EnsureAlwaysIncludedParticleShaders();
            ZombieRigAndAssetBuilder.BuildWarmFireVfxPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            GreyboxSceneSetup.Build();
            HallowValleySceneSetup.BuildValleyScene();

            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var outDir = Path.Combine(desktop, "COLDFALL");
            Directory.CreateDirectory(outDir);
            var exePath = Path.Combine(outDir, "COLDFALL.exe");

            PlayerSettings.productName = "COLDFALL";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.defaultScreenWidth = 1280;
            PlayerSettings.defaultScreenHeight = 720;
            PlayerSettings.runInBackground = true;

            // Ensure HallowValley.unity is the startup scene in EditorBuildSettings as well.
            var editorScenes = new EditorBuildSettingsScene[BuildScenes.Length];
            for (var i = 0; i < BuildScenes.Length; i++)
            {
                editorScenes[i] = new EditorBuildSettingsScene(BuildScenes[i], enabled: true);
            }

            EditorBuildSettings.scenes = editorScenes;

            var options = new BuildPlayerOptions
            {
                scenes = BuildScenes,
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };

            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            if (summary.result != BuildResult.Succeeded)
            {
                throw new Exception($"Coldfall Windows build failed: {summary.result} (errors: {summary.totalErrors}, warnings: {summary.totalWarnings})");
            }

            var sizeMb = summary.totalSize / (1024f * 1024f);
            Debug.Log($"Coldfall Windows build SUCCEEDED: {exePath} ({sizeMb:F1} MB, {summary.totalTime.TotalSeconds:F1} s, warnings: {summary.totalWarnings}).");
        }

        private static void EnsureAlwaysIncludedParticleShaders()
        {
            var graphicsAssets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (graphicsAssets == null || graphicsAssets.Length == 0)
            {
                return;
            }

            var so = new SerializedObject(graphicsAssets[0]);
            var arr = so.FindProperty("m_AlwaysIncludedShaders");
            if (arr == null)
            {
                return;
            }

            string[] wanted =
            {
                "Coldfall/SoftMistParticle",
                "Universal Render Pipeline/Particles/Unlit",
                "Coldfall/SeasonTrimLit",
                "Coldfall/ZombieFungalLit",
            };

            foreach (var name in wanted)
            {
                var shader = Shader.Find(name);
                if (shader == null)
                {
                    continue;
                }

                var exists = false;
                for (var i = 0; i < arr.arraySize; i++)
                {
                    if (arr.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                    {
                        exists = true;
                        break;
                    }
                }

                if (!exists)
                {
                    arr.InsertArrayElementAtIndex(arr.arraySize);
                    arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = shader;
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
