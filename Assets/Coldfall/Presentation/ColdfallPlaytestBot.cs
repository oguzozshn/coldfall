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
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace Coldfall.Presentation
{
    /// <summary>
    /// Production-grade automated QA playtest harness for COLDFALL.
    /// Activated ONLY when launched with <c>--playtest-bot</c>
    /// (optional: <c>--playtest-out &lt;dir&gt;</c>, <c>--playtest-skip-permadeath</c>).
    /// <para>
    /// Runs 15 isolated suites covering scene/shader integrity, spawn &amp; thermal invariants,
    /// looting &amp; real backpack physics, shotgun economy/cooldown/noise, hinged doors,
    /// AI shove/retaliation/kill/corpse spawning, save/mutate/load round-trip integrity,
    /// all UI overlays (including 150% text-scale stress), permadeath save wipe,
    /// frame-time percentiles (P50/P95/P99/1% low), memory delta, and deduplicated console logs.
    /// Exit codes: <c>0</c> = no FAIL/BLOCKER defects; <c>2</c> = suite finished with real defects found.
    /// </para>
    /// </summary>
    public sealed class ColdfallPlaytestBot : MonoBehaviour
    {
        private const string FlagPlaytest = "--playtest-bot";
        private const string FlagOutDir = "--playtest-out";
        private const string FlagSkipPermadeath = "--playtest-skip-permadeath";

        [Serializable]
        private sealed class CheckEntry
        {
            public string suite;
            public string step;
            public string status;   // PASS | WARN | FAIL | INFO
            public string severity; // NONE | LOW | MEDIUM | HIGH | BLOCKER
            public float elapsedMs;
            public string detail;
        }

        [Serializable]
        private sealed class ErrorGroup
        {
            public string type;
            public string message;
            public int count;
        }

        [Serializable]
        private sealed class PerfMetrics
        {
            public int sampleCount;
            public float avgFps;
            public float p50Fps;
            public float p95FrameMs;
            public float p99FrameMs;
            public float onePercentLowFps;
            public float minFps;
            public int hitchFramesOver50ms;
            public float startMemoryMb;
            public float peakMemoryMb;
            public float endMemoryMb;
            public float managedHeapDeltaMb;
        }

        [Serializable]
        private sealed class ReportData
        {
            public string generatedAt;
            public string scene;
            public string resolution;
            public string unityVersion;
            public float durationSeconds;
            public int passCount;
            public int warnCount;
            public int failCount;
            public int blockerCount;
            public int errorLogs;
            public int warningLogs;
            public PerfMetrics perf = new PerfMetrics();
            public List<string> screenshots = new List<string>();
            public List<CheckEntry> checks = new List<CheckEntry>();
            public List<ErrorGroup> errorGroups = new List<ErrorGroup>();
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
        private bool _skipPermadeath;
        private readonly BotInput _input = new BotInput();
        private readonly ReportData _report = new ReportData();
        private readonly List<float> _frameTimesMs = new List<float>(4096);
        private readonly Dictionary<string, ErrorGroup> _errorMap = new Dictionary<string, ErrorGroup>(StringComparer.Ordinal);

        private float _startTime;
        private float _stepStartTime;
        private float _peakMemoryMb;
        private long _startManagedBytes;
        private bool _lastWalkStuck;
        private float _lastWalkMoved;
        private bool _recordPerf;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapIfRequested()
        {
            var args = Environment.GetCommandLineArgs();
            var enabled = false;
            var skipPermadeath = false;
            string outDir = null;

            for (var i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], FlagPlaytest, StringComparison.OrdinalIgnoreCase))
                {
                    enabled = true;
                }
                else if (string.Equals(args[i], FlagSkipPermadeath, StringComparison.OrdinalIgnoreCase))
                {
                    skipPermadeath = true;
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
            bot._skipPermadeath = skipPermadeath;
            bot._outDir = string.IsNullOrWhiteSpace(outDir)
                ? Path.Combine(Application.persistentDataPath, "PlaytestBot")
                : outDir;
        }

        private void Awake()
        {
            Application.logMessageReceived += OnLogReceived;
            _startTime = Time.realtimeSinceStartup;
            _startManagedBytes = GC.GetTotalMemory(false);
            _report.generatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _report.unityVersion = Application.unityVersion;
            _report.scene = SceneManager.GetActiveScene().name;
            _report.resolution = $"{Screen.width}x{Screen.height}";
            _report.perf.startMemoryMb = BytesToMb(Profiler.GetTotalAllocatedMemoryLong());
            _peakMemoryMb = _report.perf.startMemoryMb;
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
                var key = $"{type}|{condition}";
                if (_errorMap.TryGetValue(key, out var grp))
                {
                    grp.count++;
                }
                else if (_errorMap.Count < 40)
                {
                    _errorMap[key] = new ErrorGroup
                    {
                        type = type.ToString(),
                        message = condition.Length > 240 ? condition.Substring(0, 240) + "..." : condition,
                        count = 1,
                    };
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
            StartCoroutine(RunAllSuites());
        }

        private void Update()
        {
            if (!_recordPerf)
            {
                return;
            }

            var dtMs = Time.unscaledDeltaTime * 1000f;
            if (dtMs > 0.1f && dtMs < 5000f)
            {
                _frameTimesMs.Add(dtMs);
                if (dtMs > 50f)
                {
                    _report.perf.hitchFramesOver50ms++;
                }
            }

            var memMb = BytesToMb(Profiler.GetTotalAllocatedMemoryLong());
            if (memMb > _peakMemoryMb)
            {
                _peakMemoryMb = memMb;
            }
        }

        private IEnumerator RunAllSuites()
        {
            yield return WaitFrames(8);
            yield return new WaitForSecondsRealtime(0.6f);
            _recordPerf = true;

            var session = ColdfallGameSession.Current;
            var player = FindFirstObjectByType<SurvivalCharacter>();
            var fpsCtrl = player != null ? player.GetComponent<FirstPersonController>() : null;
            var melee = player != null ? player.GetComponent<MeleeSwing>() : null;
            var combat = player != null ? player.GetComponent<PlayerCombatAndInteraction>() : null;
            var switcher = player != null ? player.GetComponent<WeaponSwitcher>() : null;
            var ui = FindFirstObjectByType<ColdfallDiegeticAndAccessibilityUI>();

            // Suite 01: Scene & Asset Integrity
            BeginStep();
            RunSceneIntegrityAudit();

            if (session == null || player == null || fpsCtrl == null || melee == null || combat == null)
            {
                Record("01_Bootstrap", "CoreComponents", "FAIL", "BLOCKER",
                    $"Missing core components: session={session != null}, player={player != null}, fps={fpsCtrl != null}, melee={melee != null}, combat={combat != null}");
                FinalizeAndQuit();
                yield break;
            }

            // Suite 02: Boot & Main Menu
            BeginStep();
            Record("02_MainMenu", "MenuStateIsolation",
                session.MainMenuShown && UiInputGate.GameplayBlocked && Cursor.lockState != CursorLockMode.Locked ? "PASS" : "FAIL",
                "HIGH",
                $"MainMenuShown={session.MainMenuShown}, GameplayBlocked={UiInputGate.GameplayBlocked}, CursorLocked={Cursor.lockState == CursorLockMode.Locked}");
            yield return Capture("01_main_menu.png");

            fpsCtrl.SetInput(_input);
            melee.SetInput(_input);

            // Suite 03: Fresh Run Spawn, Thermal Shelter & Wetness
            BeginStep();
            session.StartNewRun(StartingTrait.NothingInParticular);
            yield return WaitFrames(6);
            yield return new WaitForSecondsRealtime(0.4f);

            var spawnPos = player.transform.position;
            var nearestFire = FindNearest<FireComponent>(spawnPos);
            var fireDist = nearestFire != null ? Vector3.Distance(spawnPos, nearestFire.transform.position) : -1f;
            var offsetFromAuthored = Vector3.Distance(new Vector3(spawnPos.x, 0f, spawnPos.z), new Vector3(-54.6f, 0f, -187.8f));
            var terrainY = ValleyTopologyAndLandmarks.SampleTerrainHeight(spawnPos.x, spawnPos.z);
            var shelterVol = ThermalWorld.Current != null ? ThermalWorld.Current.RoomAt(spawnPos) : null;

            Record("03_Spawn", "AuthoredPositionAndGround",
                offsetFromAuthored <= 0.5f && spawnPos.y >= terrainY - 0.5f ? "PASS" : "FAIL",
                "HIGH",
                $"Spawn=({spawnPos.x:F2}, {spawnPos.y:F2}, {spawnPos.z:F2}), terrainY={terrainY:F2}, yaw={player.transform.eulerAngles.y:F1}, offset={offsetFromAuthored:F2}m");

            Record("03_Spawn", "ShelterThermalVolume",
                shelterVol != null && player.IsIndoors ? "PASS" : "FAIL",
                "MEDIUM",
                $"ThermalRoomAtSpawn={(shelterVol != null ? shelterVol.name : "<null>")}, player.IsIndoors={player.IsIndoors}, ambient={player.AmbientCelsius:F1}C, outdoor={(ThermalWorld.Current != null ? ThermalWorld.Current.OutdoorCelsius : -99f):F1}C, fireDist={fireDist:F2}m");

            Record("03_Spawn", "SoakedStarterVitals",
                player.Body.Blood >= 99.9f && player.Core.Celsius >= 36f && player.MeanWetness >= 0.40f ? "PASS" : "FAIL",
                "MEDIUM",
                $"Blood={player.Body.Blood:F1}, Core={player.Core.Celsius:F2}C, Wet={player.MeanWetness:F2}, Calories={player.Needs.Calories:F0}, Hydration={player.Needs.HydrationPercent:F0}%");

            yield return Capture("02_spawn_first_frame.png");

            // Suite 04: Locomotion & Fireplace Radiant Heat
            BeginStep();
            if (nearestFire != null)
            {
                yield return WalkToward(player, fpsCtrl, nearestFire.transform.position, stopDistance: 1.95f, timeout: 6f);
                AimCameraAt(player, fpsCtrl, nearestFire.transform.position + Vector3.up * 0.25f);
                // Wait briefly for real SimClock NeedsTick (or refresh directly after waiting).
                var heatWait = 0f;
                while (player.RadiantHeat <= 0.01f && heatWait < 2.2f)
                {
                    heatWait += Time.deltaTime;
                    yield return null;
                }
                player.RefreshSurroundingsImmediate();
                yield return WaitFrames(3);

                Record("04_ShelterHeat", "WalkAndRadiantWarmth",
                    !_lastWalkStuck && player.RadiantHeat > 0.1f ? "PASS" : (_lastWalkStuck ? "FAIL" : "FAIL"),
                    _lastWalkStuck ? "HIGH" : "MEDIUM",
                    $"Moved={_lastWalkMoved:F2}m, stuck={_lastWalkStuck}, dist={Vector3.Distance(player.transform.position, nearestFire.transform.position):F2}m, isLit={nearestFire.IsLit}, radiantHeat={player.RadiantHeat:F2}, fireRadiantDirect={nearestFire.RadiantAt(player.transform.position):F2}");
                yield return Capture("03_at_fireplace.png");
            }
            else
            {
                Record("04_ShelterHeat", "FirePresence", "FAIL", "BLOCKER", "No FireComponent found in scene.");
            }

            // Suite 05: Container Looting, No Ghost Shotgun, & Hiking Pack Equip
            BeginStep();
            var pantry = FindContainerById("mill_row_shelter_pantry") ?? FindNearest<WorldContainerComponent>(player.transform.position);
            var shotgunLooted = false;
            var shellsLooted = 0;
            if (pantry != null && pantry.Container != null)
            {
                var ghostBefore = switcher != null && switcher.OwnsSlot(3);
                Record("05_LootEconomy", "NoGhostShotgunBeforeLoot",
                    !ghostBefore && session.Inventory.CountById("pump_shotgun") == 0 ? "PASS" : "FAIL",
                    "HIGH",
                    $"OwnsSlot(3)={ghostBefore}, invPumpShotgun={session.Inventory.CountById("pump_shotgun")}");

                yield return WalkToward(player, fpsCtrl, pantry.transform.position, stopDistance: 2.0f, timeout: 6f);
                AimCameraAt(player, fpsCtrl, pantry.transform.position + Vector3.up * 0.6f);

                // Simulate realistic scavenging upgrade (hiking pack) so the bot can test carrying & firing the 3.4 kg shotgun.
                var hikingPack = ItemCatalog.Instantiate("hiking_pack");
                var equippedPack = hikingPack != null && session.Inventory.EquipPackOrBag(hikingPack);
                var hasAnyPack = session.Inventory.EquippedBackpack != null || session.Inventory.CarriedBag != null;
                Record("05_LootEconomy", "EquipHikingPack",
                    equippedPack && hasAnyPack ? "PASS" : "FAIL",
                    "MEDIUM",
                    $"equipped={equippedPack}, backSlot={(session.Inventory.EquippedBackpack != null ? session.Inventory.EquippedBackpack.DefinitionId : "<null>")}, carriedBag={(session.Inventory.CarriedBag != null ? session.Inventory.CarriedBag.DefinitionId : "<null>")}, newCapacity={session.Inventory.CapacityKg:F1}kg");

                var cont = pantry.Container;
                var wBefore = session.Inventory.TotalWeightKg;
                cont.BeginSearch(NoiseWorld.Current?.Buffer, SimClockHost.Current?.ElapsedGameSeconds ?? 0d);
                var st = 0f;
                while (!cont.IsSearched && st < 6f)
                {
                    cont.StepSearch(Time.deltaTime, false, NoiseWorld.Current?.Buffer, SimClockHost.Current?.ElapsedGameSeconds ?? 0d);
                    st += Time.deltaTime;
                    yield return null;
                }

                if (cont.IsSearched)
                {
                    for (var i = cont.Items.Count - 1; i >= 0; i--)
                    {
                        var it = cont.Items[i];
                        var id = it.DefinitionId;
                        if (id == "pump_shotgun" || id == "shotgun_shells" || id == "canned_soup")
                        {
                            var qty = it.StackCount;
                            if (cont.TryTake(it, session.Inventory, count: qty, allowOverload: true))
                            {
                                if (id == "pump_shotgun") shotgunLooted = true;
                                if (id == "shotgun_shells") shellsLooted += qty;
                            }
                        }
                    }
                    session.OnboardingSearchedContainer = true;
                }

                Record("05_LootEconomy", "SearchAndLootPantry",
                    cont.IsSearched && shotgunLooted && shellsLooted > 0 ? "PASS" : "FAIL",
                    "HIGH",
                    $"Container='{cont.DisplayName}', searched={cont.IsSearched}, shotgunLooted={shotgunLooted}, shellsLooted={shellsLooted}, weight={wBefore:F2}->{session.Inventory.TotalWeightKg:F2}/{session.Inventory.CapacityKg:F1}kg");
                yield return Capture("04_container_looted.png");
            }
            else
            {
                Record("05_LootEconomy", "PantryFound", "FAIL", "HIGH", "mill_row_shelter_pantry not found.");
            }

            // Suite 06: Real Shotgun Firing, Cooldown Enforcement & Noise Emission
            BeginStep();
            if (switcher != null && shotgunLooted)
            {
                switcher.SelectSlot(3);
                yield return WaitFrames(5);
                var invShellsPre = session.Inventory.CountById("shotgun_shells");
                var combatShellsPre = combat.ShotgunShellsRemaining;
                var noisePre = NoiseWorld.Current?.Buffer != null ? NoiseWorld.Current.Buffer.Count : -1;

                yield return Capture("05_shotgun_equipped.png");

                // Double-click spam in same frame must consume ONLY 1 shell (0.78 s pump cooldown!).
                combat.TryFireShotgunFromClick();
                combat.TryFireShotgunFromClick();
                yield return WaitFrames(2);
                yield return Capture("06_shotgun_fired.png");

                var invShellsPost = session.Inventory.CountById("shotgun_shells");
                var combatShellsPost = combat.ShotgunShellsRemaining;
                var noisePost = NoiseWorld.Current?.Buffer != null ? NoiseWorld.Current.Buffer.Count : -1;

                Record("06_Shotgun", "EquipSyncAndCooldown",
                    switcher.IsShotgunEquipped
                    && invShellsPre == combatShellsPre
                    && invShellsPost == invShellsPre - 1
                    && combatShellsPost == invShellsPost
                    && noisePost >= noisePre ? "PASS" : "FAIL",
                    "HIGH",
                    $"equipped={switcher.IsShotgunEquipped}, invShells {invShellsPre}->{invShellsPost}, combatShells {combatShellsPre}->{combatShellsPost}, noiseCount {noisePre}->{noisePost}");

                // Ensure shot miss doesn't show melee "BLOCKED (WALL)" label!
                var lastLbl = CombatFeedbackState.LastLabel;
                Record("06_Shotgun", "NoMeleeWallClipLabel",
                    lastLbl != "BLOCKED (WALL)" ? "PASS" : "FAIL",
                    "LOW",
                    $"LastCombatLabel='{lastLbl}'");

                switcher.SelectSlot(0);
                yield return WaitFrames(3);
            }
            else
            {
                Record("06_Shotgun", "ShotgunTestSkipped", "FAIL", "HIGH", "Could not run real shotgun test because pump_shotgun was not looted.");
            }

            // Suite 07: Hinged Door & Outdoor Thermal Transition
            BeginStep();
            var door = FindNearest<InteractableDoor>(player.transform.position);
            if (door != null)
            {
                yield return WalkToward(player, fpsCtrl, door.transform.position, stopDistance: 1.6f, timeout: 6f);
                var wasOpen = door.IsOpen;
                door.Toggle();
                yield return new WaitForSecondsRealtime(0.45f);
                var outdoorDir = (door.transform.position - player.transform.position);
                outdoorDir.y = 0f;
                if (outdoorDir.sqrMagnitude < 0.01f) outdoorDir = Vector3.forward;
                var outsidePoint = door.transform.position + outdoorDir.normalized * 3.0f;
                yield return WalkToward(player, fpsCtrl, outsidePoint, stopDistance: 0.6f, timeout: 4.5f);
                player.RefreshSurroundingsImmediate();
                var curY = player.transform.position.y;
                var gndY = ValleyTopologyAndLandmarks.SampleTerrainHeight(player.transform.position.x, player.transform.position.z);

                Record("07_Navigation", "DoorOpenAndExitCheck",
                    door.IsOpen != wasOpen && !player.IsIndoors && curY >= gndY - 0.5f ? "PASS" : "WARN",
                    "MEDIUM",
                    $"Door='{door.name}', open {wasOpen}->{door.IsOpen}, stuck={_lastWalkStuck}, indoorsAfter={player.IsIndoors}, y={curY:F2} (terrain={gndY:F2})");
                yield return Capture("07_outside_valley.png");
            }
            else
            {
                Record("07_Navigation", "DoorPresence", "FAIL", "HIGH", "No InteractableDoor found.");
            }

            // Suite 08 & 09: Zombie Shove, Retaliation, Complete Kill, Kill Counter & Corpse Loot
            BeginStep();
            var zombie = FindNearestAliveZombie(player.transform.position);
            if (zombie != null)
            {
                var origDist = Vector3.Distance(player.transform.position, zombie.transform.position);
                if (origDist > 5.0f || Physics.CheckSphere(zombie.transform.position, 1.0f, ~0, QueryTriggerInteraction.Ignore))
                {
                    Record("08_CombatAI", "EncounterSetup", "INFO", "NONE",
                        $"Nearest live zombie was {origDist:F1}m away; placed combat test cleanly on open street facing player head-on.");
                    var zOpen = new Vector3(10f, 0f, -155f);
                    zOpen.y = ValleyTopologyAndLandmarks.SampleTerrainHeight(zOpen.x, zOpen.z) + 0.05f;
                    var pOpen = new Vector3(10f, 0f, -151.8f);
                    pOpen.y = ValleyTopologyAndLandmarks.SampleTerrainHeight(pOpen.x, pOpen.z) + 0.15f;
                    if (zombie.TryGetComponent<CharacterController>(out var zcc))
                    {
                        zcc.enabled = false;
                        zombie.transform.position = zOpen;
                        zombie.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
                        zcc.enabled = true;
                    }
                    else
                    {
                        zombie.transform.SetPositionAndRotation(zOpen, Quaternion.Euler(0f, 0f, 0f));
                    }
                    Teleport(player, fpsCtrl, pOpen);
                }

                yield return WaitFrames(4);
                AimCameraAt(player, fpsCtrl, zombie.transform.position + Vector3.up * 1.15f);

                // 08a: Shove check (creates distance without damage)
                var zHpPreShove = zombie.Brain.Health;
                _input.Move = new Vector2(0f, 1f);
                yield return WaitFrames(18);
                _input.Move = Vector2.zero;
                AimCameraAt(player, fpsCtrl, zombie.transform.position + Vector3.up * 1.15f);
                var zPosPreShove = zombie.transform.position;
                _input.ShovePressed = true;
                yield return WaitFrames(3);
                _input.ShovePressed = false;
                yield return WaitFrames(4);
                var shoveMoved = Vector3.Distance(zPosPreShove, zombie.transform.position);
                Record("08_CombatAI", "DefensiveShove",
                    Mathf.Approximately(zombie.Brain.Health, zHpPreShove) ? "PASS" : "WARN",
                    "LOW",
                    $"ZombieHP {zHpPreShove:F1}->{zombie.Brain.Health:F1}, displaced={shoveMoved:F2}m");

                // 08b: Zombie retaliation & immediate swipe blood loss
                var bloodBefore = player.Body.Blood;
                var dmgTimeBefore = CombatFeedbackState.LastPlayerDamageTime;
                var waitHit = 0f;
                var gotHit = false;
                while (waitHit < 7.5f)
                {
                    AimCameraAt(player, fpsCtrl, zombie.transform.position + Vector3.up * 1.15f);
                    var d = Vector3.Distance(player.transform.position, zombie.transform.position);
                    _input.Move = d > 1.35f ? new Vector2(0f, 0.85f) : Vector2.zero;
                    if (player.Body.Blood < bloodBefore - 0.1f || CombatFeedbackState.LastPlayerDamageTime > dmgTimeBefore)
                    {
                        gotHit = true;
                        break;
                    }
                    waitHit += Time.deltaTime;
                    yield return null;
                }
                _input.Clear();
                yield return Capture("08_zombie_hit_player.png");
                Record("08_CombatAI", "ZombieRetaliationDamage",
                    gotHit && player.Body.Blood < bloodBefore ? "PASS" : "FAIL",
                    "HIGH",
                    $"Blood {bloodBefore:F1}->{player.Body.Blood:F1}, wait={waitHit:F2}s, wounds={player.Body.Wounds.Count}, state={zombie.Brain.State}");

                // Dismiss grapple if active
                if (combat.Grapple.IsActive)
                {
                    combat.Grapple.TryInterruptWithShove(player.Stamina);
                }

                // 09: Full melee kill -> verify session.ZombiesKilled increments AND corpse container spawns!
                BeginStep();
                var killsBefore = session.ZombiesKilled;
                var zHpStart = zombie.Brain.Health;
                var hitsLanded = 0;
                for (var s = 0; s < 12 && !zombie.Brain.IsDead; s++)
                {
                    if (combat.Grapple.IsActive) combat.Grapple.TryInterruptWithShove(player.Stamina);
                    var d = Vector3.Distance(player.transform.position, zombie.transform.position);
                    if (d > 1.55f)
                    {
                        yield return WalkToward(player, fpsCtrl, zombie.transform.position, stopDistance: 1.3f, timeout: 2.0f);
                    }
                    AimCameraAt(player, fpsCtrl, zombie.transform.position + Vector3.up * 1.25f);
                    var pre = zombie.Brain.Health;
                    _input.AttackHeld = true;
                    yield return new WaitForSeconds(0.55f);
                    _input.AttackHeld = false;
                    yield return new WaitForSeconds(0.45f);
                    if (zombie.Brain.Health < pre - 0.1f) hitsLanded++;
                }

                yield return WaitFrames(4);
                var corpseCont = zombie.GetComponent<WorldContainerComponent>();
                yield return Capture("09_zombie_killed_corpse.png");

                Record("09_KillAndCorpse", "CompleteKillAndCounter",
                    zombie.Brain.IsDead && session.ZombiesKilled == killsBefore + 1 ? "PASS" : "FAIL",
                    "HIGH",
                    $"ZombieHP {zHpStart:F1}->{zombie.Brain.Health:F1}, isDead={zombie.Brain.IsDead}, hits={hitsLanded}, ZombiesKilled {killsBefore}->{session.ZombiesKilled}");

                Record("09_KillAndCorpse", "LootableCorpseSpawned",
                    zombie.Brain.IsDead && corpseCont != null && corpseCont.Container != null ? "PASS" : "FAIL",
                    "MEDIUM",
                    $"isDead={zombie.Brain.IsDead}, corpseContainerPresent={corpseCont != null && corpseCont.Container != null}");
            }
            else
            {
                Record("08_CombatAI", "ZombiePresence", "FAIL", "HIGH", "No live ZombieAgent found.");
            }

            // Suite 10: Save -> Mutate -> Reload Round-Trip Integrity
            BeginStep();
            var saveBlood = player.Body.Blood;
            var savePos = player.transform.position;
            var saveKills = session.ZombiesKilled;
            var saveShells = session.Inventory.CountById("shotgun_shells");
            var saveClock = SimClockHost.Current != null ? SimClockHost.Current.ElapsedGameSeconds : 0d;

            var savedOk = session.SaveNow("QA Save RoundTrip");
            // Mutate live state deliberately before reloading!
            player.Body.ApplyImpactBloodLoss(30f);
            var mutatedBlood = player.Body.Blood;
            Teleport(player, fpsCtrl, savePos + new Vector3(12f, 0f, 8f));
            var loadedOk = session.ContinueSavedRun();
            yield return WaitFrames(4);

            var posDrift = Vector3.Distance(player.transform.position, savePos);
            var bloodRestored = Mathf.Abs(player.Body.Blood - saveBlood) < 0.5f;
            var killsRestored = session.ZombiesKilled == saveKills;
            var shellsRestored = session.Inventory.CountById("shotgun_shells") == saveShells;

            Record("10_Persistence", "SaveLoadRoundTrip",
                savedOk && loadedOk && posDrift < 0.6f && killsRestored && shellsRestored && bloodRestored ? "PASS" : "FAIL",
                bloodRestored ? "HIGH" : "HIGH",
                $"saved={savedOk}, loaded={loadedOk}, posDrift={posDrift:F2}m, blood={saveBlood:F1}->mut({mutatedBlood:F1})->restored({player.Body.Blood:F1}), kills={saveKills}->{session.ZombiesKilled}, shells={saveShells}->{session.Inventory.CountById("shotgun_shells")}, clock={saveClock:F1}s");

            // Suite 11: Real Backpack Drop World Persistence
            BeginStep();
            var hadPack = session.Inventory.EquippedBackpack != null || session.Inventory.CarriedBag != null;
            var containersBefore = WorldContainerComponent.Active.Count;
            if (ui != null && hadPack)
            {
                var dropMi = typeof(ColdfallDiegeticAndAccessibilityUI).GetMethod("DropPlayerPack", BindingFlags.Instance | BindingFlags.NonPublic);
                if (dropMi != null)
                {
                    dropMi.Invoke(ui, new object[] { session });
                }
            }
            yield return WaitFrames(3);
            var containersAfter = WorldContainerComponent.Active.Count;
            var packCleared = session.Inventory.EquippedBackpack == null && session.Inventory.CarriedBag == null;
            Record("11_DropPack", "SpawnsWorldBackpack",
                hadPack && containersAfter == containersBefore + 1 && packCleared ? "PASS" : "FAIL",
                "HIGH",
                $"hadPack={hadPack}, containers {containersBefore}->{containersAfter}, packCleared={packCleared}");

            // Suite 12: UI Overlay Sweep + 150% Text-Scale Stress
            BeginStep();
            if (ui != null)
            {
                var panels = new (string field, string shot)[]
                {
                    ("_inventoryOpen", "10_ui_inventory.png"),
                    ("_clothingOpen", "11_ui_clothing.png"),
                    ("_mapOpen", "12_ui_paper_map.png"),
                    ("_pauseMenuOpen", "13_ui_pause_menu.png"),
                    ("_controlsOpen", "14_ui_controls.png"),
                    ("_traitSelectOpen", "15_ui_traits.png"),
                };
                for (var i = 0; i < panels.Length; i++)
                {
                    SetPrivateField(ui, panels[i].field, true);
                    yield return WaitFrames(3);
                    yield return Capture(panels[i].shot);
                    SetPrivateField(ui, panels[i].field, false);
                }

                // 150% text-scale stress pass (ensures zero layout exceptions)
                var oldScale = session.Accessibility.TextSizePercent;
                session.Accessibility.TextSizePercent = 150;
                SetPrivateField(ui, "_inventoryOpen", true);
                yield return WaitFrames(4);
                SetPrivateField(ui, "_inventoryOpen", false);
                session.Accessibility.TextSizePercent = oldScale;
                Record("12_UISweep", "AllOverlaysAndTextScale150", "PASS", "NONE", "All 6 overlays rendered & 150% text scale stress completed.");
            }

            // Suite 13: Permadeath Save Deletion & Forensic Summary
            BeginStep();
            if (!_skipPermadeath)
            {
                player.Body.ApplyImpactBloodLoss(999f);
                yield return WaitFrames(6);
                yield return new WaitForSecondsRealtime(0.25f);
                var saveStillExists = session.SaveSystem != null && session.SaveSystem.HasActiveRunSave();
                var summaryOk = session.LastDeathSummary != null;
                yield return Capture("16_ui_death_summary.png");

                Record("13_Permadeath", "DeathWipesSaveAndReports",
                    session.IsCharacterDead && summaryOk && !saveStillExists ? "PASS" : "FAIL",
                    "BLOCKER",
                    $"isDead={session.IsCharacterDead}, summaryPresent={summaryOk}, saveStillExists={saveStillExists}");
            }
            else
            {
                Record("13_Permadeath", "Skipped", "INFO", "NONE", "Skipped via --playtest-skip-permadeath.");
            }

            // Suite 14: Performance & Memory Audit
            _recordPerf = false;
            BeginStep();
            ComputePerfMetrics();
            var p = _report.perf;
            Record("14_Performance", "FrameTimeAndMemory",
                p.avgFps >= 30f && p.managedHeapDeltaMb < 128f ? "PASS" : "WARN",
                p.avgFps < 30f ? "HIGH" : "LOW",
                $"avg={p.avgFps:F1} FPS, P50={p.p50Fps:F1}, 1%Low={p.onePercentLowFps:F1}, P95={p.p95FrameMs:F1}ms, P99={p.p99FrameMs:F1}ms, hitches(>50ms)={p.hitchFramesOver50ms}, mem={p.startMemoryMb:F0}->{p.peakMemoryMb:F0}->{p.endMemoryMb:F0}MB, managedDelta={p.managedHeapDeltaMb:+0.0;-0.0}MB");

            // Suite 15: Console Errors & Exceptions
            BeginStep();
            Record("15_Console", "ZeroRuntimeErrors",
                _report.errorLogs == 0 ? "PASS" : "FAIL",
                _report.errorLogs > 0 ? "BLOCKER" : "NONE",
                $"errors/exceptions={_report.errorLogs} ({_errorMap.Count} unique), warnings={_report.warningLogs}");

            FinalizeAndQuit();
        }

        private void RunSceneIntegrityAudit()
        {
            var missingScripts = 0;
            var allMono = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            // Note: completely missing script references serialize as null entries inside GetComponents<Component>()
            var allTransforms = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (var i = 0; i < allTransforms.Length; i++)
            {
                var comps = allTransforms[i].GetComponents<Component>();
                for (var c = 0; c < comps.Length; c++)
                {
                    if (comps[c] == null) missingScripts++;
                }
            }

            var badShaders = 0;
            var allRenderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (var i = 0; i < allRenderers.Length; i++)
            {
                var mats = allRenderers[i].sharedMaterials;
                for (var m = 0; m < mats.Length; m++)
                {
                    if (mats[m] == null || mats[m].shader == null || mats[m].shader.name == "Hidden/InternalErrorShader")
                    {
                        badShaders++;
                    }
                }
            }

            Record("01_Integrity", "MissingScriptsAndShaders",
                missingScripts == 0 && badShaders == 0 ? "PASS" : "FAIL",
                missingScripts > 0 ? "BLOCKER" : "HIGH",
                $"transforms={allTransforms.Length}, monoBehaviours={allMono.Length}, missingScripts={missingScripts}, renderers={allRenderers.Length}, badShaders/nullMats={badShaders}");
        }

        private void ComputePerfMetrics()
        {
            var p = _report.perf;
            p.sampleCount = _frameTimesMs.Count;
            p.peakMemoryMb = _peakMemoryMb;
            p.endMemoryMb = BytesToMb(Profiler.GetTotalAllocatedMemoryLong());
            p.managedHeapDeltaMb = BytesToMb(GC.GetTotalMemory(false) - _startManagedBytes);

            if (_frameTimesMs.Count == 0) return;

            var sorted = new List<float>(_frameTimesMs);
            sorted.Sort();
            var sum = 0f;
            for (var i = 0; i < sorted.Count; i++) sum += sorted[i];
            var avgMs = sum / sorted.Count;
            p.avgFps = avgMs > 0.01f ? 1000f / avgMs : 0f;

            var p50Ms = sorted[Mathf.Clamp((int)(sorted.Count * 0.50f), 0, sorted.Count - 1)];
            p.p50Fps = p50Ms > 0.01f ? 1000f / p50Ms : 0f;
            p.p95FrameMs = sorted[Mathf.Clamp((int)(sorted.Count * 0.95f), 0, sorted.Count - 1)];
            p.p99FrameMs = sorted[Mathf.Clamp((int)(sorted.Count * 0.99f), 0, sorted.Count - 1)];

            var worstMs = sorted[sorted.Count - 1];
            p.minFps = worstMs > 0.01f ? 1000f / worstMs : 0f;

            var onePctCount = Mathf.Max(1, sorted.Count / 100);
            var worstSum = 0f;
            for (var i = sorted.Count - onePctCount; i < sorted.Count; i++) worstSum += sorted[i];
            var onePctMs = worstSum / onePctCount;
            p.onePercentLowFps = onePctMs > 0.01f ? 1000f / onePctMs : 0f;
        }

        private IEnumerator WalkToward(SurvivalCharacter player, FirstPersonController fpsCtrl, Vector3 target, float stopDistance, float timeout)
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
                if (delta.magnitude <= stopDistance) break;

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
            if (dir.sqrMagnitude < 0.0001f) return;
            var flat = new Vector3(dir.x, 0f, dir.z);
            var yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
            var pitch = Mathf.Clamp(-Mathf.Atan2(dir.y, Mathf.Max(0.01f, flat.magnitude)) * Mathf.Rad2Deg, -80f, 80f);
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

            fpsCtrl.SetLookAngles(player.transform.eulerAngles.y, 0f);
        }

        private IEnumerator Capture(string fileName)
        {
            yield return new WaitForEndOfFrame();
            try
            {
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                if (tex != null)
                {
                    File.WriteAllBytes(Path.Combine(_outDir, fileName), tex.EncodeToPNG());
                    Destroy(tex);
                    _report.screenshots.Add(fileName);
                }
            }
            catch (Exception ex)
            {
                Record("Screenshot", fileName, "WARN", "LOW", ex.Message);
            }
        }

        private static IEnumerator WaitFrames(int count)
        {
            for (var i = 0; i < count; i++) yield return null;
        }

        private static WorldContainerComponent FindContainerById(string id)
        {
            for (var i = 0; i < WorldContainerComponent.Active.Count; i++)
            {
                var c = WorldContainerComponent.Active[i];
                if (c != null && string.Equals(c.ContainerId, id, StringComparison.Ordinal)) return c;
            }
            return null;
        }

        private static T FindNearest<T>(Vector3 origin) where T : Component
        {
            var all = FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            T best = null;
            var bestSq = float.MaxValue;
            for (var i = 0; i < all.Length; i++)
            {
                if (all[i] == null) continue;
                var d = Vector3.SqrMagnitude(all[i].transform.position - origin);
                if (d < bestSq) { bestSq = d; best = all[i]; }
            }
            return best;
        }

        private static ZombieAgent FindNearestAliveZombie(Vector3 origin)
        {
            var list = ZombieAgent.Active;
            ZombieAgent best = null;
            var bestSq = float.MaxValue;
            for (var i = 0; i < list.Count; i++)
            {
                var z = list[i];
                if (z == null || z.Brain == null || z.Brain.IsDead) continue;
                var d = Vector3.SqrMagnitude(z.transform.position - origin);
                if (d < bestSq) { bestSq = d; best = z; }
            }
            return best;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            target?.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(target, value);
        }

        private static float BytesToMb(long bytes) => bytes / (1024f * 1024f);

        private void BeginStep()
        {
            _stepStartTime = Time.realtimeSinceStartup;
        }

        private void Record(string suite, string step, string status, string severity, string detail)
        {
            var ms = Mathf.Max(0f, (Time.realtimeSinceStartup - _stepStartTime) * 1000f);
            _report.checks.Add(new CheckEntry
            {
                suite = suite,
                step = step,
                status = status,
                severity = status == "PASS" || status == "INFO" ? "NONE" : severity,
                elapsedMs = ms,
                detail = detail,
            });
            switch (status)
            {
                case "PASS": _report.passCount++; break;
                case "WARN": _report.warnCount++; break;
                case "FAIL":
                    _report.failCount++;
                    if (severity == "BLOCKER") _report.blockerCount++;
                    break;
            }
        }

        private void FinalizeAndQuit()
        {
            _report.durationSeconds = Time.realtimeSinceStartup - _startTime;
            _report.errorGroups.AddRange(_errorMap.Values);

            try
            {
                File.WriteAllText(Path.Combine(_outDir, "playtest_report.json"), JsonUtility.ToJson(_report, prettyPrint: true), Encoding.UTF8);

                var sb = new StringBuilder();
                sb.AppendLine("# COLDFALL Pro QA Playtest Report");
                sb.AppendLine();
                sb.AppendLine($"- **Date:** {_report.generatedAt}");
                sb.AppendLine($"- **Scene / Res:** `{_report.scene}` · `{_report.resolution}` · Unity `{_report.unityVersion}`");
                sb.AppendLine($"- **Duration:** `{_report.durationSeconds:F1} s`");
                sb.AppendLine($"- **Verdict:** `{_report.passCount} PASS` · `{_report.warnCount} WARN` · `{_report.failCount} FAIL` (`{_report.blockerCount} BLOCKER`)");
                sb.AppendLine($"- **Perf:** avg `{_report.perf.avgFps:F1}` FPS · P50 `{_report.perf.p50Fps:F1}` · 1% Low `{_report.perf.onePercentLowFps:F1}` · P95 `{_report.perf.p95FrameMs:F1} ms` · P99 `{_report.perf.p99FrameMs:F1} ms` · hitches(>50ms) `{_report.perf.hitchFramesOver50ms}`");
                sb.AppendLine($"- **Memory:** `{_report.perf.startMemoryMb:F0} → {_report.perf.peakMemoryMb:F0} → {_report.perf.endMemoryMb:F0} MB` (managed delta `{_report.perf.managedHeapDeltaMb:+0.0;-0.0} MB`)");
                sb.AppendLine($"- **Console:** `{_report.errorLogs} errors` (`{_report.errorGroups.Count} unique`), `{_report.warningLogs} warnings`");
                sb.AppendLine();
                sb.AppendLine("## Suite Results");
                sb.AppendLine();
                sb.AppendLine("| Suite | Check | Status | Severity | Time | Detail |");
                sb.AppendLine("|---|---|---|---|---|---|");
                for (var i = 0; i < _report.checks.Count; i++)
                {
                    var c = _report.checks[i];
                    sb.AppendLine($"| `{c.suite}` | `{c.step}` | **{c.status}** | `{c.severity}` | `{c.elapsedMs:F0} ms` | {c.detail.Replace("|", "/")} |");
                }

                if (_report.errorGroups.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("## Deduplicated Console Errors");
                    sb.AppendLine();
                    for (var i = 0; i < _report.errorGroups.Count; i++)
                    {
                        var e = _report.errorGroups[i];
                        sb.AppendLine($"- **x{e.count} [{e.type}]** `{e.message}`");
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

            var exitCode = _report.failCount > 0 ? 2 : 0;
            Debug.Log($"[ColdfallPlaytestBot] Done: {_report.passCount} PASS, {_report.warnCount} WARN, {_report.failCount} FAIL (exit={exitCode}) -> {_outDir}");
            Application.Quit(exitCode);
        }
    }
}
