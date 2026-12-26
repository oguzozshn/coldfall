using System;
using System.Collections.Generic;
using System.Globalization;
using Coldfall.Player;
using Coldfall.Sim;
using Coldfall.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Coldfall.Presentation
{
    /// <summary>
    /// Unified UI presenter for Coldfall: Title / Main Menu with Save &amp; Continue, Pause Menu
    /// with 10 Accessibility options, clickable dark-slate two-panel Weight Inventory, 9-slot
    /// Clothing screen, Paper Map, compact Vital Bars (Health / Warmth / Hunger / Thirst /
    /// Stamina) + subtle Crosshair + Objective strip, Bite Modal, and Permadeath Run Summary.
    /// Automatically unlocks the mouse cursor and sets <see cref="UiInputGate.GameplayBlocked"/>
    /// whenever any interactive overlay is open.
    /// </summary>
    public sealed class ColdfallDiegeticAndAccessibilityUI : MonoBehaviour
    {
        private const float InteractRayDistanceMetres = 2.5f;

        private SurvivalCharacter _player;
        private WorldContainerComponent _focusedContainer;
        private WorldContainerComponent _openedContainer;
        private FireComponent _focusedFire;
        private ThermalPortalComponent _focusedPortal;
        private DamGeneratorComponent _focusedGenerator;
        private InteractableDoor _focusedDoor;

        private bool _inventoryOpen;
        private bool _clothingOpen;
        private bool _mapOpen;
        private bool _pauseMenuOpen;
        private bool _traitSelectOpen;
        private bool _controlsOpen;
        private bool _notebookOpen;
        private bool _overloadConfirmPending;
        private bool _biteModalDismissed;
        private bool _showMinimalHud = true;
        private bool _wasBlocking;

        private ItemInstance _examinedItem;
        private ItemInstance _hoveredGarment;
        private PaperMapGlyph _selectedMapGlyph = PaperMapGlyph.Shelter;
        private Vector2 _invLeftScroll;
        private Vector2 _invRightScroll;
        private Vector2 _craftScroll;
        private Vector2 _clothingScroll;
        private Vector2 _pauseScroll;

        private Texture2D _texBgDark;
        private Texture2D _texPanel;
        private Texture2D _texCard;
        private Texture2D _texBorder;
        private Texture2D _texBtn;
        private Texture2D _texBtnHover;
        private Texture2D _texAccent;
        private Texture2D _texAccentHover;
        private Texture2D _texDanger;
        private Texture2D _texDangerHover;
        private Texture2D _texWhite;
        private Texture2D _texOverlayDim;

        private GUIStyle _stTitle;
        private GUIStyle _stSubtitle;
        private GUIStyle _stHeader;
        private GUIStyle _stBody;
        private GUIStyle _stSmall;
        private GUIStyle _stCenter;
        private GUIStyle _stCard;
        private GUIStyle _stBtn;
        private GUIStyle _stBtnPrimary;
        private GUIStyle _stBtnDanger;
        private GUIStyle _stToggle;
        private float _lastFontScale = -1f;

        private void Awake()
        {
            BuildThemeTextures();
        }

        private void OnDestroy()
        {
            DestroyTex(ref _texBgDark);
            DestroyTex(ref _texPanel);
            DestroyTex(ref _texCard);
            DestroyTex(ref _texBorder);
            DestroyTex(ref _texBtn);
            DestroyTex(ref _texBtnHover);
            DestroyTex(ref _texAccent);
            DestroyTex(ref _texAccentHover);
            DestroyTex(ref _texDanger);
            DestroyTex(ref _texDangerHover);
            DestroyTex(ref _texWhite);
            DestroyTex(ref _texOverlayDim);
            UiInputGate.GameplayBlocked = false;
            UiInputGate.OnMainMenu = false;
            CombatFeedbackState.Reset();
        }

        private void Update()
        {
            if (_player == null)
            {
                _player = FindFirstObjectByType<SurvivalCharacter>();
            }

            var session = ColdfallGameSession.Current;
            if (session == null || _player == null)
            {
                return;
            }

            var onMainMenu = session.MainMenuShown;
            var biteActive = !onMainMenu && _player.Bite.IsInfected && !_biteModalDismissed;
            var anyBlocking = onMainMenu
                              || _pauseMenuOpen
                              || _inventoryOpen
                              || _clothingOpen
                              || _mapOpen
                              || _traitSelectOpen
                              || _controlsOpen
                              || session.IsCharacterDead
                              || biteActive;

            UiInputGate.OnMainMenu = onMainMenu;
            UiInputGate.GameplayBlocked = anyBlocking;

            if (anyBlocking && (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (_wasBlocking && !anyBlocking)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            _wasBlocking = anyBlocking;

            if (_player.Bite.HasUnacknowledgedBiteNotification)
            {
                _biteModalDismissed = false;
            }

            if (!onMainMenu && !anyBlocking)
            {
                ScanLookTarget(session);
            }

            HandleKeyboardShortcuts(session);
        }

        private void ScanLookTarget(ColdfallGameSession session)
        {
            _focusedContainer = null;
            _focusedFire = null;
            _focusedPortal = null;
            _focusedGenerator = null;
            _focusedDoor = null;

            var cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            if (Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, InteractRayDistanceMetres))
            {
                _focusedDoor = hit.collider.GetComponentInParent<InteractableDoor>();
                _focusedContainer = hit.collider.GetComponentInParent<WorldContainerComponent>();
                _focusedFire = hit.collider.GetComponentInParent<FireComponent>();
                _focusedPortal = hit.collider.GetComponentInParent<ThermalPortalComponent>();
                _focusedGenerator = hit.collider.GetComponentInParent<DamGeneratorComponent>();
            }

            if (_focusedContainer != null && _focusedContainer.Container != null && _focusedContainer.Container.IsSearchInProgress)
            {
                var kb = Keyboard.current;
                var holdingE = kb != null && kb.eKey.isPressed;
                var interrupted = !holdingE && !session.Accessibility.TimedActionAutoComplete;
                _focusedContainer.Container.StepSearch(
                    Time.deltaTime,
                    interrupted,
                    NoiseWorld.Current != null ? NoiseWorld.Current.Buffer : null,
                    SimClockHost.Current != null ? SimClockHost.Current.ElapsedGameSeconds : 0d);

                if (_focusedContainer.Container.IsSearched)
                {
                    session.OnboardingSearchedContainer = true;
                    _openedContainer = _focusedContainer;
                    _inventoryOpen = true;
                }
            }
        }

        private void HandleKeyboardShortcuts(ColdfallGameSession session)
        {
            var kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            if (session.MainMenuShown)
            {
                if (kb.escapeKey.wasPressedThisFrame && (_traitSelectOpen || _controlsOpen))
                {
                    _traitSelectOpen = false;
                    _controlsOpen = false;
                }

                return;
            }

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (_controlsOpen || _traitSelectOpen || _inventoryOpen || _clothingOpen || _mapOpen || _notebookOpen)
                {
                    CloseSubPanels(session);
                    return;
                }

                _pauseMenuOpen = !_pauseMenuOpen;
                SetPaused(_pauseMenuOpen);
                return;
            }

            if (session.IsCharacterDead || _pauseMenuOpen || _traitSelectOpen || _controlsOpen)
            {
                return;
            }

            if (kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
            {
                _inventoryOpen = !_inventoryOpen;
                if (_inventoryOpen)
                {
                    _clothingOpen = false;
                    _mapOpen = false;
                    session.PaperMap.SetHeldOpen(false);
                }
                else
                {
                    _openedContainer = null;
                    _examinedItem = null;
                }
            }

            if (kb.kKey.wasPressedThisFrame)
            {
                _clothingOpen = !_clothingOpen;
                if (_clothingOpen)
                {
                    _inventoryOpen = false;
                    _mapOpen = false;
                    session.PaperMap.SetHeldOpen(false);
                }
            }

            if (kb.mKey.wasPressedThisFrame && session.Inventory.CountById("tourist_map") > 0)
            {
                _mapOpen = !_mapOpen;
                session.PaperMap.SetHeldOpen(_mapOpen);
                if (_mapOpen)
                {
                    _inventoryOpen = false;
                    _clothingOpen = false;
                }
            }

            if (kb.gKey.wasPressedThisFrame && !UiInputGate.GameplayBlocked)
            {
                DropPlayerPack(session);
            }

            if (kb.f5Key.wasPressedThisFrame)
            {
                session.SaveNow(ColdfallLocale.T("Hızlı kaydedildi (F5)", "Quick saved (F5)"));
            }

            if (kb.eKey.wasPressedThisFrame && !UiInputGate.GameplayBlocked)
            {
                if (_focusedDoor != null)
                {
                    _focusedDoor.Toggle();
                }
                else if (_focusedContainer != null && _focusedContainer.Container != null)
                {
                    if (_focusedContainer.Container.IsSearched)
                    {
                        _openedContainer = _focusedContainer;
                        _inventoryOpen = true;
                    }
                    else
                    {
                        _focusedContainer.Container.BeginSearch(
                            NoiseWorld.Current != null ? NoiseWorld.Current.Buffer : null,
                            SimClockHost.Current != null ? SimClockHost.Current.ElapsedGameSeconds : 0d);
                    }
                }
                else if (_focusedFire != null || _focusedGenerator != null)
                {
                    _inventoryOpen = true;
                }
            }
        }

        private void CloseSubPanels(ColdfallGameSession session)
        {
            _inventoryOpen = false;
            _clothingOpen = false;
            _mapOpen = false;
            _notebookOpen = false;
            _controlsOpen = false;
            _traitSelectOpen = false;
            _openedContainer = null;
            _examinedItem = null;
            session.PaperMap.SetHeldOpen(false);
        }

        private static void SetPaused(bool paused)
        {
            if (SimClockHost.Current != null)
            {
                SimClockHost.Current.IsPaused = paused;
            }
        }

        private void OnGUI()
        {
            var session = ColdfallGameSession.Current;
            if (session == null || _player == null)
            {
                return;
            }

            EnsureStyles(session.Accessibility.TextScaleMultiplier);

            if (!string.IsNullOrEmpty(session.SaveToastMessage) && session.SaveToastTimer > 0f)
            {
                var tr = new Rect(Screen.width - 268f, 56f, 252f, 32f);
                DrawBorderedPanel(tr, _texCard, _texAccent);
                GUI.Label(tr, session.SaveToastMessage, _stCenter);
            }

            if (session.MainMenuShown)
            {
                DrawMainMenu(session);
                if (_traitSelectOpen) DrawFiveTraitSelectorModal(session);
                if (_controlsOpen) DrawControlsAndGoalModal();
                return;
            }

            if (session.IsCharacterDead)
            {
                DrawForensicRunSummaryModal(session);
                return;
            }

            var access = session.Accessibility;
            access.GetAccentPaletteRgb(out var warmRgb, out var dangerRgb, out _);
            var warmColor = new Color(warmRgb.x, warmRgb.y, warmRgb.z, 1f);
            var dangerColor = new Color(dangerRgb.x, dangerRgb.y, dangerRgb.z, 1f);

            var anyPanelOpen = _inventoryOpen || _clothingOpen || _mapOpen || _pauseMenuOpen || _traitSelectOpen || _controlsOpen;

            if (!UiInputGate.GameplayBlocked)
            {
                DrawPlayerDamageFlash();
                DrawCrosshair(warmColor);
                DrawCombatFeedbackAndChargeBar(warmColor, dangerColor);
                DrawContextualPromptAndWorldActionRing();
            }

            if (!anyPanelOpen && (_showMinimalHud || access.NumericStatusReadout))
            {
                DrawObjectiveAndClockStrip(session);
                DrawBottomLeftVitalsHud(warmColor, dangerColor);
                DrawWeaponQuickBar(warmColor);
            }

            if (_player.Bite.IsInfected && !_biteModalDismissed && !_pauseMenuOpen && !_inventoryOpen && !_clothingOpen && !_mapOpen)
            {
                DrawUnmissableBiteNotification();
            }

            if (access.VisualSoundIndicators && ColdfallAudioDirector.Current != null)
            {
                DrawVisualSoundDirectionalRing(ColdfallAudioDirector.Current.ActiveVisualPulses, warmColor, dangerColor);
            }

            if (access.SubtitlesForDiegeticAudio && ColdfallAudioDirector.Current != null)
            {
                var sub = ColdfallAudioDirector.Current.LatestDiegeticSubtitle;
                if (!string.IsNullOrEmpty(sub))
                {
                    var w = Mathf.Min(Screen.width - 80f, 520f * access.TextScaleMultiplier);
                    var sr = new Rect((Screen.width - w) * 0.5f, Screen.height - 108f, w, 34f);
                    DrawBorderedPanel(sr, _texBgDark, _texBorder);
                    GUI.Label(sr, $"[{sub}]", _stCenter);
                }
            }

            if (_inventoryOpen) DrawTwoPanelInventory(session);
            if (_clothingOpen) DrawNineSlotClothing(session);
            if (_mapOpen) DrawPaperMap(session);
            if (_pauseMenuOpen) DrawPauseMenu(session);
            if (_traitSelectOpen) DrawFiveTraitSelectorModal(session);
            if (_controlsOpen) DrawControlsAndGoalModal();
        }

        private void DrawMainMenu(ColdfallGameSession session)
        {
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _texOverlayDim);

            // Top-right TR/EN language switch
            if (GUI.Button(new Rect(Screen.width - 116f, 18f, 96f, 30f), ColdfallLocale.IsTR ? "EN / TR" : "TR / EN", _stBtn))
            {
                ColdfallLocale.Toggle();
            }

            var panelW = 470f;
            var leftX = 72f;
            var topY = Mathf.Max(48f, (Screen.height - 470f) * 0.5f);

            GUI.Label(new Rect(leftX, topY, panelW, 64f), "COLDFALL", _stTitle);
            GUI.Label(new Rect(leftX + 2f, topY + 60f, panelW, 24f), ColdfallLocale.T("HALLOW VALLEY  ·  HAYATTA KALMA KORKUSU", "HALLOW VALLEY  ·  SURVIVAL HORROR"), _stSubtitle);

            var goalRect = new Rect(leftX, topY + 102f, panelW, 96f);
            DrawBorderedPanel(goalRect, _texPanel, _texBorder);
            GUI.Label(new Rect(goalRect.x + 14f, goalRect.y + 10f, goalRect.width - 28f, 20f), ColdfallLocale.T("AMACIN", "YOUR GOAL"), _stHeader);
            GUI.Label(
                new Rect(goalRect.x + 14f, goalRect.y + 32f, goalRect.width - 28f, 56f),
                ColdfallLocale.T(
                    "20. günde bastıracak ağır kıştan önce vadiye tutun. Isın, kurulan, yiyecek ve araç bul — zombi ısırıklarından kaçın (bölgede sadece 4 antifungal ampul var).",
                    "Survive the valley before deep winter arrives on Day 20. Stay warm, dry and fed — search houses for tools and fuel, avoid zombie bites (only 4 antifungal vials exist)."),
                _stBody);

            var btnY = topY + 218f;
            if (session.HasSavedRun)
            {
                var label = string.IsNullOrEmpty(session.SavedRunLabel)
                    ? ColdfallLocale.T("DEVAM ET", "CONTINUE RUN")
                    : ColdfallLocale.T($"DEVAM ET  ({session.SavedRunLabel})", $"CONTINUE RUN  ({session.SavedRunLabel})");
                if (GUI.Button(new Rect(leftX, btnY, panelW, 44f), label, _stBtnPrimary))
                {
                    if (!session.ContinueSavedRun())
                    {
                        _traitSelectOpen = true;
                    }
                }

                btnY += 54f;
            }

            if (GUI.Button(new Rect(leftX, btnY, panelW, 44f), ColdfallLocale.T("YENİ OYUN", "NEW RUN"), session.HasSavedRun ? _stBtn : _stBtnPrimary))
            {
                _controlsOpen = false;
                _traitSelectOpen = true;
            }

            btnY += 54f;
            if (GUI.Button(new Rect(leftX, btnY, panelW, 40f), ColdfallLocale.T("KONTROLLER & NASIL OYNANIR", "CONTROLS & HOW TO SURVIVE"), _stBtn))
            {
                _traitSelectOpen = false;
                _controlsOpen = true;
            }

            btnY += 50f;
            if (GUI.Button(new Rect(leftX, btnY, panelW, 40f), ColdfallLocale.T("ÇIKIŞ", "QUIT"), _stBtnDanger))
            {
                Application.Quit();
            }

            GUI.Label(
                new Rect(leftX, Screen.height - 40f, 760f, 24f),
                ColdfallLocale.T(
                    "WASD Hareket · Fare Bakış · Sol Tık Vur · Sağ Tık İt · 1-4 Silah · E Etkileşim · Tab Envanter · F5 Kaydet · Esc Menü",
                    "WASD Move · Mouse Look · LMB Charge Attack · RMB Shove · 1-4 Weapon · E Interact · Tab Inventory · F5 Save · Esc Pause"),
                _stSmall);
        }

        private void DrawPlayerDamageFlash()
        {
            const float flashDuration = 0.55f;
            var age = Time.unscaledTime - CombatFeedbackState.LastPlayerDamageTime;
            if (age < 0f || age >= flashDuration)
            {
                return;
            }

            var t = 1f - (age / flashDuration);
            var intensity = Mathf.Clamp01(t * t);
            var w = (float)Screen.width;
            var h = (float)Screen.height;
            var border = Mathf.Lerp(26f, 64f, intensity);
            var prev = GUI.color;

            // Soft full-screen crimson wash
            GUI.color = new Color(0.72f, 0.06f, 0.06f, 0.28f * intensity);
            GUI.DrawTexture(new Rect(0f, 0f, w, h), _texWhite);

            // Stronger crimson edge vignette bands
            GUI.color = new Color(0.82f, 0.05f, 0.05f, 0.62f * intensity);
            GUI.DrawTexture(new Rect(0f, 0f, w, border), _texWhite);
            GUI.DrawTexture(new Rect(0f, h - border, w, border), _texWhite);
            GUI.DrawTexture(new Rect(0f, border, border, Mathf.Max(0f, h - border * 2f)), _texWhite);
            GUI.DrawTexture(new Rect(w - border, border, border, Mathf.Max(0f, h - border * 2f)), _texWhite);

            // Brief numeric blood-loss cue above the crosshair
            if (CombatFeedbackState.LastPlayerDamageAmount > 0.1f && age < 0.7f)
            {
                GUI.color = new Color(1f, 0.34f, 0.30f, Mathf.Clamp01(t * 1.4f));
                var amt = Mathf.RoundToInt(CombatFeedbackState.LastPlayerDamageAmount);
                GUI.Label(new Rect(w * 0.5f - 80f, h * 0.5f - 64f, 160f, 22f), $"-{amt} {ColdfallLocale.T("KAN", "BLOOD")}", _stCenter);
            }

            GUI.color = prev;
        }

        private void DrawCrosshair(Color warmColor)
        {
            var interactable = _focusedDoor != null || _focusedContainer != null || _focusedFire != null || _focusedPortal != null || _focusedGenerator != null;
            var cx = Screen.width * 0.5f;
            var cy = Screen.height * 0.5f;
            var sz = interactable ? 6f : 4f;
            var prev = GUI.color;
            GUI.color = interactable ? warmColor : new Color(0.90f, 0.92f, 0.94f, 0.65f);
            GUI.DrawTexture(new Rect(cx - sz * 0.5f, cy - sz * 0.5f, sz, sz), _texWhite);
            GUI.color = prev;
        }

        private void DrawObjectiveAndClockStrip(ColdfallGameSession session)
        {
            var clock = SimClockHost.Current;
            var day = clock != null ? clock.Day : 1;
            var hour = clock != null ? Mathf.FloorToInt(clock.HourOfDay) : 6;
            var min = clock != null ? Mathf.FloorToInt((clock.HourOfDay - hour) * 60f) : 0;
            var isWinter = day >= WorldDecayCalendar.WinterArrivalDay;
            var season = ColdfallLocale.Season(isWinter);

            string goalText;
            if (_player.Bite.IsInfected)
            {
                goalText = ColdfallLocale.T("ACİL: İç mekânda Antifungal Ampul enjekte et (4 adet var)", "URGENT: Inject an Antifungal Vial indoors (only 4 exist)");
            }
            else if (!session.OnboardingSearchedContainer)
            {
                goalText = ColdfallLocale.T("1/4  Dolap/tezgâh ara [E basılı tut] — malzeme topla", "1/4  Search cabinet/table [Hold E] — gather supplies");
            }
            else if (!session.OnboardingWarmedByFire)
            {
                goalText = ColdfallLocale.T("2/4  Ateş başında ısın ve ıslak kıyafetlerini kurut", "2/4  Warm up by the hearth and dry wet clothes");
            }
            else if (!session.OnboardingLeftShelter)
            {
                goalText = ColdfallLocale.T("3/4  Sığınaktan çıkıp Cross Street'te yiyecek ve araç ara", "3/4  Head outside to Cross Street for food and gear");
            }
            else if (!isWinter)
            {
                goalText = ColdfallLocale.T("4/4  20. gündeki ağır kışa hazırlan — yakıt ve yiyecek biriktir", "4/4  Prepare for Winter on Day 20 — stockpile fuel & food");
            }
            else
            {
                goalText = ColdfallLocale.T("KIŞ: Yakıt, yiyecek ve temiz suyu idareli kullan", "WINTER: Ration fuel, food & clean water");
            }

            var gr = new Rect(16f, 14f, Mathf.Min(500f, Screen.width * 0.48f), 32f);
            DrawBorderedPanel(gr, _texBgDark, _player.Bite.IsInfected ? _texDanger : _texBorder);
            GUI.Label(new Rect(gr.x + 12f, gr.y + 6f, gr.width - 20f, 20f), goalText, _stSmall);

            var inv = session.Inventory;
            var clockText = ColdfallLocale.T(
                $"GÜN {day} · {season} · {hour:D2}:{min:D2} · {inv.TotalWeightKg:F1}/{inv.CapacityKg:F0} kg",
                $"DAY {day} · {season} · {hour:D2}:{min:D2} · {inv.TotalWeightKg:F1}/{inv.CapacityKg:F0} kg");
            var cr = new Rect(Screen.width - 322f, 14f, 306f, 32f);
            DrawBorderedPanel(cr, _texBgDark, _texBorder);
            GUI.Label(cr, clockText, _stCenter);
        }

        private void DrawBottomLeftVitalsHud(Color warmColor, Color dangerColor)
        {
            var card = new Rect(16f, Screen.height - 178f, 260f, 162f);
            DrawBorderedPanel(card, _texBgDark, _texBorder);

            var hp01 = Mathf.Clamp01(_player.Body.Blood / Body.MaxBlood);
            var warmth01 = Mathf.InverseLerp(28f, 37.2f, _player.Core.Celsius);
            var hunger01 = Mathf.Clamp01(_player.Needs.Calories / 2500f);
            var thirst01 = Mathf.Clamp01(_player.Needs.HydrationPercent / 100f);
            var wet01 = Mathf.Clamp01(_player.MeanWetness);
            var fatigue01 = Mathf.Clamp01(_player.Needs.FatiguePercent / 100f);
            var stam01 = Mathf.Clamp01(_player.Stamina.Normalized);

            var hpCol = hp01 < 0.35f ? dangerColor : new Color(0.76f, 0.28f, 0.24f, 1f);
            var warmCol = _player.Core.Celsius < 35.0f ? new Color(0.36f, 0.56f, 0.78f, 1f) : warmColor;
            var foodCol = new Color(0.66f, 0.54f, 0.34f, 1f);
            var waterCol = new Color(0.35f, 0.58f, 0.68f, 1f);
            var wetCol = new Color(0.32f, 0.54f, 0.74f, 1f);
            var fatCol = new Color(0.58f, 0.52f, 0.66f, 1f);
            var stamCol = new Color(0.72f, 0.76f, 0.78f, 1f);

            var x = card.x + 12f;
            var y = card.y + 8f;
            var w = card.width - 24f;
            DrawVitalBar(x, y, w, ColdfallLocale.T("CAN", "HEALTH"), $"{Mathf.RoundToInt(hp01 * 100f)}%", hp01, hpCol); y += 18f;
            DrawVitalBar(x, y, w, ColdfallLocale.T("ISI", "WARMTH"), $"{_player.Core.Celsius:F1}C", warmth01, warmCol); y += 18f;
            DrawVitalBar(x, y, w, ColdfallLocale.T("AÇLIK", "HUNGER"), $"{Mathf.RoundToInt(hunger01 * 100f)}%", hunger01, foodCol); y += 18f;
            DrawVitalBar(x, y, w, ColdfallLocale.T("SUSUZ", "THIRST"), $"{Mathf.RoundToInt(thirst01 * 100f)}%", thirst01, waterCol); y += 18f;
            DrawVitalBar(x, y, w, ColdfallLocale.T("ISLAK", "WET"), $"{Mathf.RoundToInt(wet01 * 100f)}%", wet01, wetCol); y += 18f;
            DrawVitalBar(x, y, w, ColdfallLocale.T("YORGUN", "FATIGUE"), $"{Mathf.RoundToInt(fatigue01 * 100f)}%", fatigue01, fatCol); y += 18f;
            DrawVitalBar(x, y, w, ColdfallLocale.T("NEFES", "STAMINA"), $"{Mathf.RoundToInt(stam01 * 100f)}%", stam01, stamCol);

            // Compact live status badges right above the vitals card.
            var badges = new List<string>(4);
            if (_player.Bite.IsInfected) badges.Add(ColdfallLocale.T("ISIRILDI", "BITTEN"));
            if (_player.Body.BleedPerHour > 0.1f) badges.Add(ColdfallLocale.T("KANAMA", "BLEED"));
            if (_player.Core.Celsius < 35.0f) badges.Add(ColdfallLocale.T("ÜŞÜYOR", "COLD"));
            if (_player.MeanWetness > 0.40f) badges.Add(ColdfallLocale.T("ISLAK", "WET"));
            if (_player.RadiantHeat > 0.5f) badges.Add(ColdfallLocale.T("ISINIYOR", "WARMING"));

            var bx = card.x;
            for (var i = 0; i < badges.Count && i < 4; i++)
            {
                var br = new Rect(bx, card.y - 24f, 64f, 20f);
                var isDanger = badges[i] == "ISIRILDI" || badges[i] == "BITTEN" || badges[i] == "KANAMA" || badges[i] == "BLEED";
                DrawBorderedPanel(br, isDanger ? _texDanger : _texBgDark, isDanger ? _texDanger : _texAccent);
                GUI.Label(br, badges[i], _stCenter);
                bx += 68f;
            }
        }

        private void DrawWeaponQuickBar(Color warmColor)
        {
            var switcher = _player.GetComponent<WeaponSwitcher>();
            var active = switcher != null ? switcher.ActiveSlot : 0;
            var shells = switcher != null ? switcher.ShotgunShells : 0;

            const float slotW = 116f;
            const float gap = 6f;
            var totalW = slotW * 4f + gap * 3f;
            var sx = (Screen.width - totalW) * 0.5f;
            var sy = Screen.height - 48f;

            for (var i = 0; i < 4; i++)
            {
                var r = new Rect(sx + i * (slotW + gap), sy, slotW, 34f);
                var isSel = i == active;
                var owned = switcher == null || switcher.OwnsSlot(i);
                DrawBorderedPanel(r, isSel ? _texCard : _texBgDark, isSel ? _texAccent : _texBorder);
                var txt = i == 3
                    ? $"[{i + 1}] {ColdfallLocale.WeaponName(i)} ({shells})"
                    : $"[{i + 1}] {ColdfallLocale.WeaponName(i)}";
                var prevC = GUI.color;
                if (!owned && !isSel)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.42f);
                }

                GUI.Label(r, txt, _stCenter);
                GUI.color = prevC;
            }
        }

        private void DrawVitalBar(float x, float y, float w, string label, string value, float pct, Color fill)
        {
            GUI.Label(new Rect(x, y, 64f, 16f), label, _stSmall);
            var bx = x + 66f;
            var bw = w - 118f;
            GUI.DrawTexture(new Rect(bx, y + 3f, bw, 10f), _texCard);
            var prev = GUI.color;
            GUI.color = fill;
            GUI.DrawTexture(new Rect(bx + 1f, y + 4f, Mathf.Max(0f, (bw - 2f) * pct), 8f), _texWhite);
            GUI.color = prev;
            GUI.Label(new Rect(bx + bw + 6f, y, 48f, 16f), value, _stSmall);
        }

        private void DrawCombatFeedbackAndChargeBar(Color warmColor, Color dangerColor)
        {
            var cx = Screen.width * 0.5f;
            var cy = Screen.height * 0.5f;

            // 1. Sleek melee charge meter directly beneath crosshair while holding Left-Click.
            if (CombatFeedbackState.IsCharging && CombatFeedbackState.Charge01 > 0.02f)
            {
                var bw = 88f;
                var br = new Rect(cx - bw * 0.5f, cy + 22f, bw, 6f);
                GUI.DrawTexture(br, _texBgDark);
                var prevC = GUI.color;
                GUI.color = CombatFeedbackState.Charge01 >= 0.9f ? warmColor : new Color(0.86f, 0.88f, 0.90f, 0.9f);
                GUI.DrawTexture(new Rect(br.x + 1f, br.y + 1f, (br.width - 2f) * CombatFeedbackState.Charge01, br.height - 2f), _texWhite);
                GUI.color = prevC;
            }

            var age = Time.unscaledTime - CombatFeedbackState.LastEventTime;
            if (age < 0f || CombatFeedbackState.LastKind == CombatFeedbackKind.None)
            {
                return;
            }

            // 2. Crisp diagonal hitmarker X on crosshair (0.28 s flash; bigger crimson flash on kill).
            const float markerLife = 0.28f;
            if (age < markerLife)
            {
                var a = 1f - age / markerLife;
                var isKill = CombatFeedbackState.LastKind == CombatFeedbackKind.ZombieKill;
                var isClip = CombatFeedbackState.LastKind == CombatFeedbackKind.WallClip;
                var col = isKill ? dangerColor : isClip ? new Color(0.70f, 0.72f, 0.75f, a) : warmColor;
                col.a = a;
                var arm = isKill ? 10f : 7f;
                var gap = 5f;
                var prevColor = GUI.color;
                var prevMatrix = GUI.matrix;
                GUI.color = col;
                for (var dir = 0; dir < 4; dir++)
                {
                    var ang = 45f + dir * 90f;
                    GUI.matrix = prevMatrix;
                    GUIUtility.RotateAroundPivot(ang, new Vector2(cx, cy));
                    GUI.DrawTexture(new Rect(cx + gap, cy - 1.25f, arm, 2.5f), _texWhite);
                }
                GUI.matrix = prevMatrix;
                GUI.color = prevColor;
            }

            // 3. Target HP bar above crosshair for 2.2 s after hitting a zombie.
            if (CombatFeedbackState.ShowTargetHpBar && age < 2.2f)
            {
                var fade = Mathf.Clamp01((2.2f - age) / 0.45f);
                var bw = 116f;
                var br = new Rect(cx - bw * 0.5f, cy - 30f, bw, 8f);
                var prevC = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, fade);
                GUI.DrawTexture(br, _texBgDark);
                GUI.color = new Color(0.80f, 0.26f, 0.22f, fade);
                GUI.DrawTexture(new Rect(br.x + 1f, br.y + 1f, (br.width - 2f) * CombatFeedbackState.LastTargetHp01, br.height - 2f), _texWhite);
                GUI.color = prevC;
            }

            // 4. Crisp short combat label ("HIT -28", "HEAD -45", "KILLED!", "SHOVED", "BLOCKED (WALL)").
            if (age < 0.95f && !string.IsNullOrEmpty(CombatFeedbackState.LastLabel))
            {
                var fade = Mathf.Clamp01((0.95f - age) / 0.35f);
                var prevC = GUI.color;
                GUI.color = CombatFeedbackState.LastKind == CombatFeedbackKind.ZombieKill
                    ? new Color(1f, 0.45f, 0.38f, fade)
                    : CombatFeedbackState.LastKind == CombatFeedbackKind.WallClip
                        ? new Color(0.76f, 0.78f, 0.80f, fade)
                        : new Color(0.95f, 0.72f, 0.38f, fade);
                GUI.Label(new Rect(cx - 90f, cy + 32f, 180f, 20f), CombatFeedbackState.LastLabel, _stCenter);
                GUI.color = prevC;
            }
        }

        private void DrawContextualPromptAndWorldActionRing()
        {
            string prompt = null;
            if (_focusedDoor != null)
            {
                prompt = _focusedDoor.IsOpen
                    ? ColdfallLocale.T("[E] Kapıyı Kapat", "[E] Close Door")
                    : ColdfallLocale.T("[E] Kapıyı Aç", "[E] Open Door");
            }
            else if (_focusedContainer != null && _focusedContainer.Container != null)
            {
                var c = _focusedContainer.Container;
                prompt = c.IsSearched
                    ? ColdfallLocale.T($"[E] {c.DisplayName} Aç", $"[E] Open {c.DisplayName}")
                    : ColdfallLocale.T($"[E basılı tut] {c.DisplayName} Ara", $"[Hold E] Search {c.DisplayName}");

                if (c.IsSearchInProgress && Camera.main != null)
                {
                    var screenPt = Camera.main.WorldToScreenPoint(_focusedContainer.transform.position + Vector3.up * 0.5f);
                    if (screenPt.z > 0f)
                    {
                        var pct = Mathf.Clamp01(c.ActiveSearchElapsedSeconds / Mathf.Max(0.1f, c.SearchDurationSeconds));
                        var pr = new Rect(screenPt.x - 75f, Screen.height - screenPt.y - 12f, 150f, 22f);
                        DrawBorderedPanel(pr, _texBgDark, _texBorder);
                        var prev = GUI.color;
                        GUI.color = new Color(0.88f, 0.54f, 0.18f, 1f);
                        GUI.DrawTexture(new Rect(pr.x + 2f, pr.y + 2f, (pr.width - 4f) * pct, pr.height - 4f), _texWhite);
                        GUI.color = prev;
                        GUI.Label(pr, ColdfallLocale.T($"Aranıyor {(int)(pct * 100f)}%", $"Searching {(int)(pct * 100f)}%"), _stCenter);
                    }
                }
            }
            else if (_focusedFire != null)
            {
                prompt = _focusedFire.IsLit
                    ? ColdfallLocale.T("[E] Ateş İşlemleri (Pişir / Kaynat / Odun Ekle)", "[E] Fire Actions (Cook / Boil / Fuel)")
                    : ColdfallLocale.T("[E] Şömine / Sobayı Yak", "[E] Light Stove / Fireplace");
            }
            else if (_focusedGenerator != null && _focusedGenerator.Simulation != null)
            {
                prompt = _focusedGenerator.Simulation.IsRestored
                    ? ColdfallLocale.T("[E] Baraj Dizel Jeneratörü", "[E] Dam Diesel Generator")
                    : ColdfallLocale.T("[E] Bozuk Jeneratörü İncele (Regülatör + Anahtar + Dizel)", "[E] Inspect Broken Generator (Governor + Wrench + Diesel)");
            }

            if (!string.IsNullOrEmpty(prompt))
            {
                var r = new Rect(Screen.width * 0.5f - 240f, Screen.height - 94f, 480f, 32f);
                DrawBorderedPanel(r, _texBgDark, _texAccent);
                GUI.Label(r, prompt, _stCenter);
            }
        }

        private void DrawTwoPanelInventory(ColdfallGameSession session)
        {
            var inv = session.Inventory;
            var invCulture = CultureInfo.InvariantCulture;
            var pad = 42f;
            var panelRect = new Rect(pad, 58f, Screen.width - pad * 2f, Screen.height - 110f);
            DrawBorderedPanel(panelRect, _texPanel, _texBorder);

            GUI.Label(new Rect(panelRect.x + 18f, panelRect.y + 12f, 340f, 26f), ColdfallLocale.T("ENVANTER & ÜRETİM", "INVENTORY & CRAFTING"), _stHeader);
            if (GUI.Button(new Rect(panelRect.xMax - 134f, panelRect.y + 10f, 118f, 28f), ColdfallLocale.T("KAPAT [Tab]", "CLOSE [Tab]"), _stBtnPrimary))
            {
                CloseSubPanels(session);
                return;
            }

            var contentRect = new Rect(panelRect.x + 18f, panelRect.y + 46f, panelRect.width - 36f, panelRect.height - 62f);
            var leftW = contentRect.width * 0.53f;
            var rightX = contentRect.x + leftW + 18f;
            var rightW = contentRect.width - leftW - 18f;

            GUILayout.BeginArea(new Rect(contentRect.x, contentRect.y, leftW, contentRect.height));
            var enc = inv.Encumbrance;
            var rawWtPct = inv.TotalWeightKg / Mathf.Max(0.1f, inv.CapacityKg);
            var isOverloaded = rawWtPct > 1f;
            var wtPct = Mathf.Clamp01(rawWtPct);
            GUILayout.Label(
                ColdfallLocale.T(
                    $"TAŞINAN: {inv.TotalWeightKg.ToString("F2", invCulture)} / {inv.CapacityKg.ToString("F1", invCulture)} kg  ({enc.Band})",
                    $"CARRIED: {inv.TotalWeightKg.ToString("F2", invCulture)} / {inv.CapacityKg.ToString("F1", invCulture)} kg  ({enc.Band})"),
                _stHeader);

            var wtBar = GUILayoutUtility.GetRect(leftW - 4f, 10f);
            GUI.DrawTexture(wtBar, _texCard);
            var prev = GUI.color;
            GUI.color = isOverloaded ? new Color(0.84f, 0.22f, 0.18f) : new Color(0.88f, 0.54f, 0.18f);
            GUI.DrawTexture(new Rect(wtBar.x + 1f, wtBar.y + 1f, (wtBar.width - 2f) * wtPct, wtBar.height - 2f), _texWhite);
            GUI.color = prev;

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ColdfallLocale.T("Çantayı Bırak [G]", "Drop Pack [G]"), _stBtn, GUILayout.Height(28f)))
            {
                DropPlayerPack(session);
            }

            if (GUILayout.Button(ColdfallLocale.T("Kıyafetler [K]", "Clothing [K]"), _stBtn, GUILayout.Height(28f)))
            {
                _inventoryOpen = false;
                _clothingOpen = true;
                GUILayout.EndHorizontal();
                GUILayout.EndArea();
                return;
            }

            if (inv.CountById("known_recipes_notebook") > 0
                && GUILayout.Button(_notebookOpen ? ColdfallLocale.T("Defteri Gizle", "Hide Notebook") : ColdfallLocale.T("Tarif Defteri", "Recipes Note"), _stBtn, GUILayout.Height(28f)))
            {
                _notebookOpen = !_notebookOpen;
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(8f);

            _invLeftScroll = GUILayout.BeginScrollView(_invLeftScroll, GUILayout.Height(contentRect.height * 0.54f));
            var allItems = inv.FlattenAllItems();
            if (allItems.Count == 0)
            {
                GUILayout.Label(ColdfallLocale.T("Çantan boş.", "Your pack is empty."), _stBody);
            }

            for (var i = 0; i < allItems.Count; i++)
            {
                var item = allItems[i];
                GUILayout.BeginHorizontal(_stCard);
                var countSuffix = item.StackCount > 1 ? $"  x{item.StackCount}" : string.Empty;
                GUILayout.Label($"{item.Spec.DisplayName}{countSuffix}", _stBody);
                GUILayout.Label($"{item.TotalWeightKg:F2} kg", _stSmall, GUILayout.Width(58f));

                if (GUILayout.Button(ColdfallLocale.T("Bilgi", "Info"), _stBtn, GUILayout.Width(48f), GUILayout.Height(24f)))
                {
                    _examinedItem = item;
                    _notebookOpen = false;
                }

                if (item.Spec.IsClothing && GUILayout.Button(ColdfallLocale.T("Giy", "Wear"), _stBtnPrimary, GUILayout.Width(54f), GUILayout.Height(24f)))
                {
                    inv.EquipClothing(item);
                    session.SyncInventoryGarmentsToPlayer();
                    break;
                }

                if ((item.Spec.Category == ItemCategory.Food || item.Spec.Category == ItemCategory.Drink || item.Spec.Category == ItemCategory.Medical || item.Spec.HasTag(ItemTags.Manual) || item.Spec.HasTag(ItemTags.RecipePrint))
                    && GUILayout.Button(ColdfallLocale.T("Kullan", "Use"), _stBtnPrimary, GUILayout.Width(56f), GUILayout.Height(24f)))
                {
                    session.ConsumeInventoryItem(item);
                    break;
                }

                if (_openedContainer != null && _openedContainer.Container != null
                    && GUILayout.Button(ColdfallLocale.T("Koy", "Store"), _stBtn, GUILayout.Width(54f), GUILayout.Height(24f)))
                {
                    if (_openedContainer.Container.TryDeposit(item))
                    {
                        inv.RemoveInstanceAnywhere(item);
                        session.SyncInventoryGarmentsToPlayer();
                        break;
                    }
                }

                GUILayout.EndHorizontal();
                GUILayout.Space(3f);
            }

            GUILayout.EndScrollView();

            GUILayout.Space(6f);
            if (_notebookOpen)
            {
                GUILayout.Label(session.Crafting.ReadKnownRecipesNotebook(), _stSmall);
            }
            else if (_examinedItem != null)
            {
                GUILayout.BeginVertical(_stCard);
                GUILayout.Label(ItemExamine.Inspect(_examinedItem).FormattedText, _stSmall);
                GUILayout.EndVertical();
            }

            GUILayout.EndArea();

            GUILayout.BeginArea(new Rect(rightX, contentRect.y, rightW, contentRect.height));
            if (_openedContainer != null && _openedContainer.Container != null)
            {
                var c = _openedContainer.Container;
                GUILayout.Label($"{c.DisplayName.ToUpperInvariant()}  ({c.TotalWeightKg:F1}/{c.CapacityKg:F0} kg)", _stHeader);
                if (c.Items.Count > 0)
                {
                    var wouldOverload = inv.TotalWeightKg + c.TotalWeightKg > inv.CapacityKg;
                    var moveLabel = _overloadConfirmPending
                        ? ColdfallLocale.T("Aşırı Yükle Hepsini Al (Onayla)", "Confirm Overload Take All")
                        : ColdfallLocale.T("Hepsini Al", "Take Everything");
                    if (GUILayout.Button(moveLabel, _stBtnPrimary, GUILayout.Height(28f)))
                    {
                        if (wouldOverload && !_overloadConfirmPending)
                        {
                            _overloadConfirmPending = true;
                        }
                        else
                        {
                            _overloadConfirmPending = false;
                            for (var i = c.Items.Count - 1; i >= 0; i--)
                            {
                                c.TryTake(c.Items[i], inv, allowOverload: true);
                            }
                        }
                    }
                }

                GUILayout.Space(6f);
                _invRightScroll = GUILayout.BeginScrollView(_invRightScroll, GUILayout.Height(contentRect.height * 0.50f));
                for (var i = 0; i < c.Items.Count; i++)
                {
                    var ci = c.Items[i];
                    GUILayout.BeginHorizontal(_stCard);
                    GUILayout.Label($"{ci.Spec.DisplayName} x{ci.StackCount}  ({ci.TotalWeightKg:F2} kg)", _stBody);
                    if (GUILayout.Button(ColdfallLocale.T("Al", "Take"), _stBtnPrimary, GUILayout.Width(60f), GUILayout.Height(24f)))
                    {
                        c.TryTake(ci, inv, count: 1, allowOverload: true);
                        break;
                    }
                    GUILayout.EndHorizontal();
                    GUILayout.Space(3f);
                }

                GUILayout.EndScrollView();
            }
            else if (_focusedFire != null && _focusedFire.Fire != null)
            {
                GUILayout.Label(ColdfallLocale.T("ATEŞ İŞLEMLERİ", "FIRE ACTIONS"), _stHeader);
                if (!_focusedFire.IsLit && inv.HasItemWithTag(ItemTags.HeatSource) && GUILayout.Button(ColdfallLocale.T("Ateşi Yak", "Light Fire"), _stBtnPrimary, GUILayout.Height(30f)))
                {
                    _focusedFire.Fire.Light();
                }

                if (inv.CountById("dry_firewood") > 0 && GUILayout.Button(ColdfallLocale.T("Kuru Odun Ekle (+1.0 kg)", "Add Dry Firewood (+1.0 kg)"), _stBtn, GUILayout.Height(30f)))
                {
                    if (inv.ConsumeById("dry_firewood", 1)) _focusedFire.Fire.AddFuel(1.0f);
                }

                if (_focusedFire.IsLit && GUILayout.Button(ColdfallLocale.T("Söndür", "Extinguish"), _stBtnDanger, GUILayout.Height(30f)))
                {
                    _focusedFire.Fire.Extinguish();
                }
            }
            else
            {
                GUILayout.Label(ColdfallLocale.T("YAKINDAKİLER", "NEARBY"), _stHeader);
                GUILayout.BeginVertical(_stCard);
                GUILayout.Label(ColdfallLocale.T("2.5 m içindeki dolap, tezgâh, kapı, şömine veya jeneratöre bakıp [E] tuşuna bas.", "Look at a cabinet, workbench, door, fireplace or generator within 2.5 m and press [E]."), _stBody);
                GUILayout.EndVertical();
            }

            GUILayout.Space(12f);
            var activeCtx = _focusedFire != null && _focusedFire.IsLit ? InteractionContext.AtFire
                : _focusedPortal != null ? InteractionContext.AtPortal
                : _focusedGenerator != null ? InteractionContext.AtDamGenerator
                : InteractionContext.InHand;
            var stationTags = activeCtx == InteractionContext.AtFire ? new[] { ItemTags.HeatSource } : null;
            var contextRecipes = session.Crafting.GetAvailableInContext(activeCtx, inv, stationTags);
            GUILayout.Label(ColdfallLocale.T($"ÜRETİM ({activeCtx})", $"CRAFTING ({activeCtx})"), _stHeader);
            if (contextRecipes.Count == 0)
            {
                GUILayout.Label(ColdfallLocale.T("Mevcut eşyalarla yapılabilecek tarif yok.", "No recipes available with current items/station."), _stSmall);
            }
            else
            {
                _craftScroll = GUILayout.BeginScrollView(_craftScroll, GUILayout.Height(Mathf.Min(180f, contentRect.height * 0.36f)));
                for (var r = 0; r < contextRecipes.Count; r++)
                {
                    var rec = contextRecipes[r];
                    if (GUILayout.Button(rec.DisplayName, _stBtn, GUILayout.Height(28f)))
                    {
                        var nb = NoiseWorld.Current != null ? NoiseWorld.Current.Buffer : null;
                        session.Crafting.TryExecute(rec, activeCtx, inv, session.Proficiencies, stationTags, nb);
                        if (rec.Id == "restore_dam_generator" && _focusedGenerator != null && _focusedGenerator.Simulation != null)
                        {
                            _focusedGenerator.Simulation.TryRestoreFuelAndStart(true, true, 10f, nb);
                        }
                    }
                    GUILayout.Space(3f);
                }

                GUILayout.EndScrollView();
            }

            GUILayout.EndArea();
        }

        private void DrawNineSlotClothing(ColdfallGameSession session)
        {
            var rect = new Rect(90f, 56f, Screen.width - 180f, Screen.height - 112f);
            DrawBorderedPanel(rect, _texPanel, _texBorder);
            var totalIns = 0f;
            foreach (var kv in session.Inventory.WornSlots)
            {
                totalIns += kv.Value.EffectiveInsulation;
            }
            GUI.Label(
                new Rect(rect.x + 18f, rect.y + 12f, 540f, 24f),
                ColdfallLocale.T($"KIYAFET KATMANLARI (9 YUVA) · Toplam Yalıtım {totalIns:F1}", $"CLOTHING LAYERS (9 SLOTS) · Total Insulation {totalIns:F1}"),
                _stHeader);
            if (GUI.Button(new Rect(rect.xMax - 126f, rect.y + 10f, 110f, 28f), ColdfallLocale.T("KAPAT [K]", "CLOSE [K]"), _stBtnPrimary))
            {
                _clothingOpen = false;
                return;
            }

            GUILayout.BeginArea(new Rect(rect.x + 18f, rect.y + 46f, rect.width - 36f, rect.height - 60f));
            _clothingScroll = GUILayout.BeginScrollView(_clothingScroll);
            foreach (GarmentSlot slot in Enum.GetValues(typeof(GarmentSlot)))
            {
                GUILayout.BeginHorizontal(_stCard);
                GUILayout.Label(slot.ToString(), _stHeader, GUILayout.Width(120f));
                if (session.Inventory.WornSlots.TryGetValue(slot, out var worn))
                {
                    GUILayout.Label(
                        ColdfallLocale.T(
                            $"{worn.Spec.DisplayName}  ·  Yalıtım {worn.EffectiveInsulation:F1}  ·  Islaklık {(int)(worn.Wetness * 100f)}%  ·  Durum {(int)(worn.Condition * 100f)}%",
                            $"{worn.Spec.DisplayName}  ·  Ins {worn.EffectiveInsulation:F1}  ·  Wet {(int)(worn.Wetness * 100f)}%  ·  Cond {(int)(worn.Condition * 100f)}%"),
                        _stBody);
                    if (GUILayout.Button(ColdfallLocale.T("Bilgi", "Info"), _stBtn, GUILayout.Width(52f), GUILayout.Height(24f))) _hoveredGarment = worn;
                    if (GUILayout.Button(ColdfallLocale.T("Çıkar", "Remove"), _stBtnDanger, GUILayout.Width(72f), GUILayout.Height(24f)))
                    {
                        session.Inventory.UnequipClothing(slot);
                        session.SyncInventoryGarmentsToPlayer(pullWetnessFromPlayer: false);
                    }
                }
                else
                {
                    GUILayout.Label(ColdfallLocale.T("(boş)", "(empty)"), _stSmall);
                }

                GUILayout.EndHorizontal();
                GUILayout.Space(3f);
            }

            // Let players equip unequipped clothing directly from the pack on this screen.
            var packItems = session.Inventory.FlattenAllItems();
            var wornSet = new HashSet<ItemInstance>(session.Inventory.WornSlots.Values);
            var anyWearable = false;
            for (var i = 0; i < packItems.Count; i++)
            {
                if (!packItems[i].Spec.IsClothing || wornSet.Contains(packItems[i])) continue;
                if (!anyWearable)
                {
                    anyWearable = true;
                    GUILayout.Space(10f);
                    GUILayout.Label(ColdfallLocale.T("ÇANTADAKİ KIYAFETLER", "CLOTHING IN PACK"), _stHeader);
                }

                var gi = packItems[i];
                GUILayout.BeginHorizontal(_stCard);
                GUILayout.Label($"{gi.Spec.DisplayName}  ·  {(int)(gi.Wetness * 100f)}% · {(int)(gi.Condition * 100f)}%", _stBody);
                if (GUILayout.Button(ColdfallLocale.T("Giy", "Wear"), _stBtnPrimary, GUILayout.Width(72f), GUILayout.Height(24f)))
                {
                    session.Inventory.EquipClothing(gi);
                    session.SyncInventoryGarmentsToPlayer(pullWetnessFromPlayer: false);
                    break;
                }
                GUILayout.EndHorizontal();
            }

            if (_hoveredGarment != null)
            {
                GUILayout.Space(8f);
                GUILayout.BeginVertical(_stCard);
                GUILayout.Label(ItemExamine.Inspect(_hoveredGarment).FormattedText, _stSmall);
                GUILayout.EndVertical();
            }

            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawPaperMap(ColdfallGameSession session)
        {
            var rect = new Rect(100f, 56f, Screen.width - 200f, Screen.height - 112f);
            DrawBorderedPanel(rect, _texPanel, _texBorder);
            GUI.Label(new Rect(rect.x + 18f, rect.y + 12f, 540f, 24f), ColdfallLocale.T("HALLOW VADİSİ TURİST HARİTASI (GPS YOK)", "HALLOW COUNTY TOURIST MAP (NO GPS DOT)"), _stHeader);
            if (GUI.Button(new Rect(rect.xMax - 126f, rect.y + 10f, 110f, 28f), ColdfallLocale.T("KAPAT [M]", "CLOSE [M]"), _stBtnPrimary))
            {
                _mapOpen = false;
                session.PaperMap.SetHeldOpen(false);
                return;
            }

            GUILayout.BeginArea(new Rect(rect.x + 18f, rect.y + 44f, rect.width - 36f, rect.height - 58f));
            var hasCompass = session.Inventory.CountById("magnetic_compass") > 0;
            GUILayout.Label(
                hasCompass
                    ? ColdfallLocale.T($"Pusula Yönü: {Mathf.RoundToInt(_player.transform.eulerAngles.y)}°", $"Compass Bearing: {Mathf.RoundToInt(_player.transform.eulerAngles.y)} deg")
                    : ColdfallLocale.T("Yön bulma: Baraj Kuzey · Gözetleme Kulesi Batı · Taş Ocağı Doğu · Dönme Dolap Doğu-Kasaba", "Orient by skyline landmarks: Dam North · Lookout West · Quarry East · Ferris Wheel East-Town"),
                _stSmall);
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            foreach (PaperMapGlyph g in Enum.GetValues(typeof(PaperMapGlyph)))
            {
                if (GUILayout.Button(_selectedMapGlyph == g ? $"[{g}]" : g.ToString(), _selectedMapGlyph == g ? _stBtnPrimary : _stBtn, GUILayout.Height(26f)))
                {
                    _selectedMapGlyph = g;
                }
            }

            if (GUILayout.Button(ColdfallLocale.T("Burayı İşaretle", "Mark Here"), _stBtnPrimary, GUILayout.Height(26f)))
            {
                var p = _player.transform.position;
                session.PaperMap.TryPlacePencilMarker(_selectedMapGlyph, new float2(p.x, p.z), new float3(p.x, p.y, p.z), session.Calendar.EffectiveWeather);
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(8f);

            var canvas = GUILayoutUtility.GetRect(rect.width - 40f, rect.height - 132f);
            DrawBorderedPanel(canvas, _texCard, _texBorder);
            DrawStylizedValleyMapBackdrop(canvas);
            for (var i = 0; i < ValleyTopologyAndLandmarks.Landmarks.Count; i++)
            {
                var lm = ValleyTopologyAndLandmarks.Landmarks[i];
                var uv = WorldToMapCanvas(new float2(lm.BasePosition.x, lm.BasePosition.z), canvas);
                GUI.Label(new Rect(uv.x - 55f, uv.y - 10f, 160f, 22f), $"• {lm.DisplayName}", _stSmall);
            }

            for (var i = 0; i < session.PaperMap.Markers.Count; i++)
            {
                var mk = session.PaperMap.Markers[i];
                var uv = WorldToMapCanvas(mk.WorldXZ, canvas);
                var mr = new Rect(uv.x - 32f, uv.y - 11f, 64f, 22f);
                DrawBorderedPanel(mr, _texAccent, _texBorder);
                GUI.Label(mr, mk.Glyph.ToString(), _stCenter);
            }

            GUILayout.EndArea();
        }

        private static Vector2 WorldToMapCanvas(float2 worldXZ, Rect canvas)
        {
            var nx = Mathf.InverseLerp(-750f, 750f, worldXZ.x);
            var nz = Mathf.InverseLerp(-750f, 750f, worldXZ.y);
            return new Vector2(canvas.x + 28f + nx * (canvas.width - 56f), canvas.y + (1f - nz) * (canvas.height - 28f));
        }

        private void DrawPauseMenu(ColdfallGameSession session)
        {
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _texOverlayDim);
            var a = session.Accessibility;
            var rect = new Rect(Screen.width * 0.5f - 310f, 44f, 620f, Screen.height - 88f);
            DrawBorderedPanel(rect, _texPanel, _texBorder);

            GUILayout.BeginArea(new Rect(rect.x + 22f, rect.y + 18f, rect.width - 44f, rect.height - 36f));
            GUILayout.BeginHorizontal();
            GUILayout.Label(ColdfallLocale.T("DURAKLATILDI", "PAUSED"), _stTitle);
            if (GUILayout.Button(ColdfallLocale.IsTR ? "EN / TR" : "TR / EN", _stBtn, GUILayout.Width(86f), GUILayout.Height(30f)))
            {
                ColdfallLocale.Toggle();
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ColdfallLocale.T("DEVAM ET", "RESUME"), _stBtnPrimary, GUILayout.Height(36f)))
            {
                _pauseMenuOpen = false;
                a.WriteToMeta(session.PlayerMeta);
                session.SaveSystem?.SavePlayerMeta(session.PlayerMeta);
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
                SetPaused(false);
            }

            if (GUILayout.Button(ColdfallLocale.T("KAYDET [F5]", "SAVE GAME [F5]"), _stBtn, GUILayout.Height(36f)))
            {
                session.SaveNow(ColdfallLocale.T("Oyun kaydedildi", "Game saved"));
            }

            if (GUILayout.Button(ColdfallLocale.T("KAYDET & ÇIK", "SAVE & QUIT"), _stBtnDanger, GUILayout.Height(36f)))
            {
                session.SaveCurrentRunOnQuit();
                Application.Quit();
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(6f);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button(ColdfallLocale.T("KONTROLLER & AMAÇ", "CONTROLS & GOAL"), _stBtn, GUILayout.Height(30f))) _controlsOpen = true;
            if (GUILayout.Button(ColdfallLocale.T("YENİ OYUN", "NEW RUN"), _stBtn, GUILayout.Height(30f))) { _pauseMenuOpen = false; _traitSelectOpen = true; }
            if (GUILayout.Button(ColdfallLocale.T("ANA MENÜ", "MAIN MENU"), _stBtn, GUILayout.Height(30f)))
            {
                session.SaveNow(ColdfallLocale.T("İlerleme kaydedildi", "Progress saved"));
                _pauseMenuOpen = false;
                CloseSubPanels(session);
                session.MainMenuShown = true;
                UiInputGate.OnMainMenu = true;
                SetPaused(true);
            }

            GUILayout.EndHorizontal();
            GUILayout.Space(12f);

            GUILayout.Label(ColdfallLocale.T("GÖRÜNTÜ & ERİŞİLEBİLİRLİK", "DISPLAY & ACCESSIBILITY"), _stHeader);
            _pauseScroll = GUILayout.BeginScrollView(_pauseScroll);
            _showMinimalHud = GUILayout.Toggle(_showMinimalHud, ColdfallLocale.T("  Kompakt can/durum barlarını ve hedef şeridini göster", "  Show compact vital bars & objective HUD"), _stToggle);
            a.VisualSoundIndicators = GUILayout.Toggle(a.VisualSoundIndicators, ColdfallLocale.T("  Görsel yönlü ses göstergeleri", "  Visual sound directional indicators"), _stToggle);
            a.NumericStatusReadout = GUILayout.Toggle(a.NumericStatusReadout, ColdfallLocale.T("  Tam sayısal durum okuma modu", "  Full numeric status readout mode"), _stToggle);
            a.SubtitlesForDiegeticAudio = GUILayout.Toggle(a.SubtitlesForDiegeticAudio, ColdfallLocale.T("  Çevresel sesler için altyazı", "  Subtitles for diegetic audio cues"), _stToggle);
            a.ColourblindSafeAccents = GUILayout.Toggle(a.ColourblindSafeAccents, ColdfallLocale.T("  Renk körlüğüne uygun vurgular", "  Colourblind-safe accents"), _stToggle);
            a.CameraShake = GUILayout.Toggle(a.CameraShake, ColdfallLocale.T("  Kamera sarsıntısı", "  Camera shake"), _stToggle);
            a.TimedActionAutoComplete = GUILayout.Toggle(a.TimedActionAutoComplete, ColdfallLocale.T("  Süreli eylemleri otomatik tamamla", "  Timed-action auto-complete"), _stToggle);
            a.MonoAudio = GUILayout.Toggle(a.MonoAudio, ColdfallLocale.T("  Mono ses", "  Mono audio"), _stToggle);

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label(ColdfallLocale.T($"Hareket bulanıklığı: {(a.MotionBlur == MotionBlurLevel.Off ? "Kapalı" : "Düşük")}", $"Motion blur: {a.MotionBlur}"), _stBody);
            if (GUILayout.Button(a.MotionBlur == MotionBlurLevel.Low ? ColdfallLocale.T("Kapat", "Set Off") : ColdfallLocale.T("Düşük Yap", "Set Low"), _stBtn, GUILayout.Width(100f), GUILayout.Height(24f)))
            {
                a.MotionBlur = a.MotionBlur == MotionBlurLevel.Low ? MotionBlurLevel.Off : MotionBlurLevel.Low;
            }
            GUILayout.EndHorizontal();

            GUILayout.BeginHorizontal();
            GUILayout.Label(ColdfallLocale.T($"Basılı tutma modu: {(a.HoldToPressMode == HoldInputMode.Hold ? "Basılı Tut" : "Aç/Kapa")}", $"Hold-to-press: {a.HoldToPressMode}"), _stBody);
            if (GUILayout.Button(a.HoldToPressMode == HoldInputMode.Hold ? ColdfallLocale.T("Aç/Kapa", "Toggle") : ColdfallLocale.T("Basılı Tut", "Hold"), _stBtn, GUILayout.Width(100f), GUILayout.Height(24f)))
            {
                a.HoldToPressMode = a.HoldToPressMode == HoldInputMode.Hold ? HoldInputMode.Toggle : HoldInputMode.Hold;
            }
            GUILayout.EndHorizontal();

            GUILayout.Label(ColdfallLocale.T($"Yazı boyutu: %{a.TextSizePercent}", $"Text size: {a.TextSizePercent}%"), _stBody);
            a.TextSizePercent = Mathf.RoundToInt(GUILayout.HorizontalSlider(a.TextSizePercent, 75f, 200f));
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawControlsAndGoalModal()
        {
            var rect = new Rect(Screen.width * 0.5f - 290f, Screen.height * 0.5f - 220f, 580f, 440f);
            DrawBorderedPanel(rect, _texPanel, _texAccent);
            GUILayout.BeginArea(new Rect(rect.x + 22f, rect.y + 18f, rect.width - 44f, rect.height - 36f));
            GUILayout.Label(ColdfallLocale.T("NASIL HAYATTA KALINIR — KONTROLLER & AMAÇ", "HOW TO SURVIVE — CONTROLS & GOAL"), _stHeader);
            GUILayout.Space(6f);
            GUILayout.Label(
                ColdfallLocale.T(
                    "• Amaç: Hallow Valley'de hayatta kal. Elektrik 6-8. günde kesilir, ağır kış 20. günde bastırır.\n" +
                    "• Tehditler: Soğuk, ıslaklık, açlık, susuzluk ve ses/görüntüyle avlanan zombiler. Isırılma: bölgede yalnızca 4 antifungal ampul var.\n" +
                    "• Dövüş: Sol tıkı basılı tutup bırakarak yakın dövüş saldırısı yap. Sağ tık zombiyi iter. [4] Pompalı seçiliyken Sol Tık ateş eder.",
                    "• Goal: Survive Hallow Valley. Autumn decays day by day — power fails around Day 6-8, deep Winter hits on Day 20.\n" +
                    "• Threats: Cold, wetness, starvation, dehydration, and zombies hunting by sight and sound. Avoid bites: only 4 antifungal vials exist.\n" +
                    "• Combat: Hold Left-Click to charge melee, release to swing. Right-Click shoves. With [4] Shotgun equipped, Left-Click fires."),
                _stBody);
            GUILayout.Space(10f);
            GUILayout.Label(ColdfallLocale.T("TUŞLAR", "KEYBINDINGS"), _stHeader);
            GUILayout.Label(
                ColdfallLocale.T(
                    "WASD / Shift / Ctrl  —  Hareket / Koş / Çömel\n" +
                    "Fare                 —  Bakış (menülerde otomatik serbest)\n" +
                    "1 / 2 / 3 / 4        —  Silah değiştir (Levye / Balta / Bıçak / Pompalı)\n" +
                    "Sol Tık / Sağ Tık    —  Saldırı (Pompalı ateş) / İtme\n" +
                    "E (bas / basılı tut) —  Kapı aç-kapa / Dolap ara / Etkileşim\n" +
                    "Tab veya I           —  Envanter ve Üretim\n" +
                    "K / M                —  Kıyafetler / Kâğıt Harita\n" +
                    "G                    —  Çantayı yere bırak\n" +
                    "F5 / Esc             —  Hızlı kayıt / Duraklat",
                    "WASD / Shift / Ctrl  —  Move / Sprint / Crouch\n" +
                    "Mouse                —  Look (auto-free in menus)\n" +
                    "1 / 2 / 3 / 4        —  Switch weapon (Crowbar / Hatchet / Knife / Shotgun)\n" +
                    "LMB / RMB            —  Attack (Fire Shotgun) / Shove\n" +
                    "E (tap / hold)       —  Open-Close door / Search cabinet / Interact\n" +
                    "Tab or I             —  Inventory & Crafting\n" +
                    "K / M                —  Clothing / Paper Map\n" +
                    "G                    —  Drop backpack\n" +
                    "F5 / Esc             —  Quick save / Pause"),
                _stSmall);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ColdfallLocale.T("GERİ", "BACK"), _stBtnPrimary, GUILayout.Height(34f)))
            {
                _controlsOpen = false;
            }
            GUILayout.EndArea();
        }

        private void DrawFiveTraitSelectorModal(ColdfallGameSession session)
        {
            var rect = new Rect(Screen.width * 0.5f - 250f, Screen.height * 0.5f - 180f, 500f, 360f);
            DrawBorderedPanel(rect, _texPanel, _texAccent);
            GUILayout.BeginArea(new Rect(rect.x + 22f, rect.y + 18f, rect.width - 44f, rect.height - 36f));
            GUILayout.Label(ColdfallLocale.T("GEÇMİŞİNİ SEÇ", "CHOOSE YOUR BACKGROUND"), _stHeader);
            GUILayout.Space(8f);

            if (GUILayout.Button(ColdfallLocale.TraitName(StartingTrait.NothingInParticular), _stBtn, GUILayout.Height(38f))) StartTrait(session, StartingTrait.NothingInParticular);
            GUILayout.Space(4f);
            if (GUILayout.Button(ColdfallLocale.TraitName(StartingTrait.Carpenter), _stBtn, GUILayout.Height(38f))) StartTrait(session, StartingTrait.Carpenter);
            GUILayout.Space(4f);
            if (GUILayout.Button(ColdfallLocale.TraitName(StartingTrait.Nurse), _stBtn, GUILayout.Height(38f))) StartTrait(session, StartingTrait.Nurse);
            GUILayout.Space(4f);
            if (GUILayout.Button(ColdfallLocale.TraitName(StartingTrait.LineCook), _stBtn, GUILayout.Height(38f))) StartTrait(session, StartingTrait.LineCook);
            GUILayout.Space(4f);
            if (GUILayout.Button(ColdfallLocale.TraitName(StartingTrait.Hunter), _stBtn, GUILayout.Height(38f))) StartTrait(session, StartingTrait.Hunter);
            GUILayout.Space(10f);
            if (GUILayout.Button(ColdfallLocale.T("İPTAL", "CANCEL"), _stBtnDanger, GUILayout.Height(30f))) _traitSelectOpen = false;

            GUILayout.EndArea();
        }

        private void StartTrait(ColdfallGameSession session, StartingTrait trait)
        {
            _traitSelectOpen = false;
            _pauseMenuOpen = false;
            CloseSubPanels(session);
            session.StartNewRun(trait);
        }

        private void DrawUnmissableBiteNotification()
        {
            var rect = new Rect(Screen.width * 0.5f - 250f, 80f, 500f, 165f);
            DrawBorderedPanel(rect, _texPanel, _texDanger);
            GUILayout.BeginArea(new Rect(rect.x + 18f, rect.y + 14f, rect.width - 36f, rect.height - 28f));
            GUILayout.Label(ColdfallLocale.T("DERİ YIRTILDI — ISIRILDIN", "THE SKIN IS BROKEN — YOU HAVE BEEN BITTEN"), _stHeader);
            GUILayout.Space(6f);
            GUILayout.Label(
                ColdfallLocale.T(
                    "Sistemik mantar enfeksiyonu kesin. İlk antifungal ampul 24 saat içinde, ardından 24'er saat arayla 2 doz daha kapalı mekânda dinlenerek yapılmalı.",
                    "Systemic fungal infection is certain. First injectable antifungal dose must be taken within 24 hours, followed by two doses 24 h apart while resting indoors."),
                _stBody);
            GUILayout.Space(10f);
            if (GUILayout.Button(ColdfallLocale.T("ANLADIM", "ACKNOWLEDGE"), _stBtnDanger, GUILayout.Height(32f)))
            {
                _biteModalDismissed = true;
                _player.Bite.AcknowledgeBiteNotification();
            }

            GUILayout.EndArea();
        }

        private void DrawVisualSoundDirectionalRing(IReadOnlyList<VisualSoundIndicatorPulse> pulses, Color warmColor, Color dangerColor)
        {
            if (pulses == null || pulses.Count == 0) return;
            var cx = Screen.width * 0.5f;
            var cy = Screen.height * 0.5f;
            var radius = Mathf.Min(Screen.width, Screen.height) * 0.24f;
            for (var i = 0; i < pulses.Count; i++)
            {
                var p = pulses[i];
                var rad = p.AzimuthDegrees * Mathf.Deg2Rad;
                var px = cx + Mathf.Sin(rad) * radius;
                var py = cy - Mathf.Cos(rad) * radius;
                var sz = Mathf.Lerp(12f, 24f, p.Intensity01);
                var prev = GUI.color;
                GUI.color = p.IsThreat ? dangerColor : warmColor;
                var tag = p.ElevationBand == VerticalElevationBand.Above ? "^" : p.ElevationBand == VerticalElevationBand.Below ? "v" : "•";
                GUI.Box(new Rect(px - sz * 0.5f, py - sz * 0.5f, sz, sz), tag, _stCenter);
                GUI.color = prev;
            }
        }

        private void DrawForensicRunSummaryModal(ColdfallGameSession session)
        {
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _texOverlayDim);
            var rect = new Rect(Screen.width * 0.5f - 260f, Screen.height * 0.5f - 180f, 520f, 360f);
            DrawBorderedPanel(rect, _texPanel, _texDanger);
            GUILayout.BeginArea(new Rect(rect.x + 22f, rect.y + 18f, rect.width - 44f, rect.height - 36f));
            GUILayout.Label(ColdfallLocale.T("ÖLDÜN — KAYIT SİLİNDİ", "YOU ARE DEAD — SAVE DELETED"), _stTitle);
            GUILayout.Space(8f);
            if (session.LastDeathSummary != null)
            {
                var s = session.LastDeathSummary;
                var foods = s.LastThreeFoodsEaten.Count == 0 ? ColdfallLocale.T("hiçbir şey", "nothing") : string.Join(", ", s.LastThreeFoodsEaten);
                var deathTxt = ColdfallLocale.T(
                    $"Hayatta kalınan gün: {s.DaysSurvived}\n" +
                    $"Kat edilen mesafe: {(s.DistanceTravelledMetres / 1000f):F2} km\n" +
                    $"Öldürülen zombi: {s.ZombiesKilled}\n" +
                    $"En düşük vücut ısısı: {s.LowestCoreCelsius:F1} °C\n" +
                    $"Islak geçirilen süre: {s.HoursSpentWet:F1} sa\n" +
                    $"Ölüm nedeni: {s.CauseOfDeath}\n" +
                    $"Son yenilen: {foods}",
                    s.FormatForensicSummary());
                GUILayout.Label(deathTxt, _stBody);
            }

            GUILayout.FlexibleSpace();
            if (GUILayout.Button(ColdfallLocale.T("YENİ OYUN BAŞLAT", "START NEW RUN"), _stBtnPrimary, GUILayout.Height(38f)))
            {
                _traitSelectOpen = true;
            }

            GUILayout.EndArea();
        }

        private void DropPlayerPack(ColdfallGameSession session)
        {
            var dropped = session.Inventory.DropPack();
            if (dropped != null && _player != null)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "DroppedBackpack";
                go.transform.position = _player.transform.position + _player.transform.forward * 0.9f + Vector3.up * 0.2f;
                go.transform.localScale = new Vector3(0.45f, 0.35f, 0.30f);
                var wc = go.AddComponent<WorldContainerComponent>();
                wc.BindRuntimeContainer(dropped);
                session.SyncInventoryGarmentsToPlayer(pullWetnessFromPlayer: false);
                session.ShowToast(ColdfallLocale.T("Çanta yere bırakıldı", "Pack dropped"));
            }
            else
            {
                session.ShowToast(ColdfallLocale.T("Bırakılacak sırt çantası yok", "No backpack to drop"));
            }
        }

        private void DrawStylizedValleyMapBackdrop(Rect canvas)
        {
            var prev = GUI.color;

            // Subtle topographic grid lines
            GUI.color = new Color(0.32f, 0.38f, 0.44f, 0.25f);
            for (var i = 1; i < 6; i++)
            {
                var gx = canvas.x + canvas.width * (i / 6f);
                var gy = canvas.y + canvas.height * (i / 6f);
                GUI.DrawTexture(new Rect(gx, canvas.y + 4f, 1f, canvas.height - 8f), _texWhite);
                GUI.DrawTexture(new Rect(canvas.x + 4f, gy, canvas.width - 8f, 1f), _texWhite);
            }

            // Reservoir behind Hallow Dam (north)
            var damUV = WorldToMapCanvas(new float2(0f, 520f), canvas);
            GUI.color = new Color(0.22f, 0.38f, 0.50f, 0.55f);
            GUI.DrawTexture(new Rect(damUV.x - 95f, canvas.y + 6f, 190f, Mathf.Max(26f, damUV.y - canvas.y)), _texWhite);

            // State Highway (N-S)
            var roadN = WorldToMapCanvas(new float2(0f, 560f), canvas);
            var roadS = WorldToMapCanvas(new float2(0f, -680f), canvas);
            GUI.color = new Color(0.62f, 0.56f, 0.44f, 0.65f);
            GUI.DrawTexture(new Rect(roadN.x - 2f, roadN.y, 4f, Mathf.Max(10f, roadS.y - roadN.y)), _texWhite);

            // Cross Street & Mill Row (E-W town avenues)
            var crossW = WorldToMapCanvas(new float2(-360f, -20f), canvas);
            var crossE = WorldToMapCanvas(new float2(360f, -20f), canvas);
            GUI.DrawTexture(new Rect(crossW.x, crossW.y - 2f, Mathf.Max(10f, crossE.x - crossW.x), 3f), _texWhite);

            var millW = WorldToMapCanvas(new float2(-240f, -185f), canvas);
            var millE = WorldToMapCanvas(new float2(240f, -185f), canvas);
            GUI.DrawTexture(new Rect(millW.x, millW.y - 1.5f, Mathf.Max(10f, millE.x - millW.x), 2.5f), _texWhite);

            // Cardinal compass markers inside map
            GUI.color = new Color(0.88f, 0.58f, 0.24f, 0.85f);
            GUI.Label(new Rect(canvas.x + canvas.width * 0.5f - 12f, canvas.y + 6f, 24f, 18f), "K/N", _stCenter);
            GUI.Label(new Rect(canvas.x + canvas.width * 0.5f - 12f, canvas.yMax - 22f, 24f, 18f), "G/S", _stCenter);
            GUI.Label(new Rect(canvas.x + 8f, canvas.y + canvas.height * 0.5f - 9f, 28f, 18f), "B/W", _stCenter);
            GUI.Label(new Rect(canvas.xMax - 36f, canvas.y + canvas.height * 0.5f - 9f, 28f, 18f), "D/E", _stCenter);

            GUI.color = prev;
        }

        private void DrawBorderedPanel(Rect r, Texture2D fill, Texture2D border)
        {
            GUI.DrawTexture(r, border);
            GUI.DrawTexture(new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), fill);
        }

        private void BuildThemeTextures()
        {
            _texBgDark = MakeTex(new Color(0.075f, 0.090f, 0.112f, 0.84f));
            _texPanel = MakeTex(new Color(0.095f, 0.114f, 0.142f, 0.94f));
            _texCard = MakeTex(new Color(0.135f, 0.160f, 0.196f, 0.92f));
            _texBorder = MakeTex(new Color(0.28f, 0.34f, 0.41f, 0.90f));
            _texBtn = MakeTex(new Color(0.16f, 0.19f, 0.235f, 0.96f));
            _texBtnHover = MakeTex(new Color(0.24f, 0.29f, 0.36f, 1.0f));
            _texAccent = MakeTex(new Color(0.878f, 0.541f, 0.180f, 0.95f));
            _texAccentHover = MakeTex(new Color(0.95f, 0.63f, 0.26f, 1.0f));
            _texDanger = MakeTex(new Color(0.56f, 0.20f, 0.17f, 0.95f));
            _texDangerHover = MakeTex(new Color(0.72f, 0.25f, 0.21f, 1.0f));
            _texWhite = MakeTex(Color.white);
            _texOverlayDim = MakeTex(new Color(0.05f, 0.06f, 0.08f, 0.62f));
        }

        private void EnsureStyles(float fontScale)
        {
            if (_stTitle != null && Mathf.Approximately(_lastFontScale, fontScale))
            {
                return;
            }

            _lastFontScale = fontScale;
            var light = new Color(0.88f, 0.90f, 0.92f, 1f);
            var muted = new Color(0.68f, 0.72f, 0.76f, 1f);
            var amber = new Color(0.90f, 0.58f, 0.24f, 1f);
            var darkText = new Color(0.08f, 0.09f, 0.11f, 1f);

            _stTitle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(42f * fontScale), fontStyle = FontStyle.Bold, normal = { textColor = light } };
            _stSubtitle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(13f * fontScale), fontStyle = FontStyle.Bold, normal = { textColor = amber } };
            _stHeader = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(14f * fontScale), fontStyle = FontStyle.Bold, normal = { textColor = amber } };
            _stBody = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(13f * fontScale), wordWrap = true, normal = { textColor = light } };
            _stSmall = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(11f * fontScale), wordWrap = true, normal = { textColor = muted } };
            _stCenter = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(12f * fontScale), alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, normal = { textColor = light } };

            _stCard = new GUIStyle(GUI.skin.box) { normal = { background = _texCard }, padding = new RectOffset(8, 8, 5, 5), margin = new RectOffset(0, 0, 2, 2) };

            _stBtn = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(12f * fontScale),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 4, 4),
                normal = { background = _texBtn, textColor = light },
                hover = { background = _texBtnHover, textColor = Color.white },
                active = { background = _texAccent, textColor = darkText },
            };

            _stBtnPrimary = new GUIStyle(_stBtn)
            {
                normal = { background = _texAccent, textColor = darkText },
                hover = { background = _texAccentHover, textColor = darkText },
                active = { background = _texWhite, textColor = darkText },
            };

            _stBtnDanger = new GUIStyle(_stBtn)
            {
                normal = { background = _texDanger, textColor = light },
                hover = { background = _texDangerHover, textColor = Color.white },
            };

            _stToggle = new GUIStyle(GUI.skin.toggle)
            {
                fontSize = Mathf.RoundToInt(13f * fontScale),
                normal = { textColor = light },
                onNormal = { textColor = amber },
                hover = { textColor = Color.white },
                onHover = { textColor = amber },
            };
        }

        private static Texture2D MakeTex(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, mipChain: false) { hideFlags = HideFlags.DontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private static void DestroyTex(ref Texture2D t)
        {
            if (t != null)
            {
                Destroy(t);
                t = null;
            }
        }
    }
}
