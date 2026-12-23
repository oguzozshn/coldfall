using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Coldfall.Agents;
using Coldfall.Editor.Art;
using Coldfall.Editor.Setup;
using Coldfall.Presentation;
using Coldfall.Sim;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Coldfall.Editor.Tools
{
    /// <summary>
    /// Renders a 30.0-second (900 frames @ 30 fps, 1280x720) D3D11 URP first-person in-game
    /// gameplay capture across <c>HallowValley.unity</c> plus a synchronized 44.1 kHz stereo
    /// procedural gameplay soundtrack (<c>audio.wav</c>) ready for H.264 + AAC MP4 muxing.
    /// <para>
    /// Showcases COLDFALL's core survival &amp; combat loop with zero fake HUD:
    /// <list type="number">
    /// <item><b>0.0-8.0 s (Day 4 Autumn Drizzle — 14 Mill Row Shelter):</b> Warming by the <c>#E08A2E</c> fireplace, raising the cold/wet hand and folded diegetic Condition Card, searching the pantry workbench, and stepping outside.</item>
    /// <item><b>8.0-19.0 s (Cross Street Stealth &amp; First-Person Crowbar Combat):</b> Skyline navigation by Grain Silo &amp; Church Steeple, zombie <c>ALERT</c> breath-catch head-turn, full-charge Crowbar strike &amp; kill (<c>#7A2B22</c> blood decal + slump), defensive shove, and finishing blow.</item>
    /// <item><b>19.0-24.5 s (Sealed County Fairground Spore Gate):</b> Bloated zombie (<c>#9FB08A</c> fungal growth + 15 m gurgle) patrolling outside the Ferris wheel &amp; spore fence; recovering Antifungal Dose #4 from the EMS ambulance.</item>
    /// <item><b>24.5-30.0 s (Day 21 Winter Arrival — Hallow Dam &amp; Frozen Reservoir):</b> <c>_SnowAmount = 1.0</c> snowpack, winter drifts/icicles, frozen reservoir ice sheet, and cold-stiffened zombie below Hallow Dam.</item>
    /// </list>
    /// </para>
    /// </summary>
    public static class GameplayVideoCapture
    {
        public const int Width = 1280;
        public const int Height = 720;
        public const int Fps = 30;
        public const float DurationSeconds = 30.0f;
        public const int TotalFrames = 900;
        public const string FramesOutputDir = "Logs/GameplayFrames";

        [MenuItem("Coldfall/Tools/Capture 30s gameplay video frames")]
        public static void CaptureThirtySecondGameplayFrames()
        {
            if (Directory.Exists(FramesOutputDir))
            {
                Directory.Delete(FramesOutputDir, recursive: true);
            }

            Directory.CreateDirectory(FramesOutputDir);

            // Rebuild HallowValley.unity so the warm hearth light and town trees are fresh.
            LicensedAssetIntegrator.EnsureIntegrated();
            HallowValleySceneSetup.BuildValleyScene();
            EditorSceneManager.OpenScene(HallowValleySceneSetup.ValleyScenePath, OpenSceneMode.Single);

            var winterRoot = GameObject.Find("WinterDressing_Day20_SharedMeshes");
            var sunGo = GameObject.Find("ValleySun");
            var sun = sunGo != null ? sunGo.GetComponent<Light>() : null;

            // Load skeletal zombie animation clips & VFX prefabs.
            var clipIdle = LoadAnim("Zombie_Upright_Idle");
            var clipAlert = LoadAnim("Zombie_Upright_Alert");
            var clipWalk = LoadAnim("Zombie_Upright_Walk");
            var clipRun = LoadAnim("Zombie_Upright_Run");
            var clipCrawl = LoadAnim("Zombie_Prone_Crawl");
            var clipSlow = LoadAnim("Zombie_Slow_Shamble");
            var clipDown = LoadAnim("Zombie_Knockdown");
            var clipDead = LoadAnim("Zombie_Dead");

            var zombiePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Zombie.prefab");
            var bloodPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Effects/BloodDecal.prefab");
            var armPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/FirstPersonArm.prefab");
            var crowbarPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/Weapon_Crowbar.prefab");
            var vialPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/Prefabs/Items/AntifungalVial.prefab");

            // Create dedicated first-person gameplay camera + sculpted right/left hands + Crowbar + Vial.
            var fpRoot = new GameObject("GameplayCaptureRig");
            var camGo = new GameObject("GameplayFPCamera");
            camGo.transform.SetParent(fpRoot.transform, false);
            var cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 70f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 1800f;
            cam.clearFlags = CameraClearFlags.SolidColor;

            var rightArm = armPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(armPrefab, camGo.transform)
                : new GameObject("RightArm");
            rightArm.transform.SetParent(camGo.transform, false);

            var crowbar = crowbarPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(crowbarPrefab, rightArm.transform)
                : new GameObject("Crowbar");
            crowbar.transform.SetParent(rightArm.transform, false);
            // Classic upright first-person guard pose: handle in bottom-right fist, gooseneck hook angled forward-up.
            crowbar.transform.localPosition = new Vector3(0.06f, 0.08f, 0.22f);
            crowbar.transform.localRotation = Quaternion.Euler(-52f, -12f, 16f);

            var leftArm = armPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(armPrefab, camGo.transform)
                : new GameObject("LeftArm");
            leftArm.transform.SetParent(camGo.transform, false);
            leftArm.transform.localScale = new Vector3(-1f, 1f, 1f);

            var heldVial = vialPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(vialPrefab, leftArm.transform)
                : new GameObject("HeldVial");
            heldVial.transform.SetParent(leftArm.transform, false);
            heldVial.transform.localPosition = new Vector3(0.02f, 0.08f, 0.14f);
            heldVial.transform.localScale = Vector3.one * 1.35f;
            heldVial.SetActive(false);

            // Spawn dedicated combat & showcase actors along the choreography path:
            var walkerActor = SpawnStageZombie(zombiePrefab, TerrainAt(4f, 22f), 180f, ZombieVariantKind.Walker, "Casual", fungal: 0.28f, swelling: 0f);
            var freshActor = SpawnStageZombie(zombiePrefab, TerrainAt(7.2f, 27.5f), 195f, ZombieVariantKind.Fresh, "Uniform", fungal: 0.05f, swelling: 0f);
            var crawlerActor = SpawnStageZombie(zombiePrefab, TerrainAt(-1.5f, 25f), 155f, ZombieVariantKind.Crawler, "Work", fungal: 0.42f, swelling: 0f);
            var bloatedActor = SpawnStageZombie(zombiePrefab, TerrainAt(214f, 47f), 255f, ZombieVariantKind.Bloated, "Uniform", fungal: 0.92f, swelling: 95f);
            var winterStiffActor = SpawnStageZombie(zombiePrefab, TerrainAt(-22f, 548f), 165f, ZombieVariantKind.Walker, "Outdoor", fungal: 0.55f, swelling: 0f, frostStiffness: 1f);

            GameObject spawnedBlood1 = null;
            GameObject spawnedBlood2 = null;

            // Authoritative simulation state driving the diegetic Condition Card:
            var simClock = new SimClock();
            simClock.RestoreElapsedGameSeconds(3 * 86400.0 + 1.65 * 3600.0); // Day 4, 07:39
            var coreTemp = new CoreTemperature();
            coreTemp.SetCelsius(35.6f); // "cold"
            var needs = new SurvivalNeeds();
            needs.Set(1550f, 78f, 22f); // "peckish", "fine", "good"
            var garments = Loadouts.Starting();
            for (var g = 0; g < garments.Count; g++) garments[g].Wetness = 0.52f;
            var profs = new ProficiencySystem(StartingTrait.Carpenter);
            var cardReport = ConditionCard.Build(coreTemp, needs, garments, simClock, null, null, null, profs);

            var hearthLight = FindHearthPointLight();
            var fireParticles = Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, mipChain: false);
            var prevActive = RenderTexture.active;

            try
            {
                for (var frame = 0; frame < TotalFrames; frame++)
                {
                    var t = frame / (float)Fps;

                    // Advance fire/spore particle systems deterministically during offline D3D11 capture.
                    if (t < 8.5f || (t >= 19.0f && t < 24.5f))
                    {
                        for (var p = 0; p < fireParticles.Length; p++)
                        {
                            if (fireParticles[p] != null)
                            {
                                var main = fireParticles[p].main;
                                main.useUnscaledTime = true;
                                fireParticles[p].Simulate(1.5f + t, withChildren: true, restart: true, fixedTimeStep: true);
                            }
                        }
                    }

                    // Flicker the #E08A2E shelter hearth light organically.
                    if (hearthLight != null)
                    {
                        hearthLight.intensity = 2.7f + 0.55f * Mathf.Sin(t * 11.3f) + 0.30f * Mathf.Cos(t * 23.7f);
                    }

                    string promptOverlay = null;
                    float searchProgress = -1f;
                    var showConditionCard = false;
                    var crossfadeFadeAlpha = 0f;

                    // Default right/left hand poses:
                    var rightPos = new Vector3(0.27f, -0.32f, 0.40f);
                    var rightRot = Quaternion.Euler(10f, -14f, 6f);
                    var leftPos = new Vector3(-0.28f, -0.56f, 0.34f); // tucked down unless inspecting
                    var leftRot = Quaternion.Euler(16f, 12f, -6f);
                    heldVial.SetActive(false);

                    // ====================================================================
                    // ACT 1 (0.0 - 8.0 s): Mill Row Shelter Fireplace, Hands & Condition Card, Pantry Search
                    // ====================================================================
                    if (t < 8.0f)
                    {
                        ApplyEnvironment(isWinter: false, snowAmount: 0f, winterRoot, sun, cam);

                        Vector3 baseEye;
                        Vector3 lookTarget;

                        if (t < 3.4f)
                        {
                            // Standing in the front hearth room beside the #E08A2E fireplace, checking cold hands & Condition Card:
                            var u = Mathf.SmoothStep(0f, 1f, t / 3.4f);
                            baseEye = Vector3.Lerp(TerrainAt(-54.6f, -188.1f), TerrainAt(-55.1f, -187.5f), u) + Vector3.up * 1.58f;
                            lookTarget = TerrainAt(-58.8f, -187.5f) + new Vector3(0f, 0.68f + 0.14f * u, 0f);

                            if (t >= 1.0f && t <= 3.2f)
                            {
                                var raise = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, (t - 1.0f) / 0.35f))
                                            * Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, (3.2f - t) / 0.35f));
                                leftPos = Vector3.Lerp(leftPos, new Vector3(-0.20f, -0.27f, 0.38f), raise);
                                leftRot = Quaternion.Slerp(leftRot, Quaternion.Euler(-14f, 22f, -12f), raise);
                                showConditionCard = raise > 0.45f;
                            }
                        }
                        else if (t < 5.6f)
                        {
                            // Walk through centre chokepoint doorway (-55.0, -184.2) to Pantry & Work Table, perform timed 5 m rummage search:
                            var u = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 3.4f) / 0.95f));
                            var midDoor = TerrainAt(-55.0f, -184.2f);
                            var startPos = TerrainAt(-55.1f, -187.5f);
                            var endPos = TerrainAt(-56.6f, -182.0f);
                            var ground = u < 0.5f
                                ? Vector3.Lerp(startPos, midDoor, u * 2f)
                                : Vector3.Lerp(midDoor, endPos, (u - 0.5f) * 2f);
                            baseEye = ground + Vector3.up * 1.62f;
                            lookTarget = Vector3.Lerp(
                                TerrainAt(-55.5f, -183.0f) + Vector3.up * 1.30f,
                                TerrainAt(-59.0f, -181.4f) + Vector3.up * 0.92f,
                                u);
                            promptOverlay = u > 0.65f ? "[Hold E] Search Pantry & Work Table (5 m rummage)" : null;
                            if (t >= 4.2f)
                            {
                                searchProgress = Mathf.Clamp01((t - 4.2f) / 1.25f);
                            }
                        }
                        else
                        {
                            // Walk south out the front doorway (-55.0, -191.0) into misty autumn Mill Row, turning east only once outside:
                            var u = Mathf.SmoothStep(0f, 1f, (t - 5.6f) / 2.4f);
                            baseEye = Vector3.Lerp(TerrainAt(-55.0f, -188.6f), TerrainAt(-55.0f, -194.8f), u) + Vector3.up * 1.64f;
                            var panEast = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((u - 0.55f) / 0.45f));
                            lookTarget = Vector3.Lerp(
                                TerrainAt(-55.0f, -198.0f) + Vector3.up * 1.5f,
                                TerrainAt(18f, -194f) + Vector3.up * 6.0f,
                                panEast);
                            promptOverlay = t < 6.3f ? "[E] Open Front Door (Careful - 4 m)" : null;
                        }

                        ApplyCameraWithHeadbob(camGo.transform, baseEye, lookTarget, t, moveAmount: t > 3.4f ? 1f : 0.15f);
                        crossfadeFadeAlpha = t > 7.7f ? (t - 7.7f) / 0.3f : (t < 0.35f ? 1f - t / 0.35f : 0f);
                    }
                    // ====================================================================
                    // ACT 2 (8.0 - 19.0 s): Cross Street Skyline, ALERT Catch & Crowbar Combat
                    // ====================================================================
                    else if (t < 19.0f)
                    {
                        ApplyEnvironment(isWinter: false, snowAmount: 0f, winterRoot, sun, cam);
                        var lt = t - 8.0f; // 0..11 s

                        // Player walks north on Cross Street toward St. Jude Church Steeple & cruiser, backs into pinch point, fights!
                        Vector3 playerXZPos;
                        if (lt < 3.5f)
                        {
                            playerXZPos = Vector3.Lerp(TerrainAt(5.5f, 8.0f), TerrainAt(5.0f, 16.5f), lt / 3.5f);
                        }
                        else if (lt < 6.5f)
                        {
                            // Back-pedal tactically while charging Crowbar!
                            playerXZPos = Vector3.Lerp(TerrainAt(5.0f, 16.5f), TerrainAt(4.6f, 14.8f), (lt - 3.5f) / 3.0f);
                        }
                        else
                        {
                            playerXZPos = Vector3.Lerp(TerrainAt(4.6f, 14.8f), TerrainAt(5.2f, 17.8f), (lt - 6.5f) / 4.5f);
                        }

                        // Animate Crawler continuously scraping forward:
                        crawlerActor.transform.position = Vector3.Lerp(TerrainAt(-1.8f, 25.5f), TerrainAt(0.5f, 19.5f), lt / 11f);
                        SampleClipSafe(clipCrawl, crawlerActor, t);

                        // Animate Walker: Idle (0..1.4s) -> ALERT head-turn (1.4..2.3s) -> Run pursuit (2.3..5.8s) -> Struck & Dead (5.8s+)!
                        if (lt < 1.4f)
                        {
                            walkerActor.transform.position = TerrainAt(4.5f, 22.0f);
                            SampleClipSafe(clipIdle, walkerActor, t);
                        }
                        else if (lt < 2.3f)
                        {
                            walkerActor.transform.position = TerrainAt(4.5f, 22.0f);
                            LookHorizontal(walkerActor.transform, playerXZPos);
                            SampleClipSafe(clipAlert, walkerActor, lt - 1.4f, loop: false);
                            promptOverlay = "[sharp breath catch and cloth rustle, close, ahead]";
                        }
                        else if (lt < 5.8f)
                        {
                            var chaseU = (lt - 2.3f) / 3.5f;
                            walkerActor.transform.position = Vector3.Lerp(TerrainAt(4.5f, 22.0f), playerXZPos + new Vector3(-0.15f, 0f, 1.35f), chaseU);
                            LookHorizontal(walkerActor.transform, playerXZPos);
                            SampleClipSafe(clipRun, walkerActor, t);
                        }
                        else
                        {
                            // Struck by full-charge Crowbar at lt = 5.8s (t = 13.8s)!
                            var downTime = lt - 5.8f;
                            SampleClipSafe(downTime < 0.25f ? clipDown : clipDead, walkerActor, downTime < 0.25f ? downTime : (downTime - 0.25f) * 1.3f, loop: false);
                            SetZombieSlump(walkerActor, Mathf.Clamp01(downTime * 2.5f));
                            if (spawnedBlood1 == null && bloodPrefab != null)
                            {
                                spawnedBlood1 = Object.Instantiate(bloodPrefab, walkerActor.transform.position + Vector3.up * 0.08f, Quaternion.Euler(90f, 25f, 0f));
                                spawnedBlood1.transform.localScale = Vector3.one * 1.35f;
                            }
                        }

                        // Animate Fresh zombie cascading from the 25 m vocalisation: charges in from lt = 3.0..9.5s!
                        if (lt < 3.0f)
                        {
                            freshActor.transform.position = TerrainAt(7.2f, 27.5f);
                            SampleClipSafe(clipWalk, freshActor, t);
                        }
                        else if (lt < 7.6f)
                        {
                            var fu = (lt - 3.0f) / 4.6f;
                            freshActor.transform.position = Vector3.Lerp(TerrainAt(7.2f, 27.5f), playerXZPos + new Vector3(0.35f, 0f, 1.30f), fu);
                            LookHorizontal(freshActor.transform, playerXZPos);
                            SampleClipSafe(clipRun, freshActor, t * 1.15f);
                        }
                        else if (lt < 9.4f)
                        {
                            // Defensive Shove staggers Fresh backward at lt = 7.6s (t = 15.6s)!
                            var su = (lt - 7.6f) / 1.8f;
                            freshActor.transform.position = Vector3.Lerp(playerXZPos + new Vector3(0.35f, 0f, 1.30f), playerXZPos + new Vector3(0.45f, 0f, 2.05f), Mathf.Sin(su * Mathf.PI * 0.5f));
                            SampleClipSafe(clipDown, freshActor, lt - 7.6f);
                        }
                        else
                        {
                            // Second full-charge Crowbar blow fells Fresh at lt = 9.4s (t = 17.4s)!
                            var dtDead = lt - 9.4f;
                            SampleClipSafe(clipDead, freshActor, dtDead * 1.3f, loop: false);
                            SetZombieSlump(freshActor, Mathf.Clamp01(dtDead * 2.5f));
                            if (spawnedBlood2 == null && bloodPrefab != null)
                            {
                                spawnedBlood2 = Object.Instantiate(bloodPrefab, freshActor.transform.position + Vector3.up * 0.08f, Quaternion.Euler(90f, 110f, 0f));
                                spawnedBlood2.transform.localScale = Vector3.one * 1.25f;
                            }
                        }

                        // First-person Crowbar charge-and-release swings + Shove left hand!
                        ApplyCrowbarSwingPose(lt, strikeTime: 5.8f, ref rightPos, ref rightRot);
                        ApplyCrowbarSwingPose(lt, strikeTime: 9.4f, ref rightPos, ref rightRot);

                        if (lt >= 7.35f && lt <= 8.05f)
                        {
                            // Left-hand shove thrust!
                            var shoveArc = Mathf.Sin(((lt - 7.35f) / 0.70f) * Mathf.PI);
                            leftPos = Vector3.Lerp(leftPos, new Vector3(-0.08f, -0.18f, 0.56f), shoveArc);
                            leftRot = Quaternion.Slerp(leftRot, Quaternion.Euler(-35f, 8f, -15f), shoveArc);
                        }

                        var eye = playerXZPos + Vector3.up * 1.64f;
                        Vector3 focus;
                        if (lt < 2.2f)
                        {
                            focus = TerrainAt(-10f, 58f) + Vector3.up * 9.0f; // Church Steeple & street ahead
                        }
                        else if (lt < 6.4f)
                        {
                            focus = walkerActor.transform.position + Vector3.up * (lt < 5.8f ? 1.42f : 0.45f);
                        }
                        else
                        {
                            focus = freshActor.transform.position + Vector3.up * (lt < 9.4f ? 1.38f : 0.45f);
                        }

                        ApplyCameraWithHeadbob(camGo.transform, eye, focus, t, moveAmount: 0.75f);
                        crossfadeFadeAlpha = lt < 0.3f ? 1f - lt / 0.3f : (lt > 10.7f ? (lt - 10.7f) / 0.3f : 0f);
                    }
                    // ====================================================================
                    // ACT 3 (19.0 - 24.5 s): Sealed County Fairground Spore Gate & Dose #4
                    // ====================================================================
                    else if (t < 24.5f)
                    {
                        ApplyEnvironment(isWinter: false, snowAmount: 0f, winterRoot, sun, cam);
                        var ft = t - 19.0f; // 0..5.5 s

                        var emsPos = (Vector3)ValleyTopologyAndLandmarks.FairgroundGateEmsTruckPosition;
                        bloatedActor.transform.position = Vector3.Lerp(TerrainAt(214f, 49f), TerrainAt(211f, 43f), ft / 5.5f);
                        bloatedActor.transform.rotation = Quaternion.Euler(0f, 205f, 0f);
                        SampleClipSafe(clipSlow, bloatedActor, t);

                        var approachU = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, ft / 3.4f));
                        var eye = Vector3.Lerp(TerrainAt(196f, 36f), emsPos + new Vector3(-3.1f, 0f, -1.6f), approachU) + Vector3.up * 1.64f;
                        var ferrisLook = TerrainAt(300f, 50f) + Vector3.up * 14f;
                        var lockerLook = emsPos + new Vector3(-1.1f, 1.1f, 0.1f);
                        var lookPt = Vector3.Lerp(ferrisLook, lockerLook, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((ft - 1.6f) / 2.0f)));

                        if (ft >= 2.6f && ft < 3.9f)
                        {
                            promptOverlay = "[E] Take Systemic Antifungal Vial (Dose 4 of 4 — Store Above -5 C)";
                        }
                        else if (ft >= 3.9f)
                        {
                            // Hold up the recovered Antifungal Vial in the left hand to inspect it!
                            var hold = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, (ft - 3.9f) / 0.4f));
                            heldVial.SetActive(true);
                            leftPos = Vector3.Lerp(leftPos, new Vector3(-0.16f, -0.22f, 0.36f), hold);
                            leftRot = Quaternion.Slerp(leftRot, Quaternion.Euler(-18f, 24f, -8f), hold);
                            promptOverlay = "Systemic Antifungal Vial (0.15 kg | Ruined below -5 C)";
                        }

                        ApplyCameraWithHeadbob(camGo.transform, eye, lookPt, t, moveAmount: ft < 3.4f ? 0.85f : 0.1f);
                        crossfadeFadeAlpha = ft < 0.3f ? 1f - ft / 0.3f : (ft > 5.2f ? (ft - 5.2f) / 0.3f : 0f);
                    }
                    // ====================================================================
                    // ACT 4 (24.5 - 30.0 s): Day 21 Winter Arrival, Frozen Reservoir & Hallow Dam
                    // ====================================================================
                    else
                    {
                        var wt = t - 24.5f; // 0..5.5 s
                        var snowSweep = Mathf.SmoothStep(0.15f, 1.0f, Mathf.Min(1f, wt / 1.4f));
                        ApplyEnvironment(isWinter: snowSweep >= 0.5f, snowAmount: snowSweep, winterRoot, sun, cam);

                        // Cold-stiffened zombie trudging slowly across the snowpack below Hallow Dam:
                        winterStiffActor.transform.position = Vector3.Lerp(TerrainAt(-34f, 554f), TerrainAt(-31f, 546f), wt / 5.5f);
                        winterStiffActor.transform.rotation = Quaternion.Euler(0f, 165f, 0f);
                        SampleClipSafe(clipSlow, winterStiffActor, t * 0.55f); // 45% slower Stiffened gait!

                        var panU = Mathf.SmoothStep(0f, 1f, wt / 5.5f);
                        var eye = Vector3.Lerp(TerrainAt(-44f, 526f), TerrainAt(-38f, 538f), panU) + Vector3.up * 1.70f;
                        var damApex = TerrainAt(-4f, 615f) + Vector3.up * 22f;
                        var lookPt = Vector3.Lerp(TerrainAt(-28f, 575f) + Vector3.up * 8f, damApex, panU);

                        promptOverlay = wt > 1.2f ? "DAY 21 — WINTER ARRIVED (Hallow Reservoir Frozen | Zombies Stiffened <= -15 C)" : null;

                        ApplyCameraWithHeadbob(camGo.transform, eye, lookPt, t, moveAmount: 0.65f);
                        crossfadeFadeAlpha = wt < 0.3f ? 1f - wt / 0.3f : (wt > 5.1f ? (wt - 5.1f) / 0.4f : 0f);
                    }

                    rightArm.transform.localPosition = rightPos;
                    rightArm.transform.localRotation = rightRot;
                    leftArm.transform.localPosition = leftPos;
                    leftArm.transform.localRotation = leftRot;

                    // Render D3D11 URP frame into reused RenderTexture:
                    cam.targetTexture = rt;
                    cam.Render();

                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);

                    // Crisp software diegetic overlays (Condition Card, 1-line [E] prompt, world timed-action ring, fade):
                    var pixels = tex.GetPixels32();
                    if (showConditionCard)
                    {
                        DrawDiegeticConditionCard(pixels, Width, Height, cardReport);
                    }

                    if (searchProgress >= 0f)
                    {
                        DrawTimedActionBar(pixels, Width, Height, searchProgress);
                    }

                    if (!string.IsNullOrEmpty(promptOverlay))
                    {
                        DrawBottomPrompt(pixels, Width, Height, promptOverlay);
                    }

                    if (crossfadeFadeAlpha > 0.005f)
                    {
                        ApplyFadeToBlack(pixels, Mathf.Clamp01(crossfadeFadeAlpha));
                    }

                    tex.SetPixels32(pixels);
                    tex.Apply(updateMipmaps: false);

                    var jpgBytes = ImageConversion.EncodeToJPG(tex, quality: 92);
                    File.WriteAllBytes(Path.Combine(FramesOutputDir, $"frame_{frame:D4}.jpg"), jpgBytes);
                }

                // Write synchronized 30.0-second stereo gameplay audio WAV:
                WriteGameplaySoundtrackWav(Path.Combine(FramesOutputDir, "audio.wav"));
            }
            finally
            {
                cam.targetTexture = null;
                RenderTexture.active = prevActive;
                Object.DestroyImmediate(tex);
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(fpRoot);
                if (walkerActor != null) Object.DestroyImmediate(walkerActor);
                if (freshActor != null) Object.DestroyImmediate(freshActor);
                if (crawlerActor != null) Object.DestroyImmediate(crawlerActor);
                if (bloatedActor != null) Object.DestroyImmediate(bloatedActor);
                if (winterStiffActor != null) Object.DestroyImmediate(winterStiffActor);
                if (spawnedBlood1 != null) Object.DestroyImmediate(spawnedBlood1);
                if (spawnedBlood2 != null) Object.DestroyImmediate(spawnedBlood2);

                Shader.SetGlobalFloat(WorldDecayCalendar.SnowAmountShaderProperty, 0f);
                if (winterRoot != null) winterRoot.SetActive(false);
                EditorSceneManager.OpenScene(HallowValleySceneSetup.ValleyScenePath, OpenSceneMode.Single);
            }

            Debug.Log($"Coldfall gameplay capture: rendered {TotalFrames} D3D11 URP frames + stereo WAV to {FramesOutputDir}");
        }

        private static AnimationClip LoadAnim(string name) =>
            AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/Art/Characters/Zombie/Animations/{name}.anim");

        private static void SampleClipSafe(AnimationClip clip, GameObject target, float time, bool loop = true)
        {
            if (target == null)
            {
                return;
            }

            // Licensed rigged zombie: map the authored clip vocabulary onto the model's clips.
            if (target.TryGetComponent<ZombieModelAnimator>(out var zma) && clip != null)
            {
                var n = clip.name;
                var speed = 1f;
                ZombieModelClip mapped;
                if (n.Contains("Dead")) { mapped = ZombieModelClip.Death; }
                else if (n.Contains("Knockdown")) { mapped = ZombieModelClip.HitReact; }
                else if (n.Contains("Alert")) { mapped = ZombieModelClip.HitReact; speed = 0.8f; }
                else if (n.Contains("Crawl")) { mapped = ZombieModelClip.Crawl; }
                else if (n.Contains("Run")) { mapped = ZombieModelClip.Run; }
                else if (n.Contains("Slow")) { mapped = ZombieModelClip.Walk; speed = 0.6f; }
                else if (n.Contains("Walk")) { mapped = ZombieModelClip.Walk; }
                else if (n.Contains("Grapple") || n.Contains("Attack")) { mapped = ZombieModelClip.Attack; }
                else { mapped = ZombieModelClip.Idle; }

                zma.Sample(mapped, time * speed, loop && mapped != ZombieModelClip.Death);
                return;
            }

            if (clip == null)
            {
                return;
            }

            var len = Mathf.Max(0.05f, clip.length);
            var t = loop ? Mathf.Repeat(time, len) : Mathf.Clamp(time, 0f, len);
            clip.SampleAnimation(target, t);
        }

        private static GameObject SpawnStageZombie(
            GameObject prefab,
            Vector3 pos,
            float yaw,
            ZombieVariantKind kind,
            string clothSet,
            float fungal,
            float swelling,
            float frostStiffness = 0f)
        {
            if (prefab == null)
            {
                return new GameObject("FallbackZombie");
            }

            var z = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            z.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            if (z.TryGetComponent<ZombieAgent>(out var agent))
            {
                agent.Configure(kind, 77u);
            }

            var clothSmr = z.transform.Find("ClothingMesh")?.GetComponent<SkinnedMeshRenderer>();
            if (clothSmr != null)
            {
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Art/Characters/Zombie/ZombieCloth_{clothSet}.asset");
                var mat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Materials/Mat_Zombie_{clothSet}.mat");
                if (mesh != null) clothSmr.sharedMesh = mesh;
                if (mat != null) clothSmr.sharedMaterial = mat;
            }

            var smrs = z.GetComponentsInChildren<SkinnedMeshRenderer>();
            var mpb = new MaterialPropertyBlock();

            if (z.TryGetComponent<ZombieModelAnimator>(out var zma))
            {
                if (System.Enum.TryParse<ZombieClothingSet>(clothSet, out var set))
                {
                    zma.ApplyClothing(set);
                }

                if (kind == ZombieVariantKind.Bloated && zma.ModelRoot != null)
                {
                    zma.ModelRoot.localScale = Vector3.Scale(zma.ModelRoot.localScale, new Vector3(1.2f, 1f, 1.2f));
                }
            }
            for (var i = 0; i < smrs.Length; i++)
            {
                if (smrs[i].sharedMesh != null && smrs[i].sharedMesh.blendShapeCount >= 2)
                {
                    smrs[i].SetBlendShapeWeight(0, swelling);
                }

                smrs[i].GetPropertyBlock(mpb);
                mpb.SetFloat("_FungalGrowth", fungal);
                mpb.SetFloat("_FrostStiffness", frostStiffness);
                smrs[i].SetPropertyBlock(mpb);
            }

            return z;
        }

        private static void SetZombieSlump(GameObject z, float weight01)
        {
            if (z == null) return;
            var smrs = z.GetComponentsInChildren<SkinnedMeshRenderer>();
            for (var i = 0; i < smrs.Length; i++)
            {
                if (smrs[i].sharedMesh != null && smrs[i].sharedMesh.blendShapeCount >= 2)
                {
                    smrs[i].SetBlendShapeWeight(1, weight01 * 100f);
                }
            }
        }

        private static void LookHorizontal(Transform actor, Vector3 target)
        {
            var dir = target - actor.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.001f)
            {
                actor.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
            }
        }

        private static void ApplyCrowbarSwingPose(
            float localTime,
            float strikeTime,
            ref Vector3 rightPos,
            ref Quaternion rightRot)
        {
            const float windupDuration = 0.62f;
            const float releaseDuration = 0.14f;
            const float recoverDuration = 0.42f;

            var rel = localTime - strikeTime;
            if (rel < -windupDuration || rel > recoverDuration)
            {
                return;
            }

            if (rel < -releaseDuration)
            {
                // Charge wind-up: pull back and up to right shoulder with slight tension tremor.
                var u = Mathf.SmoothStep(0f, 1f, (rel + windupDuration) / (windupDuration - releaseDuration));
                var tremor = Mathf.Sin(localTime * 55f) * 0.005f * u;
                rightPos = Vector3.Lerp(rightPos, new Vector3(0.36f + tremor, -0.14f, 0.30f), u);
                rightRot = Quaternion.Slerp(rightRot, Quaternion.Euler(-48f, 24f, -34f), u);
            }
            else if (rel <= 0.04f)
            {
                // Fast violent down-left strike arc across camera!
                var u = Mathf.Clamp01((rel + releaseDuration) / (releaseDuration + 0.04f));
                rightPos = Vector3.Lerp(new Vector3(0.36f, -0.14f, 0.30f), new Vector3(-0.10f, -0.30f, 0.54f), u);
                rightRot = Quaternion.Slerp(Quaternion.Euler(-48f, 24f, -34f), Quaternion.Euler(52f, -48f, 38f), u);
            }
            else
            {
                // Follow-through recovery back to guard stance.
                var u = Mathf.SmoothStep(0f, 1f, (rel - 0.04f) / (recoverDuration - 0.04f));
                rightPos = Vector3.Lerp(new Vector3(-0.10f, -0.30f, 0.54f), new Vector3(0.27f, -0.32f, 0.40f), u);
                rightRot = Quaternion.Slerp(Quaternion.Euler(52f, -48f, 38f), Quaternion.Euler(10f, -14f, 6f), u);
            }
        }

        private static void ApplyCameraWithHeadbob(
            Transform camTransform,
            Vector3 eyePos,
            Vector3 lookTarget,
            float time,
            float moveAmount)
        {
            var bobY = Mathf.Sin(time * 8.4f) * 0.032f * moveAmount + Mathf.Sin(time * 1.8f) * 0.008f;
            var bobX = Mathf.Cos(time * 4.2f) * 0.020f * moveAmount;
            var pos = eyePos + new Vector3(bobX, bobY, 0f);
            var dir = (lookTarget - pos).normalized;
            var roll = Mathf.Cos(time * 4.2f) * 0.8f * moveAmount;
            camTransform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir, Vector3.up) * Quaternion.Euler(0f, 0f, roll));
        }

        private static void ApplyEnvironment(
            bool isWinter,
            float snowAmount,
            GameObject winterRoot,
            Light sun,
            Camera cam)
        {
            Shader.SetGlobalFloat(WorldDecayCalendar.SnowAmountShaderProperty, snowAmount);
            Shader.SetGlobalFloat("_Wetness", isWinter ? 0.08f : 0.40f);

            if (winterRoot != null && winterRoot.activeSelf != isWinter)
            {
                winterRoot.SetActive(isWinter);
            }

            var fogRgb = ColdfallPalette.FogColourFor(
                isWinter ? WeatherState.ClearCold : WeatherState.Drizzle,
                isWinter: isWinter);
            var bgCol = new Color(fogRgb.x, fogRgb.y, fogRgb.z, 1f);

            cam.backgroundColor = bgCol;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = bgCol;
            RenderSettings.fogDensity = isWinter ? 0.0030f : 0.0044f;

            if (sun != null)
            {
                sun.color = Color.Lerp(new Color(0.90f, 0.83f, 0.72f), new Color(0.80f, 0.88f, 0.96f), snowAmount);
                sun.intensity = Mathf.Lerp(1.08f, 1.02f, snowAmount);
            }
        }

        private static Light FindHearthPointLight()
        {
            var go = GameObject.Find("MillRow_Fireplace");
            return go != null ? go.GetComponentInChildren<Light>() : null;
        }

        private static Vector3 TerrainAt(float x, float z) =>
            new Vector3(x, ValleyTopologyAndLandmarks.SampleTerrainHeight(x, z), z);

        // ================================================================================
        // CRISP 5x7 PIXEL FONT DIEGETIC OVERLAYS (Condition Card, Timed Ring, 1-Line Prompt)
        // ================================================================================
        private static void DrawDiegeticConditionCard(
            Color32[] pixels,
            int w,
            int h,
            ConditionReport report)
        {
            // Folded pocket card in bottom-left corner (parchment #D5CEBE, dark charcoal ink #23211E, zero numbers on body/skills!).
            const int cardX = 54;
            const int cardY = 66;
            const int cardW = 430;
            const int cardH = 290;

            FillRect(pixels, w, h, cardX - 3, cardY - 3, cardW + 6, cardH + 6, new Color32(28, 25, 22, 230));
            FillRect(pixels, w, h, cardX, cardY, cardW, cardH, new Color32(208, 200, 184, 242));
            // Fold crease line across middle of card:
            FillRect(pixels, w, h, cardX + 8, cardY + cardH / 2, cardW - 16, 1, new Color32(175, 166, 150, 255));

            var ink = new Color32(36, 33, 30, 255);
            var warnInk = new Color32(122, 43, 34, 255); // #7A2B22 blood/urgent ink

            var yTop = cardY + cardH - 26;
            DrawPixelString(pixels, w, h, cardX + 18, yTop, "CONDITION          " + report.Timestamp, ink, scale: 2);
            yTop -= 28;

            for (var i = 0; i < Mathf.Min(4, report.Body.Count); i++)
            {
                var line = report.Body[i];
                DrawPixelString(pixels, w, h, cardX + 18, yTop, Pad(line.Label, 11) + line.Text, line.IsWarning ? warnInk : ink, scale: 2);
                yTop -= 20;
            }

            yTop -= 8;
            for (var i = 0; i < report.Needs.Count; i++)
            {
                var line = report.Needs[i];
                DrawPixelString(pixels, w, h, cardX + 18, yTop, Pad(line.Label, 11) + line.Text, ink, scale: 2);
                yTop -= 20;
            }

            yTop -= 8;
            for (var i = 0; i < Mathf.Min(3, report.Proficiencies.Count); i++)
            {
                var line = report.Proficiencies[i];
                DrawPixelString(pixels, w, h, cardX + 18, yTop, Pad(line.Label, 11) + line.Text, ink, scale: 2);
                yTop -= 20;
            }
        }

        private static void DrawTimedActionBar(Color32[] pixels, int w, int h, float progress01)
        {
            const int bw = 220;
            const int bh = 16;
            var bx = (w - bw) / 2;
            var by = h / 2 - 48;
            FillRect(pixels, w, h, bx - 2, by - 2, bw + 4, bh + 4, new Color32(20, 22, 24, 210));
            FillRect(pixels, w, h, bx, by, Mathf.RoundToInt(bw * Mathf.Clamp01(progress01)), bh, new Color32(224, 138, 46, 235));
        }

        private static void DrawBottomPrompt(Color32[] pixels, int w, int h, string text)
        {
            var scale = 2;
            var charW = 6 * scale;
            var tw = text.Length * charW;
            var px = Mathf.Max(20, (w - tw) / 2);
            var py = 38;
            FillRect(pixels, w, h, px - 12, py - 8, tw + 24, 14 + 16, new Color32(18, 20, 22, 185));
            DrawPixelString(pixels, w, h, px, py, text.ToUpperInvariant(), new Color32(226, 224, 216, 255), scale);
        }

        private static void ApplyFadeToBlack(Color32[] pixels, float fade01)
        {
            var keep = Mathf.Clamp01(1f - fade01);
            for (var i = 0; i < pixels.Length; i++)
            {
                var c = pixels[i];
                pixels[i] = new Color32(
                    (byte)(c.r * keep),
                    (byte)(c.g * keep),
                    (byte)(c.b * keep),
                    255);
            }
        }

        private static void FillRect(Color32[] pixels, int w, int h, int rx, int ry, int rw, int rh, Color32 col)
        {
            var x0 = Mathf.Clamp(rx, 0, w);
            var x1 = Mathf.Clamp(rx + rw, 0, w);
            var y0 = Mathf.Clamp(ry, 0, h);
            var y1 = Mathf.Clamp(ry + rh, 0, h);
            var a = col.a / 255f;
            var invA = 1f - a;

            for (var y = y0; y < y1; y++)
            {
                var row = y * w;
                for (var x = x0; x < x1; x++)
                {
                    var dst = pixels[row + x];
                    pixels[row + x] = new Color32(
                        (byte)(dst.r * invA + col.r * a),
                        (byte)(dst.g * invA + col.g * a),
                        (byte)(dst.b * invA + col.b * a),
                        255);
                }
            }
        }

        private static string Pad(string s, int len) =>
            s.Length >= len ? s.Substring(0, len) : s.PadRight(len);

        private static void DrawPixelString(Color32[] pixels, int w, int h, int x, int y, string text, Color32 col, int scale)
        {
            var curX = x;
            for (var i = 0; i < text.Length; i++)
            {
                var rows = Glyph5x7(char.ToUpperInvariant(text[i]));
                for (var r = 0; r < 7; r++)
                {
                    var bits = rows[r];
                    for (var c = 0; c < 5; c++)
                    {
                        if (((bits >> (4 - c)) & 1) == 0) continue;
                        var px = curX + c * scale;
                        var py = y + (6 - r) * scale;
                        for (var sy = 0; sy < scale; sy++)
                        {
                            var yy = py + sy;
                            if (yy < 0 || yy >= h) continue;
                            for (var sx = 0; sx < scale; sx++)
                            {
                                var xx = px + sx;
                                if (xx >= 0 && xx < w) pixels[yy * w + xx] = col;
                            }
                        }
                    }
                }

                curX += 6 * scale;
            }
        }

        private static byte[] Glyph5x7(char ch)
        {
            switch (ch)
            {
                case 'A': return new byte[] { 14, 17, 17, 31, 17, 17, 17 };
                case 'B': return new byte[] { 30, 17, 17, 30, 17, 17, 30 };
                case 'C': return new byte[] { 14, 17, 16, 16, 16, 17, 14 };
                case 'D': return new byte[] { 30, 17, 17, 17, 17, 17, 30 };
                case 'E': return new byte[] { 31, 16, 16, 30, 16, 16, 31 };
                case 'F': return new byte[] { 31, 16, 16, 30, 16, 16, 16 };
                case 'G': return new byte[] { 14, 17, 16, 23, 17, 17, 14 };
                case 'H': return new byte[] { 17, 17, 17, 31, 17, 17, 17 };
                case 'I': return new byte[] { 14, 4, 4, 4, 4, 4, 14 };
                case 'J': return new byte[] { 7, 2, 2, 2, 18, 18, 12 };
                case 'K': return new byte[] { 17, 18, 20, 24, 20, 18, 17 };
                case 'L': return new byte[] { 16, 16, 16, 16, 16, 16, 31 };
                case 'M': return new byte[] { 17, 27, 21, 21, 17, 17, 17 };
                case 'N': return new byte[] { 17, 25, 21, 19, 17, 17, 17 };
                case 'O': return new byte[] { 14, 17, 17, 17, 17, 17, 14 };
                case 'P': return new byte[] { 30, 17, 17, 30, 16, 16, 16 };
                case 'Q': return new byte[] { 14, 17, 17, 17, 21, 18, 13 };
                case 'R': return new byte[] { 30, 17, 17, 30, 20, 18, 17 };
                case 'S': return new byte[] { 15, 16, 16, 14, 1, 1, 30 };
                case 'T': return new byte[] { 31, 4, 4, 4, 4, 4, 4 };
                case 'U': return new byte[] { 17, 17, 17, 17, 17, 17, 14 };
                case 'V': return new byte[] { 17, 17, 17, 17, 17, 10, 4 };
                case 'W': return new byte[] { 17, 17, 17, 21, 21, 27, 17 };
                case 'X': return new byte[] { 17, 17, 10, 4, 10, 17, 17 };
                case 'Y': return new byte[] { 17, 17, 10, 4, 4, 4, 4 };
                case 'Z': return new byte[] { 31, 1, 2, 4, 8, 16, 31 };
                case '0': return new byte[] { 14, 17, 19, 21, 25, 17, 14 };
                case '1': return new byte[] { 4, 12, 4, 4, 4, 4, 14 };
                case '2': return new byte[] { 14, 17, 1, 6, 8, 16, 31 };
                case '3': return new byte[] { 31, 2, 4, 6, 1, 17, 14 };
                case '4': return new byte[] { 2, 6, 10, 18, 31, 2, 2 };
                case '5': return new byte[] { 31, 16, 30, 1, 1, 17, 14 };
                case '6': return new byte[] { 6, 8, 16, 30, 17, 17, 14 };
                case '7': return new byte[] { 31, 1, 2, 4, 8, 8, 8 };
                case '8': return new byte[] { 14, 17, 17, 14, 17, 17, 14 };
                case '9': return new byte[] { 14, 17, 17, 15, 1, 2, 12 };
                case '[': return new byte[] { 14, 8, 8, 8, 8, 8, 14 };
                case ']': return new byte[] { 14, 2, 2, 2, 2, 2, 14 };
                case '(': return new byte[] { 2, 4, 8, 8, 8, 4, 2 };
                case ')': return new byte[] { 8, 4, 2, 2, 2, 4, 8 };
                case '-': return new byte[] { 0, 0, 0, 31, 0, 0, 0 };
                case ':': return new byte[] { 0, 4, 4, 0, 4, 4, 0 };
                case ',': return new byte[] { 0, 0, 0, 0, 4, 4, 8 };
                case '.': return new byte[] { 0, 0, 0, 0, 0, 4, 4 };
                case '&': return new byte[] { 12, 18, 20, 8, 21, 18, 13 };
                case '|': return new byte[] { 4, 4, 4, 4, 4, 4, 4 };
                case '<': return new byte[] { 2, 4, 8, 16, 8, 4, 2 };
                case '=': return new byte[] { 0, 0, 31, 0, 31, 0, 0 };
                default:  return new byte[] { 0, 0, 0, 0, 0, 0, 0 };
            }
        }

        // ================================================================================
        // SYNCHRONIZED 30.0-SECOND STEREO GAMEPLAY SOUNDTRACK WAV (44.1 kHz, 16-bit PCM)
        // ================================================================================
        private static void WriteGameplaySoundtrackWav(string wavPath)
        {
            const int sampleRate = 44100;
            var totalSamples = (int)(sampleRate * DurationSeconds);
            var left = new float[totalSamples];
            var right = new float[totalSamples];

            uint seed = 0xC01DFA11u;
            var windLowL = 0f;
            var windLowR = 0f;

            for (var i = 0; i < totalSamples; i++)
            {
                var t = i / (float)sampleRate;
                var nL = NextNoise(ref seed);
                var nR = NextNoise(ref seed);

                // 1. Thin valley wind & rain/snow ambience bed (quieter indoors 0..6.2s, crisper outdoors, stronger in winter 24.5..30s):
                var windCutoff = t < 6.2f ? 0.025f : (t >= 24.5f ? 0.085f : 0.055f);
                windLowL += (nL - windLowL) * windCutoff;
                windLowR += (nR - windLowR) * windCutoff;
                var windAmp = t < 6.2f ? 0.045f : (t >= 24.5f ? 0.14f : 0.08f);
                var sL = windLowL * windAmp;
                var sR = windLowR * windAmp;

                // 2. Shelter #E08A2E hearth fire crackle (0..7.5 s, panned slightly left as player turns):
                if (t < 7.5f)
                {
                    var fireDist = Mathf.Lerp(1.0f, 0.25f, Mathf.Clamp01((t - 3.5f) / 4.0f));
                    var pop = (NextNoise(ref seed) > 0.9965f) ? 0.35f : 0f;
                    var rumble = windLowL * 0.10f + pop;
                    sL += rumble * fireDist * 1.1f;
                    sR += rumble * fireDist * 0.7f;
                }

                // 3. Rummage search noise at pantry workbench (4.1..5.4 s):
                if (t >= 4.1f && t <= 5.4f)
                {
                    var rustle = Mathf.Sin(t * 24f) * nL * 0.09f;
                    sL += rustle;
                    sR += rustle;
                }

                // 4. Seasonal Footsteps (floorboards 5.6..7.8s, wet asphalt 8.0..18.8s & 19.0..22.4s, crisp packed snow 24.6..29.6s):
                sL += SampleFootsteps(t, nL, out var stepR, nR);
                sR += stepR;

                // 5. Unmistakable Zombie ALERT Breath-Catch + Cloth Rustle at t = 9.40 s (lt = 1.40 s)!
                if (t >= 9.40f && t <= 9.82f)
                {
                    var at = t - 9.40f;
                    var gaspEnv = at < 0.22f ? Mathf.Sin(at / 0.22f * Mathf.PI) : 0f;
                    var clothEnv = (at >= 0.18f && at < 0.36f) ? Mathf.Sin((at - 0.18f) / 0.18f * Mathf.PI) * 0.45f : 0f;
                    var formant = Mathf.Sin(2f * Mathf.PI * (640f + at * 540f) * at) * 0.32f;
                    var alertSig = (nL * 0.55f + formant) * gaspEnv + nR * clothEnv;
                    sL += alertSig * 0.55f;
                    sR += alertSig * 0.55f;
                }

                // 6. Pursuit vocalisation rasp (10.4..13.7 s & 14.2..17.3 s):
                if ((t >= 10.4f && t <= 13.7f) || (t >= 14.2f && t <= 17.3f))
                {
                    var mod = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 3.8f * t);
                    var rasp = (Mathf.Sin(2f * Mathf.PI * 195f * t) * 0.4f + nL * 0.35f) * mod * 0.14f;
                    sL += rasp * 0.9f;
                    sR += rasp * 1.1f;
                }

                // 7. Crowbar Swings & Heavy Flesh/Skull Impacts at t = 13.80 s and t = 17.40 s + Shove at t = 15.60 s:
                AddMeleeImpact(t, 13.80f, nL, ref sL, ref sR);
                AddShoveThud(t, 15.60f, nL, ref sL, ref sR);
                AddMeleeImpact(t, 17.40f, nL, ref sL, ref sR);

                // 8. Exertion mix state after two heavy swings (14.0..20.5 s: player breathing + subtle heartbeat):
                if (t >= 14.0f && t <= 20.5f)
                {
                    var exAmt = Mathf.Sin(Mathf.Clamp01((t - 14.0f) / 6.5f) * Mathf.PI);
                    var breath = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 0.65f * t)) * windLowL * 0.22f * exAmt;
                    var hbPhase = Mathf.Repeat(t * 1.95f, 1f);
                    var hb = (hbPhase < 0.08f ? Mathf.Sin(hbPhase / 0.08f * Mathf.PI) : 0f) * Mathf.Sin(2f * Mathf.PI * 58f * t) * 0.18f * exAmt;
                    sL += breath + hb;
                    sR += breath + hb;
                }

                // 9. Act 3: Bloated Zombie 15 m Low Internal Gurgle (19.0..24.4 s, panned slightly right):
                if (t >= 19.0f && t <= 24.4f)
                {
                    var gurgle = Mathf.Sin(2f * Mathf.PI * (64f + 13f * Mathf.Sin(2f * Mathf.PI * 2.9f * t)) * t) * 0.16f;
                    sL += gurgle * 0.65f;
                    sR += gurgle * 1.15f;
                }

                left[i] = Mathf.Clamp(sL, -0.95f, 0.95f);
                right[i] = Mathf.Clamp(sR, -0.95f, 0.95f);
            }

            using (var fs = new FileStream(wavPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs, Encoding.ASCII))
            {
                var dataBytes = totalSamples * 2 * 2;
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)2); // Stereo
                bw.Write(sampleRate);
                bw.Write(sampleRate * 4);
                bw.Write((short)4);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);

                for (var i = 0; i < totalSamples; i++)
                {
                    bw.Write((short)(left[i] * 32760f));
                    bw.Write((short)(right[i] * 32760f));
                }
            }
        }

        private static float SampleFootsteps(float t, float nL, out float outR, float nR)
        {
            outR = 0f;
            var active = (t >= 5.6f && t <= 7.8f)
                         || (t >= 8.1f && t <= 13.2f)
                         || (t >= 19.1f && t <= 22.3f)
                         || (t >= 24.7f && t <= 29.5f);
            if (!active) return 0f;

            var cadence = 0.58f;
            var phase = Mathf.Repeat(t, cadence);
            if (phase > 0.11f) return 0f;

            var env = Mathf.Exp(-phase * 36f);
            float sigL;
            float sigR;
            if (t < 7.9f)
            {
                // Timber floorboards thud + creak:
                var thud = Mathf.Sin(2f * Mathf.PI * 145f * phase) * 0.25f + nL * 0.10f;
                sigL = thud * env;
                sigR = thud * env;
            }
            else if (t >= 24.5f)
            {
                // Crisp winter packed snow crunch (high-frequency sparkle):
                sigL = nL * 0.24f * env;
                sigR = nR * 0.24f * env;
            }
            else
            {
                // Wet autumn asphalt/gravel step:
                sigL = (nL * 0.18f + Mathf.Sin(2f * Mathf.PI * 240f * phase) * 0.10f) * env;
                sigR = (nR * 0.18f + Mathf.Sin(2f * Mathf.PI * 240f * phase) * 0.10f) * env;
            }

            outR = sigR;
            return sigL;
        }

        private static void AddMeleeImpact(float t, float hitTime, float noise, ref float sL, ref float sR)
        {
            // Whoosh 0.12 s before impact + heavy wet skull crack at hitTime:
            if (t >= hitTime - 0.13f && t < hitTime)
            {
                var u = (t - (hitTime - 0.13f)) / 0.13f;
                var whoosh = noise * Mathf.Sin(u * Mathf.PI) * 0.22f;
                sL += whoosh * 0.7f;
                sR += whoosh * 1.2f;
            }
            else if (t >= hitTime && t <= hitTime + 0.18f)
            {
                var dt = t - hitTime;
                var env = Mathf.Exp(-dt * 26f);
                var crack = (Mathf.Sin(2f * Mathf.PI * 92f * dt) * 0.55f + noise * 0.45f) * env * 0.65f;
                sL += crack;
                sR += crack;
            }
        }

        private static void AddShoveThud(float t, float shoveTime, float noise, ref float sL, ref float sR)
        {
            if (t >= shoveTime && t <= shoveTime + 0.14f)
            {
                var dt = t - shoveTime;
                var thud = (Mathf.Sin(2f * Mathf.PI * 75f * dt) * 0.5f + noise * 0.2f) * Mathf.Exp(-dt * 24f) * 0.45f;
                sL += thud;
                sR += thud;
            }
        }

        private static float NextNoise(ref uint s)
        {
            s ^= s << 13;
            s ^= s >> 17;
            s ^= s << 5;
            return ((s & 0xFFFFu) / 32767.5f) - 1f;
        }
    }
}
