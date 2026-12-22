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
    /// Complete no-HUD-default diegetic &amp; accessibility UI presenter (docs/08-audio-and-ui.md,
    /// 8.5-8.7 and docs/02-core-loop.md, 2.6-2.7):
    /// <list type="bullet">
    /// <item>Default screen has ZERO bars, gauges, icons, minimap, or compass — only a single-line &lt;= 2.5 m interaction prompt and a world-space timed-action progress bar.</item>
    /// <item>Deliberate exception #1: Unmissable Bite Notification modal held on screen until dismissed.</item>
    /// <item>Deliberate exception #2: Opt-in Accessibility overlays (Visual Sound Directional Ring, Numeric Status Readout HUD, Diegetic Subtitles, Colourblind-Safe Accents, Text Scale 75-200%, and all 10 options in the Esc Pause Menu).</item>
    /// <item>Non-pausing two-panel Weight Inventory &amp; Container screen (<c>Tab</c> / <c>I</c>), instant Drop Pack (<c>G</c>), Item Examine (<c>X</c>), 4-slot Quick Bar, contextual Fire Radial / Workbench / Portal / Dam Generator crafting, and read-only Known-Recipes Notebook.</item>
    /// <item>9-slot Clothing Spreadsheet (<c>K</c>) with exact hover numbers.</item>
    /// <item>Two-handed Paper Map (<c>M</c>) with zero player position dot and 5 pencil glyphs.</item>
    /// <item>5-Trait New Run selector and flat, forensic, unscored Permadeath Run Summary with instant Second Run trigger.</item>
    /// </list>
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

        private bool _inventoryOpen;
        private bool _clothingOpen;
        private bool _mapOpen;
        private bool _pauseMenuOpen;
        private bool _traitSelectOpen;
        private bool _notebookOpen;
        private bool _overloadConfirmPending;
        private bool _biteModalDismissed;

        private ItemInstance _examinedItem;
        private ItemInstance _hoveredGarment;
        private PaperMapGlyph _selectedMapGlyph = PaperMapGlyph.Shelter;
        private Vector2 _invLeftScroll;
        private Vector2 _invRightScroll;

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

            ScanLookTarget(session);
            HandleKeyboardShortcuts(session);

            // Reset bite modal acknowledgement whenever a new unacknowledged bite arrives.
            if (_player.Bite.HasUnacknowledgedBiteNotification)
            {
                _biteModalDismissed = false;
            }
        }

        private void ScanLookTarget(ColdfallGameSession session)
        {
            _focusedContainer = null;
            _focusedFire = null;
            _focusedPortal = null;
            _focusedGenerator = null;

            var cam = Camera.main;
            if (cam == null)
            {
                return;
            }

            if (Physics.Raycast(cam.transform.position, cam.transform.forward, out var hit, InteractRayDistanceMetres))
            {
                _focusedContainer = hit.collider.GetComponentInParent<WorldContainerComponent>();
                _focusedFire = hit.collider.GetComponentInParent<FireComponent>();
                _focusedPortal = hit.collider.GetComponentInParent<ThermalPortalComponent>();
                _focusedGenerator = hit.collider.GetComponentInParent<DamGeneratorComponent>();
            }

            // Step timed container search if in progress.
            if (_focusedContainer != null && _focusedContainer.Container != null && _focusedContainer.Container.IsSearchInProgress)
            {
                var kb = Keyboard.current;
                var holdingE = kb != null && kb.eKey.isPressed;
                var autoComplete = session.Accessibility.TimedActionAutoComplete;

                if (!holdingE && !autoComplete)
                {
                    _focusedContainer.Container.InterruptSearch();
                }
                else
                {
                    var finished = _focusedContainer.Container.StepSearch(
                        Time.deltaTime,
                        interruptedByInputOrThreat: false,
                        NoiseWorld.Current != null ? NoiseWorld.Current.Buffer : null,
                        SimClockHost.Current != null ? SimClockHost.Current.ElapsedGameSeconds : 0d);
                    if (finished)
                    {
                        _openedContainer = _focusedContainer;
                        _inventoryOpen = true;
                    }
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

            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (_inventoryOpen || _clothingOpen || _mapOpen || _notebookOpen)
                {
                    _inventoryOpen = false;
                    _clothingOpen = false;
                    _mapOpen = false;
                    _notebookOpen = false;
                    session.PaperMap.SetHeldOpen(false);
                }
                else
                {
                    _pauseMenuOpen = !_pauseMenuOpen;
                    if (SimClockHost.Current != null)
                    {
                        SimClockHost.Current.IsPaused = _pauseMenuOpen;
                    }
                }
            }

            if (session.IsCharacterDead || _pauseMenuOpen)
            {
                return;
            }

            // Inventory (Tab or I) — explicitly DOES NOT pause the game (docs/08, 8.6)!
            if (kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame)
            {
                _inventoryOpen = !_inventoryOpen;
                if (!_inventoryOpen)
                {
                    _openedContainer = null;
                    _examinedItem = null;
                }
            }

            // 9-Slot Clothing Spreadsheet (K)
            if (kb.kKey.wasPressedThisFrame)
            {
                _clothingOpen = !_clothingOpen;
            }

            // Two-handed physical Paper Map (M)
            if (kb.mKey.wasPressedThisFrame && session.Inventory.CountById("tourist_map") > 0)
            {
                _mapOpen = !_mapOpen;
                session.PaperMap.SetHeldOpen(_mapOpen);
            }

            // Single-input instant Drop Pack recovery from overload (G) — M3 exit criterion 2!
            if (kb.gKey.wasPressedThisFrame)
            {
                session.Inventory.DropPack();
                session.SyncInventoryGarmentsToPlayer();
            }

            // Contextual Interact (E) within 2.5 m
            if (kb.eKey.wasPressedThisFrame)
            {
                if (_focusedContainer != null && _focusedContainer.Container != null)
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
                else if (_focusedFire != null)
                {
                    _inventoryOpen = true;
                }
                else if (_focusedGenerator != null)
                {
                    _inventoryOpen = true;
                }
            }
        }

        private void OnGUI()
        {
            var session = ColdfallGameSession.Current;
            if (session == null || _player == null)
            {
                return;
            }

            var access = session.Accessibility;
            access.GetAccentPaletteRgb(out var warmRgb, out var dangerRgb, out var sporeRgb);
            var warmColor = new Color(warmRgb.x, warmRgb.y, warmRgb.z, 1f);
            var dangerColor = new Color(dangerRgb.x, dangerRgb.y, dangerRgb.z, 1f);

            var fontScale = access.TextScaleMultiplier;
            var bodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(14f * fontScale),
                wordWrap = true,
            };
            var headerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(18f * fontScale),
                fontStyle = FontStyle.Bold,
            };
            var btnStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(13f * fontScale),
            };

            // 1. Permadeath Forensic Run Summary (docs/02, 2.7 & M5 criterion 5 instant second run).
            if (session.IsCharacterDead)
            {
                DrawForensicRunSummaryModal(session, headerStyle, bodyStyle, btnStyle);
                return;
            }

            // 2. Deliberate Exception #1: Unmissable Bite Notification held until dismissed (docs/08, 8.5).
            if (_player.Bite.IsInfected && !_biteModalDismissed)
            {
                DrawUnmissableBiteNotification(dangerColor, headerStyle, bodyStyle, btnStyle);
            }

            // 3. Deliberate Exception #2: Opt-in Accessibility Overlays (docs/08, 8.7).
            if (access.NumericStatusReadout)
            {
                var hudText = access.FormatOptionalNumericHud(_player.Core, _player.Needs, _player.Stamina);
                GUI.Box(new Rect(16f, 16f, 620f * fontScale, 34f * fontScale), hudText, btnStyle);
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
                    var w = 520f * fontScale;
                    GUI.Box(new Rect((Screen.width - w) * 0.5f, Screen.height - 110f, w, 34f * fontScale), $"[{sub}]", btnStyle);
                }
            }

            // 4. Single-line <= 2.5 m contextual prompt & world-projected timed action bar (docs/08, 8.5-8.6).
            DrawContextualPromptAndWorldActionRing(bodyStyle);

            // 5. Diegetic & spreadsheet overlays:
            if (_inventoryOpen)
            {
                DrawTwoPanelInventoryAndContextCrafting(session, headerStyle, bodyStyle, btnStyle);
            }

            if (_clothingOpen)
            {
                DrawNineSlotClothingSpreadsheet(session, headerStyle, bodyStyle, btnStyle);
            }

            if (_mapOpen)
            {
                DrawTwoHandedPaperMap(session, headerStyle, bodyStyle, btnStyle);
            }

            if (_pauseMenuOpen)
            {
                DrawPauseAndTenOptionAccessibilityMenu(session, headerStyle, bodyStyle, btnStyle);
            }

            if (_traitSelectOpen)
            {
                DrawFiveTraitSelectorModal(session, headerStyle, btnStyle);
            }
        }

        private void DrawContextualPromptAndWorldActionRing(GUIStyle style)
        {
            string prompt = null;
            if (_focusedContainer != null && _focusedContainer.Container != null)
            {
                var c = _focusedContainer.Container;
                prompt = c.IsSearched
                    ? $"[E] Open {c.DisplayName}"
                    : $"[Hold E] Search {c.DisplayName} (5 m rummage)";

                if (c.IsSearchInProgress && Camera.main != null)
                {
                    var screenPt = Camera.main.WorldToScreenPoint(_focusedContainer.transform.position + Vector3.up * 0.5f);
                    if (screenPt.z > 0f)
                    {
                        var pct = Mathf.Clamp01(c.ActiveSearchElapsedSeconds / Mathf.Max(0.1f, c.SearchDurationSeconds));
                        var rx = screenPt.x - 60f;
                        var ry = Screen.height - screenPt.y - 12f;
                        GUI.Box(new Rect(rx, ry, 120f, 18f), string.Empty);
                        GUI.Box(new Rect(rx + 2f, ry + 2f, 116f * pct, 14f), $"Searching {(int)(pct * 100f)}%");
                    }
                }
            }
            else if (_focusedFire != null)
            {
                prompt = _focusedFire.IsLit ? "[E] Fire Actions (Cook / Boil / Add Fuel)" : "[E] Light Stove / Fireplace";
            }
            else if (_focusedGenerator != null && _focusedGenerator.Simulation != null)
            {
                prompt = _focusedGenerator.Simulation.IsRestored
                    ? "[E] Dam Auxiliary Diesel Generator (40 m noise)"
                    : "[E] Inspect Broken Dam Generator (Needs Quarry Governor + Wrench + Diesel)";
            }

            if (!string.IsNullOrEmpty(prompt))
            {
                var centered = new GUIStyle(style) { alignment = TextAnchor.MiddleCenter };
                GUI.Label(new Rect(Screen.width * 0.5f - 260f, Screen.height - 56f, 520f, 32f), prompt, centered);
            }
        }

        private void DrawUnmissableBiteNotification(Color danger, GUIStyle header, GUIStyle body, GUIStyle btn)
        {
            var rect = new Rect(Screen.width * 0.5f - 240f, 80f, 480f, 155f);
            var prev = GUI.backgroundColor;
            GUI.backgroundColor = danger;
            GUI.Box(rect, string.Empty);
            GUI.backgroundColor = prev;

            GUILayout.BeginArea(new Rect(rect.x + 16f, rect.y + 12f, rect.width - 32f, rect.height - 24f));
            GUILayout.Label("THE SKIN IS BROKEN — YOU HAVE BEEN BITTEN", header);
            GUILayout.Label(
                "Systemic fungal infection is certain. First injectable antifungal dose must be taken within 24 hours, followed by two doses 24 h apart while resting indoors.",
                body);
            if (GUILayout.Button("Acknowledge", btn))
            {
                _biteModalDismissed = true;
                _player.Bite.AcknowledgeBiteNotification();
            }

            GUILayout.EndArea();
        }

        private void DrawVisualSoundDirectionalRing(
            IReadOnlyList<VisualSoundIndicatorPulse> pulses,
            Color warmColor,
            Color dangerColor)
        {
            if (pulses == null || pulses.Count == 0)
            {
                return;
            }

            var cx = Screen.width * 0.5f;
            var cy = Screen.height * 0.5f;
            var radius = Mathf.Min(Screen.width, Screen.height) * 0.24f;

            for (var i = 0; i < pulses.Count; i++)
            {
                var p = pulses[i];
                var rad = p.AzimuthDegrees * Mathf.Deg2Rad;
                var px = cx + Mathf.Sin(rad) * radius;
                var py = cy - Mathf.Cos(rad) * radius;
                var sz = Mathf.Lerp(12f, 26f, p.Intensity01);

                var prev = GUI.color;
                GUI.color = p.IsThreat ? dangerColor : warmColor;
                var elevTag = p.ElevationBand == VerticalElevationBand.Above ? "^"
                    : p.ElevationBand == VerticalElevationBand.Below ? "v" : "o";
                GUI.Box(new Rect(px - sz * 0.5f, py - sz * 0.5f, sz, sz), elevTag);
                GUI.color = prev;
            }
        }

        private void DrawTwoPanelInventoryAndContextCrafting(
            ColdfallGameSession session,
            GUIStyle header,
            GUIStyle body,
            GUIStyle btn)
        {
            var inv = session.Inventory;
            var invCulture = CultureInfo.InvariantCulture;
            var panelRect = new Rect(40f, 60f, Screen.width - 80f, Screen.height - 130f);
            GUI.Box(panelRect, string.Empty);

            GUILayout.BeginArea(new Rect(panelRect.x + 14f, panelRect.y + 12f, panelRect.width - 28f, panelRect.height - 24f));
            GUILayout.BeginHorizontal();

            // LEFT PANEL: SELF (Weight bar + Encumbrance + Drop Pack + Items + Contextual Actions)
            GUILayout.BeginVertical(GUILayout.Width(panelRect.width * 0.50f));
            var enc = inv.Encumbrance;
            GUILayout.Label(
                $"SELF — {inv.TotalWeightKg.ToString("F2", invCulture)} / {inv.CapacityKg.ToString("F1", invCulture)} kg ({enc.Band})",
                header);

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Drop Pack [G]", btn))
            {
                inv.DropPack();
                session.SyncInventoryGarmentsToPlayer();
            }

            if (inv.CountById("known_recipes_notebook") > 0
                && GUILayout.Button(_notebookOpen ? "Hide Recipes Reference" : "Read Known-Recipes Notebook", btn))
            {
                _notebookOpen = !_notebookOpen;
            }

            GUILayout.EndHorizontal();

            _invLeftScroll = GUILayout.BeginScrollView(_invLeftScroll, GUILayout.Height(panelRect.height * 0.48f));
            var allItems = inv.FlattenAllItems();
            for (var i = 0; i < allItems.Count; i++)
            {
                var item = allItems[i];
                GUILayout.BeginHorizontal();
                var countSuffix = item.StackCount > 1 ? $" x{item.StackCount}" : string.Empty;
                GUILayout.Label($"{item.Spec.DisplayName}{countSuffix} ({item.TotalWeightKg:F2} kg)", body);

                if (GUILayout.Button("Examine", btn, GUILayout.Width(76f)))
                {
                    _examinedItem = item;
                }

                if (item.Spec.IsClothing && GUILayout.Button("Wear", btn, GUILayout.Width(56f)))
                {
                    inv.EquipClothing(item);
                    session.SyncInventoryGarmentsToPlayer();
                }
                else if ((item.Spec.Category == ItemCategory.Food || item.Spec.Category == ItemCategory.Drink || item.Spec.Category == ItemCategory.Medical || item.Spec.HasTag(ItemTags.Manual) || item.Spec.HasTag(ItemTags.RecipePrint))
                         && GUILayout.Button("Use", btn, GUILayout.Width(52f)))
                {
                    session.ConsumeInventoryItem(item);
                }

                if (_openedContainer != null && _openedContainer.Container != null
                    && GUILayout.Button("Cache ->", btn, GUILayout.Width(74f)))
                {
                    if (_openedContainer.Container.TryDeposit(item))
                    {
                        inv.RemoveInstanceAnywhere(item);
                        session.SyncInventoryGarmentsToPlayer();
                    }
                }

                GUILayout.EndHorizontal();
            }

            GUILayout.EndScrollView();

            // Examine readout (No hidden stats, docs/06, 6.1) or Reference-only Notebook:
            if (_notebookOpen)
            {
                GUILayout.Label(session.Crafting.ReadKnownRecipesNotebook(), body);
            }
            else if (_examinedItem != null)
            {
                GUILayout.Label(ItemExamine.Inspect(_examinedItem).FormattedText, body);
            }

            // Context-only crafting (InHand / Fire Radial / Portal / Dam Generator — NO global browser):
            var activeCtx = _focusedFire != null && _focusedFire.IsLit ? InteractionContext.AtFire
                : _focusedPortal != null ? InteractionContext.AtPortal
                : _focusedGenerator != null ? InteractionContext.AtDamGenerator
                : InteractionContext.InHand;
            var stationTags = activeCtx == InteractionContext.AtFire ? new[] { ItemTags.HeatSource } : null;
            var contextRecipes = session.Crafting.GetAvailableInContext(activeCtx, inv, stationTags);
            if (contextRecipes.Count > 0)
            {
                GUILayout.Label($"Contextual Actions ({activeCtx}):", header);
                for (var r = 0; r < Mathf.Min(5, contextRecipes.Count); r++)
                {
                    var rec = contextRecipes[r];
                    if (GUILayout.Button(rec.DisplayName, btn))
                    {
                        var nb = NoiseWorld.Current != null ? NoiseWorld.Current.Buffer : null;
                        session.Crafting.TryExecute(rec, activeCtx, inv, session.Proficiencies, stationTags, nb);
                        if (rec.Id == "restore_dam_generator" && _focusedGenerator != null && _focusedGenerator.Simulation != null)
                        {
                            _focusedGenerator.Simulation.TryRestoreFuelAndStart(true, true, 10f, nb);
                        }
                    }
                }
            }

            GUILayout.EndVertical();

            // RIGHT PANEL: CONTAINER / FIRE / GENERATOR
            GUILayout.BeginVertical(GUILayout.Width(panelRect.width * 0.45f));
            if (_openedContainer != null && _openedContainer.Container != null)
            {
                var c = _openedContainer.Container;
                GUILayout.Label($"{c.DisplayName.ToUpperInvariant()} ({c.TotalWeightKg:F1} / {c.CapacityKg:F0} kg)", header);

                if (c.Items.Count > 0)
                {
                    var wouldOverload = inv.TotalWeightKg + c.TotalWeightKg > inv.CapacityKg;
                    var moveAllLabel = _overloadConfirmPending ? "Confirm Overload Move All!" : "Move Everything";
                    if (GUILayout.Button(moveAllLabel, btn))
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

                _invRightScroll = GUILayout.BeginScrollView(_invRightScroll);
                for (var i = 0; i < c.Items.Count; i++)
                {
                    var ci = c.Items[i];
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("<- Take", btn, GUILayout.Width(72f)))
                    {
                        c.TryTake(ci, inv, count: 1, allowOverload: true);
                        break;
                    }

                    GUILayout.Label($"{ci.Spec.DisplayName} x{ci.StackCount} ({ci.TotalWeightKg:F2} kg)", body);
                    GUILayout.EndHorizontal();
                }

                GUILayout.EndScrollView();
            }
            else if (_focusedFire != null && _focusedFire.Fire != null)
            {
                GUILayout.Label("FIRE RADIAL", header);
                if (!_focusedFire.IsLit && inv.HasItemWithTag(ItemTags.HeatSource))
                {
                    if (GUILayout.Button("Light Fire", btn))
                    {
                        _focusedFire.Fire.Light();
                    }
                }

                if (inv.CountById("dry_firewood") > 0 && GUILayout.Button("Add Dry Firewood (+1.0 kg)", btn))
                {
                    if (inv.ConsumeById("dry_firewood", 1))
                    {
                        _focusedFire.Fire.AddFuel(1.0f);
                    }
                }

                if (_focusedFire.IsLit && GUILayout.Button("Extinguish", btn))
                {
                    _focusedFire.Fire.Extinguish();
                }
            }
            else
            {
                GUILayout.Label("GROUND / NEARBY", header);
                GUILayout.Label("Look at a cabinet, chest freezer, fire, or generator within 2.5 m and press [E].", body);
            }

            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawNineSlotClothingSpreadsheet(
            ColdfallGameSession session,
            GUIStyle header,
            GUIStyle body,
            GUIStyle btn)
        {
            var rect = new Rect(90f, 70f, Screen.width - 180f, Screen.height - 150f);
            GUI.Box(rect, string.Empty);
            GUILayout.BeginArea(new Rect(rect.x + 16f, rect.y + 12f, rect.width - 32f, rect.height - 24f));
            GUILayout.Label("CLOTHING LAYERS (9 SLOTS — HOVER OR SELECT FOR EXACT NUMBERS)", header);

            foreach (GarmentSlot slot in Enum.GetValues(typeof(GarmentSlot)))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(slot.ToString().PadRight(12), body, GUILayout.Width(115f));
                if (session.Inventory.WornSlots.TryGetValue(slot, out var worn))
                {
                    GUILayout.Label(
                        $"{worn.Spec.DisplayName} | Ins {worn.EffectiveInsulation:F2}/{worn.EffectiveMaxInsulation:F2} | WProof {worn.EffectiveWaterproof:F2} | Bulk {worn.Spec.Bulk:F2} | Wet {(int)(worn.Wetness * 100f)}% | Cond {(int)(worn.Condition * 100f)}%",
                        body);
                    if (GUILayout.Button("Inspect", btn, GUILayout.Width(72f)))
                    {
                        _hoveredGarment = worn;
                    }

                    if (GUILayout.Button("Strip", btn, GUILayout.Width(64f)))
                    {
                        session.Inventory.UnequipClothing(slot);
                        session.SyncInventoryGarmentsToPlayer();
                    }
                }
                else
                {
                    GUILayout.Label("(empty)", body);
                }

                GUILayout.EndHorizontal();
            }

            if (_hoveredGarment != null)
            {
                GUILayout.Space(8f);
                GUILayout.Label(ItemExamine.Inspect(_hoveredGarment).FormattedText, body);
            }

            GUILayout.EndArea();
        }

        private void DrawTwoHandedPaperMap(
            ColdfallGameSession session,
            GUIStyle header,
            GUIStyle body,
            GUIStyle btn)
        {
            var rect = new Rect(110f, 55f, Screen.width - 220f, Screen.height - 110f);
            GUI.Box(rect, string.Empty);
            GUILayout.BeginArea(new Rect(rect.x + 18f, rect.y + 14f, rect.width - 36f, rect.height - 28f));

            var hasCompass = session.Inventory.CountById("magnetic_compass") > 0;
            var headingNote = hasCompass
                ? $"Orienteering Compass Bearing: {Mathf.RoundToInt(_player.transform.eulerAngles.y)} deg"
                : "No compass — orient by skyline landmarks (Dam North, Lookout West, Quarry East, Ferris Wheel East-Town)";
            GUILayout.Label($"HALLOW COUNTY TOURIST MAP (TWO HANDS OCCUPIED) — {headingNote}", header);
            GUILayout.Label("Notice: No GPS dot. Pencil glyphs can only be marked where you stand or from Westridge Lookout.", body);

            GUILayout.BeginHorizontal();
            foreach (PaperMapGlyph g in Enum.GetValues(typeof(PaperMapGlyph)))
            {
                if (GUILayout.Button(_selectedMapGlyph == g ? $"[{g}]" : g.ToString(), btn))
                {
                    _selectedMapGlyph = g;
                }
            }

            if (GUILayout.Button("Pencil Mark Current Spot", btn))
            {
                var p = _player.transform.position;
                session.PaperMap.TryPlacePencilMarker(
                    _selectedMapGlyph,
                    new float2(p.x, p.z),
                    new float3(p.x, p.y, p.z),
                    session.Calendar.EffectiveWeather);
            }

            GUILayout.EndHorizontal();

            // Schematic valley bowl map canvas (districts, 7 landmarks, and pencilled glyphs — ZERO player dot!):
            var mapCanvas = GUILayoutUtility.GetRect(rect.width - 44f, rect.height - 150f);
            GUI.Box(mapCanvas, string.Empty);

            for (var i = 0; i < ValleyTopologyAndLandmarks.Landmarks.Count; i++)
            {
                var lm = ValleyTopologyAndLandmarks.Landmarks[i];
                var uv = WorldToMapCanvas(new float2(lm.BasePosition.x, lm.BasePosition.z), mapCanvas);
                GUI.Label(new Rect(uv.x - 55f, uv.y - 10f, 150f, 22f), $"* {lm.DisplayName}", body);
            }

            for (var i = 0; i < session.PaperMap.Markers.Count; i++)
            {
                var mk = session.PaperMap.Markers[i];
                var uv = WorldToMapCanvas(mk.WorldXZ, mapCanvas);
                GUI.Box(new Rect(uv.x - 28f, uv.y - 10f, 64f, 20f), mk.Glyph.ToString());
            }

            GUILayout.EndArea();
        }

        private static Vector2 WorldToMapCanvas(float2 worldXZ, Rect canvas)
        {
            var nx = Mathf.InverseLerp(-750f, 750f, worldXZ.x);
            var nz = Mathf.InverseLerp(-750f, 750f, worldXZ.y);
            return new Vector2(
                canvas.x + 24f + nx * (canvas.width - 48f),
                canvas.y + (1f - nz) * (canvas.height - 24f));
        }

        private void DrawPauseAndTenOptionAccessibilityMenu(
            ColdfallGameSession session,
            GUIStyle header,
            GUIStyle body,
            GUIStyle btn)
        {
            var a = session.Accessibility;
            var rect = new Rect(Screen.width * 0.5f - 280f, 45f, 560f, Screen.height - 90f);
            GUI.Box(rect, string.Empty);

            GUILayout.BeginArea(new Rect(rect.x + 18f, rect.y + 14f, rect.width - 36f, rect.height - 28f));
            GUILayout.Label("PAUSED — ACCESSIBILITY & SESSION (docs/08, 8.7)", header);

            a.VisualSoundIndicators = GUILayout.Toggle(a.VisualSoundIndicators, " 1. Visual sound directional indicators");
            a.NumericStatusReadout = GUILayout.Toggle(a.NumericStatusReadout, " 2. Numeric status readout (full HUD mode)");
            a.SubtitlesForDiegeticAudio = GUILayout.Toggle(a.SubtitlesForDiegeticAudio, " 3. Subtitles for diegetic audio");
            a.ColourblindSafeAccents = GUILayout.Toggle(a.ColourblindSafeAccents, " 4. Colourblind-safe warm / danger / spore accents");

            GUILayout.BeginHorizontal();
            GUILayout.Label($"5. Motion blur: {a.MotionBlur}", body);
            if (GUILayout.Button(a.MotionBlur == MotionBlurLevel.Low ? "Set Off" : "Set Low", btn, GUILayout.Width(110f)))
            {
                a.MotionBlur = a.MotionBlur == MotionBlurLevel.Low ? MotionBlurLevel.Off : MotionBlurLevel.Low;
            }

            GUILayout.EndHorizontal();

            a.CameraShake = GUILayout.Toggle(a.CameraShake, " 6. Camera shake");

            GUILayout.BeginHorizontal();
            GUILayout.Label($"7. Hold-to-press inputs: {a.HoldToPressMode}", body);
            if (GUILayout.Button(a.HoldToPressMode == HoldInputMode.Hold ? "Switch to Toggle" : "Switch to Hold", btn, GUILayout.Width(140f)))
            {
                a.HoldToPressMode = a.HoldToPressMode == HoldInputMode.Hold ? HoldInputMode.Toggle : HoldInputMode.Hold;
            }

            GUILayout.EndHorizontal();

            a.TimedActionAutoComplete = GUILayout.Toggle(a.TimedActionAutoComplete, " 8. Timed-action auto-complete");

            GUILayout.Label($"9. Text size: {a.TextSizePercent}% (75% - 200%)", body);
            a.TextSizePercent = Mathf.RoundToInt(GUILayout.HorizontalSlider(a.TextSizePercent, 75f, 200f));

            a.MonoAudio = GUILayout.Toggle(a.MonoAudio, " 10. Mono audio");
            if (a.ShouldRecommendVisualSoundWithMono)
            {
                GUILayout.Label("Recommendation: enable Visual sound indicators alongside Mono audio.", body);
            }

            GUILayout.Space(12f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Resume", btn))
            {
                _pauseMenuOpen = false;
                a.WriteToMeta(session.PlayerMeta);
                session.SaveSystem?.SavePlayerMeta(session.PlayerMeta);
                if (SimClockHost.Current != null)
                {
                    SimClockHost.Current.IsPaused = false;
                }
            }

            if (GUILayout.Button("New Run (Choose Starting Trait)", btn))
            {
                _pauseMenuOpen = false;
                _traitSelectOpen = true;
            }

            if (GUILayout.Button("Save & Quit", btn))
            {
                session.SaveCurrentRunOnQuit();
                Application.Quit();
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        private void DrawFiveTraitSelectorModal(ColdfallGameSession session, GUIStyle header, GUIStyle btn)
        {
            var rect = new Rect(Screen.width * 0.5f - 230f, Screen.height * 0.5f - 150f, 460f, 300f);
            GUI.Box(rect, string.Empty);
            GUILayout.BeginArea(new Rect(rect.x + 16f, rect.y + 14f, rect.width - 32f, rect.height - 28f));
            GUILayout.Label("WHO WERE YOU BEFORE NOVEMBER?", header);

            if (GUILayout.Button("Nothing in particular (+10% practice everywhere)", btn))
            {
                _traitSelectOpen = false;
                session.StartNewRun(StartingTrait.NothingInParticular);
            }

            if (GUILayout.Button("Carpenter (Carpentry 2)", btn))
            {
                _traitSelectOpen = false;
                session.StartNewRun(StartingTrait.Carpenter);
            }

            if (GUILayout.Button("Nurse (First aid 2)", btn))
            {
                _traitSelectOpen = false;
                session.StartNewRun(StartingTrait.Nurse);
            }

            if (GUILayout.Button("Line cook (Cooking 2)", btn))
            {
                _traitSelectOpen = false;
                session.StartNewRun(StartingTrait.LineCook);
            }

            if (GUILayout.Button("Hunter (Outdoorsman 2)", btn))
            {
                _traitSelectOpen = false;
                session.StartNewRun(StartingTrait.Hunter);
            }

            GUILayout.EndArea();
        }

        private void DrawForensicRunSummaryModal(
            ColdfallGameSession session,
            GUIStyle header,
            GUIStyle body,
            GUIStyle btn)
        {
            var rect = new Rect(Screen.width * 0.5f - 250f, Screen.height * 0.5f - 170f, 500f, 340f);
            GUI.Box(rect, string.Empty);
            GUILayout.BeginArea(new Rect(rect.x + 18f, rect.y + 16f, rect.width - 36f, rect.height - 32f));
            GUILayout.Label("YOU ARE DEAD — SAVE DELETED", header);
            if (session.LastDeathSummary != null)
            {
                GUILayout.Label(session.LastDeathSummary.FormatForensicSummary(), body);
            }

            GUILayout.Space(12f);
            if (GUILayout.Button("Start Second Run Immediately", btn, GUILayout.Height(36f)))
            {
                _traitSelectOpen = true;
                session.StartNewRun(session.Proficiencies.Trait);
            }

            GUILayout.EndArea();
        }
    }
}
