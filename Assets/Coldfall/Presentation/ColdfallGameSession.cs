using System;
using System.Collections.Generic;
using System.IO;
using Coldfall.Agents;
using Coldfall.Player;
using Coldfall.Sim;
using Coldfall.World;
using Unity.Mathematics;
using UnityEngine;
using Random = Unity.Mathematics.Random;

namespace Coldfall.Presentation
{
    /// <summary>
    /// Persistent runtime session coordinator joining <see cref="SimClock"/>,
    /// <see cref="WorldDecayCalendar"/>, <see cref="ChunkStreamerSim"/>, <see cref="WeightInventory"/>,
    /// <see cref="ProficiencySystem"/>, <see cref="CraftingSystem"/>, <see cref="PaperMapSim"/>,
    /// <see cref="AccessibilitySettings"/>, seasonal <c>_SnowAmount</c> + winter prop swaps, and
    /// single-slot binary save / permadeath lifecycle (docs/02, 2.5-2.7; docs/05, 5.5; docs/09, 9.7).
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class ColdfallGameSession : MonoBehaviour
    {
        public static ColdfallGameSession Current { get; private set; }

        [Tooltip("Root GameObject holding the <= 25 shared winter dressing instances activated on Day 20.")]
        [SerializeField] private GameObject winterDressingRoot;

        [Tooltip("Directional sun light whose angle and colour shift between Autumn and Winter.")]
        [SerializeField] private Light sunLight;

        private SimClock _clock;
        private SurvivalCharacter _player;
        private Vector3 _lastPlayerPosition;
        private bool _wasIndoors;
        private Random _rng = new Random(0xC01DFA11u);

        public WorldDecayCalendar Calendar { get; private set; } = new WorldDecayCalendar();
        public ChunkStreamerSim Streamer { get; private set; } = new ChunkStreamerSim();
        public ValleyNavigator Navigator { get; private set; } = new ValleyNavigator();
        public WeightInventory Inventory { get; private set; } = new WeightInventory();
        public ProficiencySystem Proficiencies { get; private set; } = new ProficiencySystem();
        public CraftingSystem Crafting { get; private set; } = new CraftingSystem();
        public PaperMapSim PaperMap { get; private set; } = new PaperMapSim();
        public AccessibilitySettings Accessibility { get; } = new AccessibilitySettings();

        public ColdfallSaveSystem SaveSystem { get; private set; }
        public PlayerMetaBlock PlayerMeta { get; private set; } = new PlayerMetaBlock();
        public string ActiveRunGuid { get; private set; } = Guid.NewGuid().ToString("N");

        public bool IsCharacterDead { get; private set; }
        public RunSummaryRecord LastDeathSummary { get; private set; }
        public bool HasSavedRun { get; private set; }
        public string SavedRunLabel { get; private set; } = string.Empty;
        public string SaveToastMessage { get; private set; } = string.Empty;
        public float SaveToastTimer { get; private set; }
        public bool MainMenuShown { get; set; } = true;
        public bool OnboardingSearchedContainer { get; set; }
        public bool OnboardingWarmedByFire { get; set; }
        public bool OnboardingLeftShelter { get; set; }

        // Forensic run-summary telemetry (docs/02, 2.7):
        public float DistanceTravelledMetres { get; private set; }
        public int ZombiesKilled { get; private set; }
        public float LowestCoreCelsius { get; private set; } = 37.0f;
        public float HoursSpentWet { get; private set; }
        public List<string> LastThreeFoodsEaten { get; } = new List<string>(3);

        public void ConfigureSceneBindings(GameObject winterRoot, Light directionalSun)
        {
            winterDressingRoot = winterRoot;
            sunLight = directionalSun;
        }

        private void Awake()
        {
            Current = this;
            var saveDir = Path.Combine(Application.persistentDataPath, "ColdfallSave");
            SaveSystem = new ColdfallSaveSystem(saveDir);
            PlayerMeta = SaveSystem.LoadPlayerMeta();
            Accessibility.ReadFromMeta(PlayerMeta);
        }

        private void Start()
        {
            _player = FindFirstObjectByType<SurvivalCharacter>();
            SubscribeClock(SimClockHost.Current);
            HasSavedRun = SaveSystem != null && SaveSystem.HasActiveRunSave();
            SavedRunLabel = PlayerPrefs.GetString("coldfall_save_summary", string.Empty);

            // Initialize default state behind the Main Menu without overwriting any saved run.
            InitializeFreshRunState(StartingTrait.NothingInParticular);
            MainMenuShown = true;
            UiInputGate.OnMainMenu = true;
            if (SimClockHost.Current != null)
            {
                SimClockHost.Current.IsPaused = true;
            }
        }

        private void OnEnable()
        {
            SubscribeClock(SimClockHost.Current);
            CombatFeedbackState.OnZombieKilled += RegisterZombieKill;
        }

        private void OnDisable()
        {
            UnsubscribeClock();
            CombatFeedbackState.OnZombieKilled -= RegisterZombieKill;
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        private void OnApplicationQuit()
        {
            if (!MainMenuShown && !IsCharacterDead && SaveSystem != null)
            {
                SaveCurrentRunOnQuit();
            }
        }

        private void Update()
        {
            if (SaveToastTimer > 0f)
            {
                SaveToastTimer -= Time.unscaledDeltaTime;
                if (SaveToastTimer <= 0f)
                {
                    SaveToastMessage = string.Empty;
                }
            }

            if (_clock == null && SimClockHost.Current != null)
            {
                SubscribeClock(SimClockHost.Current);
            }

            if (MainMenuShown)
            {
                return;
            }

            if (_player == null)
            {
                _player = FindFirstObjectByType<SurvivalCharacter>();
                if (_player != null)
                {
                    _lastPlayerPosition = _player.transform.position;
                }
            }

            if (_player == null || IsCharacterDead)
            {
                return;
            }

            var pos = _player.transform.position;
            var deltaDist = Vector3.Distance(pos, _lastPlayerPosition);
            if (deltaDist > 0.001f && deltaDist < 25f)
            {
                DistanceTravelledMetres += deltaDist;
            }

            _lastPlayerPosition = pos;
            Streamer.StepFrame(new float3(pos.x, pos.y, pos.z), ValleyBuildingsCatalog.AllBuildings);

            // Autosave on entering or leaving a building (docs/09, 9.7).
            if (_player.IsIndoors != _wasIndoors)
            {
                if (_wasIndoors && !_player.IsIndoors) OnboardingLeftShelter = true;
                _wasIndoors = _player.IsIndoors;
                TriggerRollingAutosave();
            }

            if (_player.RadiantHeat > 0.5f)
            {
                OnboardingWarmedByFire = true;
            }

            CheckForCharacterDeath();
        }

        /// <summary>
        /// Begins a fresh run within 5 seconds with no tutorial, equipping the exact onboarding
        /// start kit in 6 degC autumn drizzle (docs/02-core-loop.md, 2.5-2.6).
        /// </summary>
        public void StartNewRun(StartingTrait chosenTrait)
        {
            InitializeFreshRunState(chosenTrait);
            MainMenuShown = false;
            UiInputGate.OnMainMenu = false;
            UiInputGate.GameplayBlocked = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (SimClockHost.Current != null)
            {
                SimClockHost.Current.IsPaused = false;
            }

            SaveNow(ColdfallLocale.T("Yeni oyun başladı — kaydedildi", "New run started — autosaved"));
        }

        public bool ContinueSavedRun()
        {
            if (!TryResumeExistingSave())
            {
                HasSavedRun = false;
                return false;
            }

            MainMenuShown = false;
            UiInputGate.OnMainMenu = false;
            UiInputGate.GameplayBlocked = false;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            if (SimClockHost.Current != null)
            {
                SimClockHost.Current.IsPaused = false;
            }

            ShowToast(ColdfallLocale.T("Kayıt yüklendi", "Run resumed"));
            return true;
        }

        public bool SaveNow(string toast = "Game saved")
        {
            if (SaveSystem == null || IsCharacterDead)
            {
                return false;
            }

            Accessibility.WriteToMeta(PlayerMeta);
            BuildSaveBlocks(out var worldBlock, out var charBlock);
            SaveSystem.SaveOnQuit(worldBlock, charBlock, PlayerMeta);
            HasSavedRun = true;
            var day = _clock != null ? _clock.Day : 1;
            var hr = _clock != null ? Mathf.FloorToInt(_clock.HourOfDay) : 6;
            var min = _clock != null ? Mathf.FloorToInt((_clock.HourOfDay - hr) * 60f) : 0;
            SavedRunLabel = $"Day {day} · {hr:D2}:{min:D2}";
            PlayerPrefs.SetString("coldfall_save_summary", SavedRunLabel);
            PlayerPrefs.Save();
            ShowToast(toast);
            return true;
        }

        public void ShowToast(string message, float seconds = 2.6f)
        {
            SaveToastMessage = message;
            SaveToastTimer = seconds;
        }

        private void InitializeFreshRunState(StartingTrait chosenTrait)
        {
            IsCharacterDead = false;
            LastDeathSummary = null;
            ActiveRunGuid = Guid.NewGuid().ToString("N");
            DistanceTravelledMetres = 0f;
            ZombiesKilled = 0;
            LowestCoreCelsius = 37.0f;
            HoursSpentWet = 0f;
            LastThreeFoodsEaten.Clear();

            Calendar = new WorldDecayCalendar(WorldDecayCalendar.DefaultGridFailureDay);
            Proficiencies = new ProficiencySystem(chosenTrait);
            Crafting = new CraftingSystem();
            PaperMap = new PaperMapSim();
            Inventory = new WeightInventory();

            // Onboarding start kit (docs/02, 2.6): soaked denim jacket, shirts/jeans/trainers,
            // lighter with limited fuel, 1 clean water bottle, 1 can of beans, crowbar, tourist map, controls notepad.
            var tshirt = ItemCatalog.Instantiate("cotton_tshirt");
            tshirt.Wetness = 0.45f;
            var soakedDenim = ItemCatalog.Instantiate("denim_jacket");
            soakedDenim.Wetness = 0.85f;
            var jeans = ItemCatalog.Instantiate("work_jeans");
            jeans.Wetness = 0.55f;
            var trainers = ItemCatalog.Instantiate("sneakers_and_cotton_socks");
            trainers.Wetness = 0.65f;

            Inventory.EquipClothing(tshirt);
            Inventory.EquipClothing(soakedDenim);
            Inventory.EquipClothing(jeans);
            Inventory.EquipClothing(trainers);

            var lighter = ItemCatalog.Instantiate("disposable_lighter");
            lighter.RemainingUses = 12;
            var crowbar = ItemCatalog.Instantiate("crowbar");

            Inventory.TryAdd(lighter);
            Inventory.TryAdd(ItemCatalog.Instantiate("water_bottle_clean"));
            Inventory.TryAdd(ItemCatalog.Instantiate("canned_beans"));
            Inventory.TryAdd(crowbar);
            Inventory.TryAdd(ItemCatalog.Instantiate("kitchen_knife"));
            Inventory.TryAdd(ItemCatalog.Instantiate("dry_firewood"));
            Inventory.TryAdd(ItemCatalog.Instantiate("tourist_map"));
            Inventory.TryAdd(ItemCatalog.Instantiate("controls_notepad"));
            Inventory.TryAdd(ItemCatalog.Instantiate("known_recipes_notebook"));
            Inventory.EquipHandItem(crowbar);
            Inventory.SetQuickBarSlot(0, crowbar);
            Inventory.SetQuickBarSlot(1, lighter);

            _clock?.Reset();
            SyncInventoryGarmentsToPlayer(pullWetnessFromPlayer: false);

            if (_player != null)
            {
                _player.Core.SetCelsius(36.8f);
                _player.Needs.Set(2100f, 82f, 12f);
                _player.Body.RestoreSavedState(100f, 0f, false, false, null);
                _player.Illnesses.RestoreSavedState(false, null);
                _player.Bite.RestoreSavedState(false, false, 0, 0f, 0f, 0, AntifungalCourseState.NotStarted, AntifungalFailureReason.None, 0f, 0f, 0, 0, false);

                var spawnXZ = new float2(-54.6f, -187.8f); // Inside Mill Row spawn shelter facing the warm fireplace
                var spawnY = ValleyTopologyAndLandmarks.SampleTerrainHeight(spawnXZ.x, spawnXZ.y) + 0.15f;
                if (_player.TryGetComponent<CharacterController>(out var cc))
                {
                    cc.enabled = false;
                    _player.transform.position = new Vector3(spawnXZ.x, spawnY, spawnXZ.y);
                    cc.enabled = true;
                }

                if (_player.TryGetComponent<FirstPersonController>(out var fpc))
                {
                    fpc.SetLookAngles(-86f, 4f);
                }

                _player.RefreshSurroundingsImmediate();
                _lastPlayerPosition = _player.transform.position;
                Streamer.FlushInitialBootstrapRing(new float3(spawnXZ.x, spawnY, spawnXZ.y), ValleyBuildingsCatalog.AllBuildings);
            }

            ApplySeasonVisuals(dayOverride: 1);
        }

        public void SyncInventoryGarmentsToPlayer(bool pullWetnessFromPlayer = true)
        {
            if (_player == null)
            {
                return;
            }

            var targetList = _player.Garments;
            if (targetList == null)
            {
                return;
            }

            if (pullWetnessFromPlayer)
            {
                // Copy wetness updates from thermal simulation back onto worn ItemInstances, then refresh list.
                foreach (var kv in Inventory.WornSlots)
                {
                    if (kv.Value.Spec.IsContainer)
                    {
                        continue;
                    }

                    for (var i = 0; i < targetList.Count; i++)
                    {
                        if (targetList[i].Slot == kv.Key)
                        {
                            kv.Value.SyncFromGarment(targetList[i]);
                            break;
                        }
                    }
                }
            }

            targetList.Clear();
            targetList.AddRange(Inventory.BuildGarmentLoadout());
        }

        public void ConsumeInventoryItem(ItemInstance item)
        {
            if (item == null || _player == null)
            {
                return;
            }

            if (item.Spec.Category == ItemCategory.Food || item.Spec.Calories > 0f)
            {
                var res = FoodAndWaterSim.ConsumeFood(
                    item, _player.Needs, _player.Illnesses, ref _rng, Proficiencies, LastThreeFoodsEaten);
                if (res.Consumed)
                {
                    DecrementOrRemove(item);
                }
            }
            else if (item.Spec.Category == ItemCategory.Drink || item.Spec.Hydration > 0f)
            {
                var isSnow = item.DefinitionId == "unmelted_snow";
                var res = FoodAndWaterSim.DrinkWater(
                    item.WaterQuality, item.Spec.Hydration, _player.Needs, _player.Core, _player.Illnesses, ref _rng, isSnow);
                if (res.Consumed)
                {
                    DecrementOrRemove(item);
                }
            }
            else if (item.DefinitionId == "antibiotics_pack")
            {
                _player.Body.OnAntibiotics = true;
                _player.Illnesses.OnAntibiotics = true;
                DecrementOrRemove(item);
            }
            else if (item.DefinitionId == "painkillers_bottle")
            {
                _player.Body.OnPainkillers = true;
                DecrementOrRemove(item);
            }
            else if (item.DefinitionId == "sterile_bandage" || item.DefinitionId == "boiled_rag_bandage" || item.DefinitionId == "dirty_rag_bandage")
            {
                for (var i = 0; i < _player.Body.Wounds.Count; i++)
                {
                    var w = _player.Body.Wounds[i];
                    if (!w.IsHealed && !w.IsBandaged && w.Type != WoundType.Burn && w.Type != WoundType.Fracture)
                    {
                        w.IsBandaged = true;
                        if (item.DefinitionId != "dirty_rag_bandage")
                        {
                            w.IsCleaned = true;
                        }

                        Proficiencies.RecordAction(ProficiencyKind.FirstAid);
                        DecrementOrRemove(item);
                        break;
                    }
                }
            }
            else if (item.Spec.HasTag(ItemTags.Manual) || item.Spec.HasTag(ItemTags.RecipePrint))
            {
                Crafting.ReadPrintedItem(item, item.Spec.ReadGameMinutes + 1f, Proficiencies, isUnderImmediateThreat: false);
            }
        }

        public void RegisterZombieKill()
        {
            ZombiesKilled++;
        }

        public void TriggerRollingAutosave()
        {
            if (SaveSystem == null || IsCharacterDead)
            {
                return;
            }

            Accessibility.WriteToMeta(PlayerMeta);
            BuildSaveBlocks(out var worldBlock, out var charBlock);
            SaveSystem.WriteRollingAutosave(worldBlock, charBlock, PlayerMeta);
        }

        public void SaveCurrentRunOnQuit()
        {
            if (SaveSystem == null || IsCharacterDead)
            {
                return;
            }

            Accessibility.WriteToMeta(PlayerMeta);
            BuildSaveBlocks(out var worldBlock, out var charBlock);
            SaveSystem.SaveOnQuit(worldBlock, charBlock, PlayerMeta);
        }

        /// <summary>
        /// Applies the seasonal <c>_SnowAmount</c> shader global, winter dressing mesh toggle,
        /// and sun/fog shift for the current calendar day (used both in Play Mode and Day 19 vs Day 21 visual capture).
        /// </summary>
        public void ApplySeasonVisuals(int? dayOverride = null)
        {
            if (dayOverride.HasValue)
            {
                var d = dayOverride.Value;
                Calendar.EvaluateAt(
                    d,
                    hourOfDay: 13.5f,
                    outdoorCelsius: d >= WorldDecayCalendar.WinterArrivalDay ? -8f : 7f,
                    baseWeather: d >= WorldDecayCalendar.WinterArrivalDay ? WeatherState.ClearCold : WeatherState.ClearCool);
            }

            Shader.SetGlobalFloat(WorldDecayCalendar.SnowAmountShaderProperty, Calendar.SnowAmount);

            if (winterDressingRoot != null)
            {
                winterDressingRoot.SetActive(Calendar.IsWinterDressingActive);
            }

            if (sunLight != null)
            {
                var blend = Calendar.SeasonAtmosphereBlend;
                // Autumn low golden-grey sun vs crisp pale blue-grey winter sun (docs/07, 7.3-7.4).
                var autumnSun = new Color(0.92f, 0.84f, 0.72f);
                var winterSun = new Color(0.78f, 0.86f, 0.95f);
                sunLight.color = Color.Lerp(autumnSun, winterSun, blend);
                sunLight.intensity = Mathf.Lerp(1.15f, 0.95f, blend);
            }

            var fogAutumn = new Color(0.45f, 0.48f, 0.49f);
            var fogWinter = new Color(0.66f, 0.71f, 0.76f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = Color.Lerp(fogAutumn, fogWinter, Calendar.SeasonAtmosphereBlend);
            RenderSettings.fogDensity = Mathf.Lerp(0.0042f, 0.0058f, Calendar.SeasonAtmosphereBlend);
        }

        private void SubscribeClock(SimClock clock)
        {
            if (clock == null || _clock == clock)
            {
                return;
            }

            UnsubscribeClock();
            _clock = clock;
            _clock.NeedsTick += OnNeedsTick;
            _clock.WorldTick += OnWorldTick;
        }

        private void UnsubscribeClock()
        {
            if (_clock == null)
            {
                return;
            }

            _clock.NeedsTick -= OnNeedsTick;
            _clock.WorldTick -= OnWorldTick;
            _clock = null;
        }

        private void OnNeedsTick(double gameSeconds)
        {
            if (_player == null || IsCharacterDead)
            {
                return;
            }

            SyncInventoryGarmentsToPlayer();

            if (_player.Core.Celsius < LowestCoreCelsius)
            {
                LowestCoreCelsius = _player.Core.Celsius;
            }

            if (_player.MeanWetness >= 0.35f)
            {
                HoursSpentWet += (float)(gameSeconds / 3600.0);
            }

            var damGen = DamGeneratorComponent.Current;
            if (damGen != null && damGen.Simulation != null && _clock != null)
            {
                damGen.Simulation.EmitContinuousMachineNoise(_clock.ElapsedGameSeconds, NoiseWorld.Current != null ? NoiseWorld.Current.Buffer : null);
            }
        }

        private void OnWorldTick(double gameSeconds)
        {
            if (_clock == null || IsCharacterDead)
            {
                return;
            }

            var weather = WeatherHost.Current;
            Calendar.Step(gameSeconds, _clock, weather);
            ApplySeasonVisuals();

            var outdoorTemp = Calendar.CurrentOutdoorCelsius;
            Inventory.StepWetnessAndThermalStorage(_player != null ? _player.MeanWetness : 0f, _player != null ? _player.AmbientCelsius : outdoorTemp);

            var damGen = DamGeneratorComponent.Current;
            var metaHost = FindFirstObjectByType<HordeMetaSimHost>();
            if (damGen != null && damGen.Simulation != null)
            {
                damGen.Simulation.StepWorldTick(
                    gameSeconds,
                    _clock.ElapsedGameSeconds,
                    Calendar,
                    NoiseWorld.Current != null ? NoiseWorld.Current.Buffer : null,
                    metaHost != null ? metaHost.Nodes : null);
                damGen.SyncRoomPower(Calendar);
            }

            var gameHours = (float)(gameSeconds / 3600.0);
            for (var i = 0; i < WorldContainerComponent.Active.Count; i++)
            {
                var wc = WorldContainerComponent.Active[i];
                if (wc == null || wc.Container == null)
                {
                    continue;
                }

                var localTemp = ThermalWorld.Current != null
                    ? ThermalWorld.Current.CelsiusAt(wc.transform.position)
                    : outdoorTemp;
                var buildingPowered = Calendar.IsGridPowered
                                      || (damGen != null && damGen.Simulation != null && damGen.Simulation.ProvidesPower && wc.Container.DistrictId == "hallow_dam");
                wc.Container.StepWorldStorage(gameHours, localTemp, buildingPowered);
            }

            // Rolling autosave every 10 game minutes (docs/09, 9.7).
            if (SaveSystem != null)
            {
                BuildSaveBlocks(out var worldBlock, out var charBlock);
                SaveSystem.StepPeriodicAutosave(worldBlock, charBlock, PlayerMeta);
            }
        }

        private void CheckForCharacterDeath()
        {
            if (_player == null || IsCharacterDead)
            {
                return;
            }

            string cause = null;
            if (_player.Core.Stage == HypothermiaStage.Dead)
            {
                cause = "hypothermia";
            }
            else if (_player.Body.HasBledOut)
            {
                cause = "exsanguination";
            }
            else if (_player.Bite.IsDead || _player.Illnesses.IsDead)
            {
                cause = "systemic fungal infection";
            }
            else if (_player.Needs.HoursStarving >= SurvivalNeeds.StarvationHoursToDeath)
            {
                cause = "starvation";
            }
            else if (_player.Needs.HoursDehydrated >= SurvivalNeeds.DehydrationHoursToDeath)
            {
                cause = "dehydration";
            }

            if (cause == null)
            {
                return;
            }

            IsCharacterDead = true;
            BuildSaveBlocks(out var worldBlock, out var charBlock);
            charBlock.IsDead = true;
            LastDeathSummary = SaveSystem?.TriggerPermadeath(charBlock, worldBlock, PlayerMeta, cause);
        }

        private bool TryResumeExistingSave()
        {
            if (SaveSystem == null)
            {
                return false;
            }

            var sceneContainers = new List<WorldContainer>(WorldContainerComponent.Active.Count);
            for (var i = 0; i < WorldContainerComponent.Active.Count; i++)
            {
                if (WorldContainerComponent.Active[i].Container != null)
                {
                    sceneContainers.Add(WorldContainerComponent.Active[i].Container);
                }
            }

            if (!SaveSystem.TryLoadOrRecover(sceneContainers, out var world, out var character, out var meta))
            {
                return false;
            }

            PlayerMeta = meta;
            Accessibility.ReadFromMeta(PlayerMeta);
            ActiveRunGuid = character.RunGuid;
            Inventory = character.Inventory;
            Proficiencies = character.Proficiencies;
            Crafting = character.Crafting;
            PaperMap.RestoreSaveRecords(character.MapMarkers);

            DistanceTravelledMetres = character.DistanceTravelledMetres;
            ZombiesKilled = character.ZombiesKilled;
            LowestCoreCelsius = character.LowestCoreCelsius;
            HoursSpentWet = character.HoursSpentWet;
            LastThreeFoodsEaten.Clear();
            LastThreeFoodsEaten.AddRange(character.LastThreeFoodsEaten);

            _clock?.RestoreElapsedGameSeconds(world.ElapsedGameSeconds);
            Calendar = new WorldDecayCalendar(world.GridFailureDay);
            if (_clock != null)
            {
                Calendar.EvaluateAt(_clock.Day, _clock.HourOfDay, ThermalWorld.Current != null ? ThermalWorld.Current.OutdoorCelsius : 6f, world.CurrentWeather);
            }

            // Rebind restored containers to scene components by ID.
            for (var i = 0; i < WorldContainerComponent.Active.Count; i++)
            {
                var wc = WorldContainerComponent.Active[i];
                for (var j = 0; j < world.Containers.Count; j++)
                {
                    if (string.Equals(wc.ContainerId, world.Containers[j].Id, StringComparison.Ordinal))
                    {
                        wc.BindRuntimeContainer(world.Containers[j]);
                        break;
                    }
                }
            }

            if (_player != null)
            {
                _player.Needs.Set(character.Needs.Calories, character.Needs.HydrationPercent, character.Needs.FatiguePercent);
                _player.Core.SetCelsius(character.CoreTemp.Celsius);
                _player.Stamina.Set(character.Stamina.Current);
                if (character.Body != null)
                {
                    _player.Body.RestoreSavedState(
                        character.Body.Blood,
                        character.Body.BacterialInfection,
                        character.Body.OnAntibiotics,
                        character.Body.OnPainkillers,
                        character.Body.Wounds);
                }

                if (_player.TryGetComponent<CharacterController>(out var cc))
                {
                    cc.enabled = false;
                    _player.transform.position = (Vector3)character.Position;
                    cc.enabled = true;
                }

                if (_player.TryGetComponent<FirstPersonController>(out var fpc))
                {
                    fpc.SetLookAngles(character.YawDegrees, 0f);
                }

                SyncInventoryGarmentsToPlayer(pullWetnessFromPlayer: false);
                _player.RefreshSurroundingsImmediate();
            }

            ApplySeasonVisuals();
            return true;
        }

        private void BuildSaveBlocks(out WorldStateBlock world, out CharacterStateBlock character)
        {
            world = new WorldStateBlock
            {
                ElapsedGameSeconds = _clock != null ? _clock.ElapsedGameSeconds : 0.0,
                GridFailureDay = Calendar.GridFailureDay,
                CurrentWeather = Calendar.EffectiveWeather,
            };

            var damGen = DamGeneratorComponent.Current;
            if (damGen != null && damGen.Simulation != null)
            {
                world.DamGeneratorRestored = damGen.Simulation.IsRestored;
                world.DamGeneratorRunning = damGen.Simulation.IsRunning;
                world.DamGeneratorDieselLitres = damGen.Simulation.DieselLitres;
                world.DamGeneratorTotalBurnedLitres = damGen.Simulation.TotalDieselBurnedLitres;
            }

            for (var i = 0; i < WorldContainerComponent.Active.Count; i++)
            {
                var wc = WorldContainerComponent.Active[i];
                if (wc != null && wc.Container != null)
                {
                    world.Containers.Add(wc.Container);
                }
            }

            var pPos = _player != null ? _player.transform.position : Vector3.zero;
            character = new CharacterStateBlock
            {
                RunGuid = ActiveRunGuid,
                IsDead = IsCharacterDead,
                Trait = Proficiencies.Trait,
                Position = new float3(pPos.x, pPos.y, pPos.z),
                YawDegrees = _player != null ? _player.transform.eulerAngles.y : 0f,
                Inventory = Inventory,
                Proficiencies = Proficiencies,
                Crafting = Crafting,
                DistanceTravelledMetres = DistanceTravelledMetres,
                ZombiesKilled = ZombiesKilled,
                LowestCoreCelsius = LowestCoreCelsius,
                HoursSpentWet = HoursSpentWet,
            };
            character.MapMarkers.AddRange(PaperMap.ExportSaveRecords());
            character.LastThreeFoodsEaten.AddRange(LastThreeFoodsEaten);

            if (_player != null)
            {
                character.Needs.Set(_player.Needs.Calories, _player.Needs.HydrationPercent, _player.Needs.FatiguePercent);
                character.CoreTemp.SetCelsius(_player.Core.Celsius);
                character.Stamina.Set(_player.Stamina.Current);
                character.Body.RestoreSavedState(
                    _player.Body.Blood,
                    _player.Body.BacterialInfection,
                    _player.Body.OnAntibiotics,
                    _player.Body.OnPainkillers,
                    _player.Body.Wounds);
            }
        }

        private void DecrementOrRemove(ItemInstance item)
        {
            if (item.StackCount > 1)
            {
                item.SetStackCount(item.StackCount - 1);
            }
            else if (item.Spec.MaxUses > 1 && item.RemainingUses > 1)
            {
                item.RemainingUses--;
            }
            else
            {
                Inventory.RemoveInstanceAnywhere(item);
            }
        }
    }
}
