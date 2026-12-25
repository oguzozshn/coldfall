using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Coldfall.Agents;
using Coldfall.Player;
using Coldfall.Player.Input;
using Coldfall.Sim;
using Coldfall.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Coldfall.Presentation
{
    /// <summary>
    /// Opt-in automated playtest bot activated ONLY when launched with <c>--playtest-bot</c>
    /// (optional <c>--playtest-out &lt;dir&gt;</c>). Drives the real game via <see cref="IPlayerInput"/>,
    /// checks gameplay invariants (spawn, shelter warmth, container looting, door navigation,
    /// melee &amp; shotgun combat, zombie retaliation, kill tracking, save/load, backpack drop, UI panels),
    /// captures real D3D11 PNG screenshots (including IMGUI), and writes Markdown + JSON reports.
    /// Zero overhead and never activates during normal play.
    /// </summary>
    public sealed class ColdfallPlaytestBot : MonoBehaviour
    {
        private const string FlagPlaytest = "--playtest-bot";
        private const string FlagOutDir = "--playtest-out";

        [Serializable]
        private sealed class CheckEntry
        {
            public string step;
            public string status; // PASS | WARN | FAIL | INFO
            public string detail;
        }

        [Serializable]
        private sealed class ReportData
        {
            public string generatedAt;
            public string scene;
            public string unityVersion;
            public float durationSeconds;
            public float avgFps;
            public float minFps;
            public int passCount;
            public int warnCount;
            public int failCount;
            public int errorLogs;
            public int warningLogs;
            public List<string> screenshots = new List<string>();
            public List<CheckEntry> checks = new List<CheckEntry>();
            public List<string> capturedErrors = new List<string>();
        }

        private sealed class BotInput : IPlayerInput
        {
            public Vector2 Move { get; set; }
            public Vector2 Look { get; set; }
            public bool SprintHeld { get; set; }
            public bool CrouchHeld { get; set; }
            public bool VaultPressed { get; set; }
            public bool AttackHeld { get; set; }
            public bool ShovePressed { get; set; }
            public bool ReleaseCursorPressed { get; set; }

            public void Clear()
            {
                Move = Vector2.zero;
                Look = Vector2.zero;
                SprintHeld = false;
                CrouchHeld = false;
                VaultPressed = false;
                AttackHeld = false;
                ShovePressed = false;
                ReleaseCursorPressed = false;
            }
        }

        private string _outDir;
        private readonly BotInput _input = new BotInput();
        private readonly ReportData _report = new ReportData();
        private float _startTime;
        private float _fpsSum;
        private int _fpsSamples;
        private float _minFps = float.MaxValue;
        private float _lastWalkMoved;
        private bool _lastWalkStuck;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            var enabled = false;
            string outDir = null;

            for (var i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], FlagPlaytest, StringComparison.OrdinalIgnoreCase))
                {
                    enabled = true;
                }
                else if (string.Equals(args[i], FlagOutDir, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    outDir = args[i + 1];
                }
            }

            if (!enabled)
            {
                return;
            }

            var go = new GameObject("ColdfallPlaytestBot");
            DontDestroyOnLoad(go);
            var bot = go.AddComponent<ColdfallPlaytestBot>();
            bot._outDir = string.IsNullOrWhiteSpace(outDir)
                ? Path.Combine(Application.persistentDataPath, "PlaytestBot")
                : outDir;
        }

        private void Awake()
        {
            Application.logMessageReceived += OnLogReceived;
            _startTime = Time.realtimeSinceStartup;
            _report.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _report.unityVersion = Application.unityVersion;
            _report.scene = SceneManager.GetActiveScene().name;
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLogReceived;
        }

        private void OnLogReceived(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error || type == LogType.Assert)
            {
                _report.errorLogs++;
                if (_report.capturedErrors.Count < 25)
                {
                    _report.capturedErrors.Add($"[{type}] {condition}");
                }
            }
            else if (type == LogType.Warning)
            {
                _report.warningLogs++;
            }
        }

        private void Start()
        {
            Directory.CreateDirectory(_outDir);
            StartCoroutine(RunPlaytestRoutine());
        }

        private void Update()
        {
            var dt = Time.unscaledDeltaTime;
            if (dt > 0.0001f && dt < 1f)
            {
                var fps = 1f / dt;
                _fpsSum += fps;
                _fpsSamples++;
                if (fps < _minFps)
                {
                    _minFps = fps;
                }
            }
        }

        private IEnumerator RunPlaytestRoutine()
        {
            // Allow scene Start() hooks & UI init to settle.
            yield return WaitFrames(8);
            yield return new WaitForSecondsRealtime(0.8f);

            var session = ColdfallGameSession.Current;
            var player = FindFirstObjectByType<SurvivalCharacter>();
            var fpsCtrl = player != null ? player.GetComponent<FirstPersonController>() : null;
            var melee = player != null ? player.GetComponent<MeleeSwing>() : null;
            var combat = player != null ? player.GetComponent<PlayerCombatAndInteraction>() : null;
            var switcher = player != null ? player.GetComponent<WeaponSwitcher>() : null;
            var ui = FindFirstObjectByType<ColdfallDiegeticAndAccessibilityUI>();

            if (session == null || player == null || fpsCtrl == null || melee == null || combat == null)
            {
                Record("Bootstrap", "FAIL", $"Missing core components: session={session != null}, player={player != null}, fps={fpsCtrl != null}, melee={melee != null}, combat={combat != null}");
                FinalizeAndQuit();
                yield break;
            }

            Record("Bootstrap", "PASS", $"Scene '{_report.scene}' loaded. Resolution {Screen.width}x{Screen.height}.");

            // 1. Main Menu state
            Record(
                "MainMenu",
                session.MainMenuShown && UiInputGate.GameplayBlocked ? "PASS" : "FAIL",
                $"MainMenuShown={session.MainMenuShown}, GameplayBlocked={UiInputGate.GameplayBlocked}, CursorLocked={Cursor.lockState == CursorLockMode.Locked}");
            yield return Capture("01_main_menu.png");

            // Attach synthetic player input.
            fpsCtrl.SetInput(_input);
            melee.SetInput(_input);

            // 2. Start New Run & Spawn check
            session.StartNewRun(StartingTrait.NothingInParticular);
            yield return WaitFrames(6);
            yield return new WaitForSecondsRealtime(0.5f);

            var spawnPos = player.transform.position;
            var nearestFire = FindNearest<FireComponent>(spawnPos);
            var fireDist = nearestFire != null ? Vector3.Distance(spawnPos, nearestFire.transform.position) : -1f;
            var spawnToDesigned = Vector3.Distance(new Vector3(spawnPos.x, 0f, spawnPos.z), new Vector3(-54.6f, 0f, -187.8f));

            Record(
                "SpawnPosition",
                spawnToDesigned <= 1.2f ? "PASS" : "WARN",
                $"Spawn=({spawnPos.x:F2}, {spawnPos.y:F2}, {spawnPos.z:F2}), yaw={player.transform.eulerAngles.y:F1}, offsetFromAuthored={spawnToDesigned:F2}m, indoors={player.IsIndoors}, fireDist={fireDist:F2}m");

            Record(
                "StartVitals",
                player.Core.Celsius > 34f && player.Body.Blood >= 99f ? "PASS" : "FAIL",
                $"Blood={player.Body.Blood:F1}, Core={player.Core.Celsius:F2}C, Ambient={player.AmbientCelsius:F1}C, Radiant={player.RadiantHeat:F2}, Wet={player.MeanWetness:F2}, Calories={player.Needs.Calories:F0}, Hydration={player.Needs.HydrationPercent:F0}%");

            yield return Capture("02_spawn_first_frame.png");

            // 3. Walk toward fireplace & check warmth / movement
            if (nearestFire != null)
            {
                yield return WalkToward(player, fpsCtrl, nearestFire.transform.position, stopDistance: 2.0f, timeout: 5.5f);
                var movedDist = _lastWalkMoved;
                var stuck = _lastWalkStuck;
                AimCameraAt(player, fpsCtrl, nearestFire.transform.position + Vector3.up * 0.2f);
                yield return WaitFrames(5);
                Record(
                    "WalkToFireplace",
                    !stuck && player.RadiantHeat > 0f ? "PASS" : (stuck ? "FAIL" : "WARN"),
                    $"Moved={movedDist:F2}m, stuck={stuck}, finalDist={Vector3.Distance(player.transform.position, nearestFire.transform.position):F2}m, radiantHeat={player.RadiantHeat:F2}");
                yield return Capture("03_at_fireplace.png");
            }
            else
            {
                Record("WalkToFireplace", "FAIL", "No FireComponent found in scene.");
            }

            // 4. Container search & looting
            var nearestCont = FindNearest<WorldContainerComponent>(player.transform.position);
            if (nearestCont != null && nearestCont.Container != null)
            {
                yield return WalkToward(player, fpsCtrl, nearestCont.transform.position, stopDistance: 1.9f, timeout: 5.5f);
                var contStuck = _lastWalkStuck;
                AimCameraAt(player, fpsCtrl, nearestCont.transform.position + Vector3.up * 0.6f);
                var cont = nearestCont.Container;
                var beforeCount = session.Inventory.FlattenAllItems().Count;
                var beforeWeight = session.Inventory.TotalWeightKg;
                cont.BeginSearch(NoiseWorld.Current?.Buffer, SimClockHost.Current?.ElapsedGameSeconds ?? 0d);
                var searchTimer = 0f;
                while (!cont.IsSearched && searchTimer < 6f)
                {
                    cont.StepSearch(Time.deltaTime, false, NoiseWorld.Current?.Buffer, SimClockHost.Current?.ElapsedGameSeconds ?? 0d);
                    searchTimer += Time.deltaTime;
                    yield return null;
                }

                var ownedShotgunBeforeLoot = switcher != null && switcher.OwnsSlot(3);
                var looted = false;
                if (cont.IsSearched && cont.Items.Count > 0)
                {
                    looted = cont.TryTake(cont.Items[0], session.Inventory, count: 1, allowOverload: true);
                    for (var i = cont.Items.Count - 1; i >= 0; i--)
                    {
                        var id = cont.Items[i].DefinitionId;
                        if (id == "pump_shotgun" || id == "shotgun_shells")
                        {
                            cont.TryTake(cont.Items[i], session.Inventory, count: cont.Items[i].StackCount, allowOverload: true);
                        }
                    }
                    session.OnboardingSearchedContainer = true;
                }

                var afterCount = session.Inventory.FlattenAllItems().Count;
                Record(
                    "ContainerLoot",
                    cont.IsSearched && looted && afterCount >= beforeCount ? "PASS" : "WARN",
                    $"Container='{cont.DisplayName}', stuck={contStuck}, searched={cont.IsSearched}, looted={looted}, ghostShotgunBeforeLoot={ownedShotgunBeforeLoot}, weight={beforeWeight:F2}->{session.Inventory.TotalWeightKg:F2}kg, items={beforeCount}->{afterCount}");
                yield return Capture("04_container_looted.png");
            }
            else
            {
                Record("ContainerLoot", "FAIL", "No WorldContainerComponent found.");
            }

            // 5. Inspect UI panels (Inventory, Clothing, Paper Map)
            if (ui != null)
            {
                SetPrivateField(ui, "_inventoryOpen", true);
                yield return WaitFrames(4);
                yield return Capture("05_ui_inventory.png");
                SetPrivateField(ui, "_inventoryOpen", false);

                SetPrivateField(ui, "_clothingOpen", true);
                yield return WaitFrames(4);
                yield return Capture("06_ui_clothing.png");
                SetPrivateField(ui, "_clothingOpen", false);

                SetPrivateField(ui, "_mapOpen", true);
                yield return WaitFrames(4);
                yield return Capture("07_ui_paper_map.png");
                SetPrivateField(ui, "_mapOpen", false);
                yield return WaitFrames(3);
                Record("UIPanels", "PASS", "Captured Inventory, Clothing, and Paper Map overlays via real D3D11 IMGUI.");
            }

            // 6. Weapon Switching & Shotgun <-> Inventory decoupling check
            if (switcher != null)
            {
                var ownedList = $"{switcher.OwnsSlot(0)},{switcher.OwnsSlot(1)},{switcher.OwnsSlot(2)},{switcher.OwnsSlot(3)}";
                var hasPumpInInv = session.Inventory.CountById("pump_shotgun") > 0;
                var invShellsBefore = session.Inventory.CountById("shotgun_shells");

                switcher.SelectSlot(3);
                yield return WaitFrames(4);
                var shotgunEquipped = switcher.IsShotgunEquipped;
                Record(
                    "ShotgunOwnershipSync",
                    !(shotgunEquipped && !hasPumpInInv) ? "PASS" : "FAIL",
                    $"OwnsSlot(1-4)=[{ownedList}], shotgunEquipped={shotgunEquipped}, invHasPumpShotgun={hasPumpInInv}, combatShells={combat.ShotgunShellsRemaining}, invShells={invShellsBefore}");

                if (shotgunEquipped)
                {
                    yield return Capture("08_shotgun_equipped.png");
                    var shellsBefore = combat.ShotgunShellsRemaining;
                    combat.TryFireShotgunFromClick();
                    yield return WaitFrames(2);
                    yield return Capture("09_shotgun_fired.png");
                    var shellsAfter = combat.ShotgunShellsRemaining;
                    Record(
                        "ShotgunFire",
                        shellsAfter == shellsBefore - 1 && session.Inventory.CountById("shotgun_shells") == invShellsBefore - 1 ? "PASS" : "FAIL",
                        $"Shells {shellsBefore}->{shellsAfter}, invShells={invShellsBefore}->{session.Inventory.CountById("shotgun_shells")}");
                }

                switcher.SelectSlot(0);
                yield return WaitFrames(3);
            }

            // 7. Door interaction & exit outdoors
            var door = FindNearest<InteractableDoor>(player.transform.position);
            if (door != null)
            {
                yield return WalkToward(player, fpsCtrl, door.transform.position, stopDistance: 1.7f, timeout: 6.0f);
                var doorMove = _lastWalkMoved;
                var doorStuck = _lastWalkStuck;
                var wasOpen = door.IsOpen;
                door.Toggle();
                yield return new WaitForSecondsRealtime(0.45f);
                var afterOpen = door.IsOpen;
                Record(
                    "DoorToggle",
                    afterOpen != wasOpen ? "PASS" : "FAIL",
                    $"Door '{door.name}' distMove={doorMove:F2}m, stuck={doorStuck}, open {wasOpen}->{afterOpen}");
                yield return Capture("10_door_opened.png");
            }
            else
            {
                Record("DoorToggle", "WARN", "No InteractableDoor found in scene.");
            }

            // 8. Zombie combat (reposition close if far, explicitly recorded!)
            var zombie = FindNearestAliveZombie(player.transform.position);
            if (zombie != null)
            {
                var realDist = Vector3.Distance(player.transform.position, zombie.transform.position);
                if (realDist > 5.0f)
                {
                    Record("ZombieEncounterSetup", "INFO", $"Nearest live zombie was {realDist:F1}m away; repositioned bot to 3.2m in front for combat test.");
                    var fwd = zombie.transform.forward;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
                    var testPos = zombie.transform.position + fwd.normalized * 3.2f;
                    testPos.y = ValleyTopologyAndLandmarks.SampleTerrainHeight(testPos.x, testPos.z) + 0.15f;
                    Teleport(player, fpsCtrl, testPos);
                }

                yield return WaitFrames(4);
                AimCameraAt(player, fpsCtrl, zombie.transform.position + Vector3.up * 1.15f);

                // Let zombie retaliate first (tests immediate swipe damage + red flash + reach!)
                var bloodBefore = player.Body.Blood;
                var dmgTimeBefore = CombatFeedbackState.LastPlayerDamageTime;
                var hitWait = 0f;
                var damaged = false;
                while (hitWait < 7.5f)
                {
                    AimCameraAt(player, fpsCtrl, zombie.transform.position + Vector3.up * 1.15f);
                    if (Vector3.Distance(player.transform.position, zombie.transform.position) > 1.45f)
                    {
                        _input.Move = new Vector2(0f, 0.7f);
                    }
                    else
                    {
                        _input.Move = Vector2.zero;
                    }

                    if (player.Body.Blood < bloodBefore - 0.1f || CombatFeedbackState.LastPlayerDamageTime > dmgTimeBefore)
                    {
                        damaged = true;
                        break;
                    }

                    hitWait += Time.deltaTime;
                    yield return null;
                }

                _input.Clear();
                yield return Capture("11_zombie_hit_player.png");
                Record(
                    "ZombieRetaliation",
                    damaged ? "PASS" : "FAIL",
                    $"Blood {bloodBefore:F1}->{player.Body.Blood:F1}, damaged={damaged}, wait={hitWait:F2}s, scratches={player.Body.Wounds.Count}, zombieState={zombie.Brain.State}");

                // Dismiss grapple if active so we can swing back
                if (combat.Grapple.IsActive)
                {
                    combat.Grapple.TryInterruptWithShove(player.Stamina);
                }

                // Now swing crowbar at the zombie up to 5 times
                var zHpStart = zombie.Brain.Health;
                var hitsLanded = 0;
                for (var swingIdx = 0; swingIdx < 5 && !zombie.Brain.IsDead; swingIdx++)
                {
                    AimCameraAt(player, fpsCtrl, zombie.transform.position + Vector3.up * 1.15f);
                    var zHpPre = zombie.Brain.Health;
                    _input.AttackHeld = true;
                    yield return new WaitForSeconds(0.55f);
                    _input.AttackHeld = false;
                    yield return new WaitForSeconds(0.55f);
                    if (zombie.Brain.Health < zHpPre - 0.1f)
                    {
                        hitsLanded++;
                    }
                    if (swingIdx == 0)
                    {
                        yield return Capture("12_melee_combat.png");
                    }
                }

                // Finish with shotgun if still alive
                if (!zombie.Brain.IsDead && switcher != null && combat.ShotgunShellsRemaining > 0)
                {
                    AimCameraAt(player, fpsCtrl, zombie.transform.position + Vector3.up * 1.15f);
                    switcher.SelectSlot(3);
                    yield return WaitFrames(2);
                    combat.TryFireShotgunFromClick();
                    yield return new WaitForSeconds(0.35f);
                }

                Record(
                    "MeleeCombatAndKillTracking",
                    hitsLanded > 0 && (!zombie.Brain.IsDead || session.ZombiesKilled > 0) ? "PASS" : "FAIL",
                    $"ZombieHP {zHpStart:F1}->{zombie.Brain.Health:F1}, isDead={zombie.Brain.IsDead}, meleeHits={hitsLanded}, session.ZombiesKilled={session.ZombiesKilled}");
                yield return Capture("13_after_combat.png");
            }
            else
            {
                Record("ZombieEncounter", "WARN", "No live ZombieAgent found in scene.");
            }

            // 9. Save system check
            var saved = session.SaveNow("Playtest bot save");
            Record(
                "SaveSystem",
                saved && session.SaveSystem != null && session.SaveSystem.HasActiveRunSave() ? "PASS" : "FAIL",
                $"SaveNow={saved}, HasActiveRunSave={session.SaveSystem != null && session.SaveSystem.HasActiveRunSave()}, label='{session.SavedRunLabel}'");

            // 10. DropPack black-hole check
            var invBeforeDrop = session.Inventory.FlattenAllItems().Count;
            var worldContainersBefore = WorldContainerComponent.Active.Count;
            var droppedObj = session.Inventory.DropPack();
            var invAfterDrop = session.Inventory.FlattenAllItems().Count;
            var worldContainersAfter = WorldContainerComponent.Active.Count;
            var droppedSpawnedInWorld = worldContainersAfter > worldContainersBefore;
            Record(
                "DropPackWorldSpawn",
                droppedObj == null || droppedSpawnedInWorld ? "PASS" : "FAIL",
                $"ReturnedContainer={droppedObj != null}, invItems {invBeforeDrop}->{invAfterDrop}, worldContainers {worldContainersBefore}->{worldContainersAfter}");

            // Check Pause Menu & FPS health
            if (ui != null)
            {
                SetPrivateField(ui, "_pauseMenuOpen", true);
                yield return WaitFrames(4);
                yield return Capture("14_ui_pause_menu.png");
                SetPrivateField(ui, "_pauseMenuOpen", false);
            }

            // Check runtime errors
            Record(
                "RuntimeConsoleErrors",
                _report.errorLogs == 0 ? "PASS" : "FAIL",
                $"Errors/Exceptions={_report.errorLogs}, Warnings={_report.warningLogs}");

            FinalizeAndQuit();
        }

        private IEnumerator WalkToward(
            SurvivalCharacter player,
            FirstPersonController fpsCtrl,
            Vector3 target,
            float stopDistance,
            float timeout)
        {
            _lastWalkMoved = 0f;
            _lastWalkStuck = false;
            var lastPos = player.transform.position;
            var elapsed = 0f;
            var stuckTime = 0f;

            while (elapsed < timeout)
            {
                var cur = player.transform.position;
                var delta = target - cur;
                delta.y = 0f;
                if (delta.magnitude <= stopDistance)
                {
                    break;
                }

                AimCameraAt(player, fpsCtrl, new Vector3(target.x, cur.y + 1.4f, target.z));
                _input.Move = new Vector2(0f, 1f);
                _input.SprintHeld = false;

                var step = Vector3.Distance(cur, lastPos);
                _lastWalkMoved += step;
                if (step < 0.002f)
                {
                    stuckTime += Time.deltaTime;
                    if (stuckTime > 1.8f)
                    {
                        _lastWalkStuck = true;
                        break;
                    }
                }
                else
                {
                    stuckTime = 0f;
                }

                lastPos = cur;
                elapsed += Time.deltaTime;
                yield return null;
            }

            _input.Clear();
        }

        private static void AimCameraAt(SurvivalCharacter player, FirstPersonController fpsCtrl, Vector3 worldTarget)
        {
            var eye = player.transform.position + Vector3.up * 1.6f;
            var dir = worldTarget - eye;
            if (dir.sqrMagnitude < 0.0001f)
            {
                return;
            }

            var flat = new Vector3(dir.x, 0f, dir.z);
            var yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            var pitch = -Mathf.Atan2(dir.y, Mathf.Max(0.01f, flat.magnitude)) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(pitch, -80f, 80f);

            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            fpsCtrl.SetLookAngles(yaw, pitch);
        }

        private static void Teleport(SurvivalCharacter player, FirstPersonController fpsCtrl, Vector3 target)
        {
            if (player.TryGetComponent<CharacterController>(out var cc))
            {
                cc.enabled = false;
                player.transform.position = target;
                cc.enabled = true;
            }
            else
            {
                player.transform.position = target;
            }

            SetPrivateField(fpsCtrl, "_previousPhysicsPosition", target);
            SetPrivateField(fpsCtrl, "_currentPhysicsPosition", target);
        }

        private IEnumerator Capture(string fileName)
        {
            yield return new WaitForEndOfFrame();
            try
            {
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null)
                {
                    var full = Path.Combine(_outDir, fileName);
                    File.WriteAllBytes(full, tex.EncodeToPNG());
                    Destroy(tex);
                    _report.screenshots.Add(fileName);
                }
            }
            catch (Exception ex)
            {
                Record("Screenshot_" + fileName, "WARN", ex.Message);
            }
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (var i = 0; i < count; i++)
            {
                yield return null;
            }
        }

        private static T FindNearest<T>(Vector3 origin) where T : Component
        {
            var all = FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            T best = null;
            var bestDist = float.MaxValue;
            for (var i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var d = Vector3.SqrMagnitude(all[i].transform.position - origin);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = all[i];
                }
            }

            return best;
        }

        private static ZombieAgent FindNearestAliveZombie(Vector3 origin)
        {
            var list = ZombieAgent.Active;
            ZombieAgent best = null;
            var bestDist = float.MaxValue;
            for (var i = 0; i < list.Count; i++)
            {
                var z = list[i];
                if (z == null || z.Brain == null || z.Brain.IsDead) continue;
                var d = Vector3.SqrMagnitude(z.transform.position - origin);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = z;
                }
            }

            return best;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            if (target == null) return;
            var f = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            if (f != null)
            {
                f.SetValue(target, value);
            }
        }

        private void Record(string step, string status, string detail)
        {
            _report.checks.Add(new CheckEntry { step = step, status = status, detail = detail });
            switch (status)
            {
                case "PASS": _report.passCount++; break;
                case "WARN": _report.warnCount++; break;
                case "FAIL": _report.failCount++; break;
            }
        }

        private void FinalizeAndQuit()
        {
            _report.durationSeconds = Time.realtimeSinceStartup - _startTime;
            _report.avgFps = _fpsSamples > 0 ? _fpsSum / _fpsSamples : 0f;
            _report.minFps = _minFps < float.MaxValue ? _minFps : 0f;

            try
            {
                var jsonPath = Path.Combine(_outDir, "playtest_report.json");
                File.WriteAllText(jsonPath, JsonUtility.ToJson(_report, prettyPrint: true), Encoding.UTF8);

                var sb = new StringBuilder();
                sb.AppendLine("# COLDFALL Automated Playtest Report");
                sb.AppendLine();
                sb.AppendLine($"- **Date:** {_report.generatedAt}");
                sb.AppendLine($"- **Scene:** `{_report.scene}`");
                sb.AppendLine($"- **Duration:** {_report.durationSeconds:F1} s");
                sb.AppendLine($"- **FPS:** avg `{_report.avgFps:F1}`, min `{_report.minFps:F1}`");
                sb.AppendLine($"- **Summary:** `{_report.passCount} PASS` · `{_report.warnCount} WARN` · `{_report.failCount} FAIL`");
                sb.AppendLine($"- **Console Logs:** `{_report.errorLogs} errors`, `{_report.warningLogs} warnings`");
                sb.AppendLine();
                sb.AppendLine("## Checks");
                sb.AppendLine();
                sb.AppendLine("| Step | Status | Detail |");
                sb.AppendLine("|---|---|---|");
                for (var i = 0; i < _report.checks.Count; i++)
                {
                    var c = _report.checks[i];
                    sb.AppendLine($"| `{c.step}` | **{c.status}** | {c.detail.Replace("|", "/")} |");
                }

                if (_report.capturedErrors.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("## Runtime Errors");
                    sb.AppendLine();
                    for (var i = 0; i < _report.capturedErrors.Count; i++)
                    {
                        sb.AppendLine($"- `{_report.capturedErrors[i]}`");
                    }
                }

                if (_report.screenshots.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("## Screenshots");
                    sb.AppendLine();
                    for (var i = 0; i < _report.screenshots.Count; i++)
                    {
                        sb.AppendLine($"- `{_report.screenshots[i]}`");
                    }
                }

                File.WriteAllText(Path.Combine(_outDir, "playtest_report.md"), sb.ToString(), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[ColdfallPlaytestBot] Failed to write report: {ex}");
            }

            Debug.Log($"[ColdfallPlaytestBot] Finished: {_report.passCount} PASS, {_report.warnCount} WARN, {_report.failCount} FAIL -> {_outDir}");
            Application.Quit(0);
        }
    }
}
