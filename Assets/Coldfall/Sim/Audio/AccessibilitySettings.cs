using System;
using System.Globalization;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>Motion blur setting for docs/08-audio-and-ui.md, 8.7 (default Low, Off available).</summary>
    public enum MotionBlurLevel : byte
    {
        Off = 0,
        Low = 1,
    }

    /// <summary>Input mode for hold interactions in docs/08-audio-and-ui.md, 8.7 (default Hold, Toggle available).</summary>
    public enum HoldInputMode : byte
    {
        Hold = 0,
        Toggle = 1,
    }

    /// <summary>
    /// Visual directional sound indicator pulse emitted when <see cref="AccessibilitySettings.VisualSoundIndicators"/>
    /// is enabled (docs/08, 8.7).
    /// </summary>
    public readonly struct VisualSoundIndicatorPulse
    {
        public float AzimuthDegrees { get; }
        public VerticalElevationBand ElevationBand { get; }
        public float Intensity01 { get; }
        public bool IsThreat { get; }
        public string Label { get; }

        public VisualSoundIndicatorPulse(
            float azimuthDegrees,
            VerticalElevationBand elevationBand,
            float intensity01,
            bool isThreat,
            string label)
        {
            AzimuthDegrees = azimuthDegrees;
            ElevationBand = elevationBand;
            Intensity01 = math.saturate(intensity01);
            IsThreat = isThreat;
            Label = label ?? string.Empty;
        }
    }

    /// <summary>
    /// All ten mandatory accessibility options of docs/08-audio-and-ui.md, 8.7 (M5 exit criterion 3).
    /// <para>
    /// Serialises compactly into <see cref="PlayerMetaBlock"/> so accessibility settings persist
    /// across runs and permadeath.
    /// </para>
    /// </summary>
    public sealed class AccessibilitySettings
    {
        private const ushort BitVisualSound       = 1 << 0;
        private const ushort BitNumericReadout    = 1 << 1;
        private const ushort BitDiegeticSubtitles = 1 << 2;
        private const ushort BitColourblindSafe   = 1 << 3;
        private const ushort BitMotionBlurLow     = 1 << 4;
        private const ushort BitCameraShakeOn     = 1 << 5;
        private const ushort BitHoldAsToggle      = 1 << 6;
        private const ushort BitTimedAutoComplete = 1 << 7;
        private const ushort BitMonoAudio         = 1 << 8;

        private int _textSizePercent = 100;

        /// <summary>1. Optional directional ring showing origin of significant sounds (Default: Off).</summary>
        public bool VisualSoundIndicators { get; set; }

        /// <summary>2. Restores numeric HUD readout for core temperature, hunger, thirst, stamina (Default: Off).</summary>
        public bool NumericStatusReadout { get; set; }

        /// <summary>3. Named diegetic sound events as text, e.g. "dragging footsteps, close, left" (Default: Off).</summary>
        public bool SubtitlesForDiegeticAudio { get; set; }

        /// <summary>4. Swaps warm amber, blood crimson, and spore sage for colourblind-safe high-contrast pairs (Default: Off).</summary>
        public bool ColourblindSafeAccents { get; set; }

        /// <summary>5. Motion blur intensity (Default: Low; Off available).</summary>
        public MotionBlurLevel MotionBlur { get; set; } = MotionBlurLevel.Low;

        /// <summary>6. First-person hit/shiver camera shake (Default: On; Off available).</summary>
        public bool CameraShake { get; set; } = true;

        /// <summary>7. Converts hold inputs (hands, condition card, crouch, map) into toggles (Default: Hold).</summary>
        public HoldInputMode HoldToPressMode { get; set; } = HoldInputMode.Hold;

        /// <summary>8. Removes hold requirement on long timed actions while remaining interruptible (Default: Off).</summary>
        public bool TimedActionAutoComplete { get; set; }

        /// <summary>9. UI text scale percentage, clamped 75% to 200% (Default: 100%).</summary>
        public int TextSizePercent
        {
            get => _textSizePercent;
            set => _textSizePercent = math.clamp(value, 75, 200);
        }

        /// <summary>10. Collapses stereo binaural panning to mono; recommends VisualSoundIndicators alongside (Default: Off).</summary>
        public bool MonoAudio { get; set; }

        /// <summary>Font scale multiplier in [0.75, 2.00].</summary>
        public float TextScaleMultiplier => _textSizePercent / 100f;

        /// <summary>True when MonoAudio is active without VisualSoundIndicators, surfacing the 8.7 recommendation note.</summary>
        public bool ShouldRecommendVisualSoundWithMono => MonoAudio && !VisualSoundIndicators;

        /// <summary>Resets all ten options to their exact docs/08, 8.7 defaults.</summary>
        public void ResetToDefaults()
        {
            VisualSoundIndicators = false;
            NumericStatusReadout = false;
            SubtitlesForDiegeticAudio = false;
            ColourblindSafeAccents = false;
            MotionBlur = MotionBlurLevel.Low;
            CameraShake = true;
            HoldToPressMode = HoldInputMode.Hold;
            TimedActionAutoComplete = false;
            TextSizePercent = 100;
            MonoAudio = false;
        }

        /// <summary>
        /// Resolves the three semantic accent colours (warm fire, danger/blood, fungal spore) as
        /// linear/sRGB float3s, remapping all three to deuteranopia/protanopia-safe pairs when
        /// <see cref="ColourblindSafeAccents"/> is enabled (docs/08, 8.7).
        /// </summary>
        public void GetAccentPaletteRgb(
            out float3 warmAccentRgb,
            out float3 dangerAccentRgb,
            out float3 sporeAccentRgb)
        {
            if (!ColourblindSafeAccents)
            {
                // Authored docs/07 palette: #E08A2E warm, #7A2B22 blood/danger, #9FB08A fungal spore.
                warmAccentRgb = new float3(0.878f, 0.541f, 0.180f);
                dangerAccentRgb = new float3(0.478f, 0.169f, 0.133f);
                sporeAccentRgb = new float3(0.624f, 0.690f, 0.541f);
                return;
            }

            // Okabe-Ito inspired colourblind-safe triad: bright golden amber, vivid sky-cyan danger, distinct violet-lilac spore.
            warmAccentRgb = new float3(0.941f, 0.769f, 0.196f);
            dangerAccentRgb = new float3(0.180f, 0.620f, 0.890f);
            sporeAccentRgb = new float3(0.745f, 0.490f, 0.840f);
        }

        /// <summary>
        /// Formats the opt-in numeric HUD string when <see cref="NumericStatusReadout"/> is enabled
        /// (one of the two deliberate exceptions to the no-HUD rule in docs/08, 8.5 &amp; 8.7).
        /// Returns empty string when disabled.
        /// </summary>
        public string FormatOptionalNumericHud(
            CoreTemperature core,
            SurvivalNeeds needs,
            CombatStamina stamina)
        {
            if (!NumericStatusReadout || core == null || needs == null || stamina == null)
            {
                return string.Empty;
            }

            var inv = CultureInfo.InvariantCulture;
            return string.Concat(
                "Core: ", core.Celsius.ToString("F1", inv), " C | ",
                "Calories: ", needs.Calories.ToString("F0", inv), " kcal | ",
                "Hydration: ", needs.HydrationPercent.ToString("F0", inv), "% | ",
                "Stamina: ", stamina.Current.ToString("F0", inv), "/", stamina.EffectiveMax.ToString("F0", inv));
        }

        /// <summary>Writes all ten options into <see cref="PlayerMetaBlock"/>.</summary>
        public void WriteToMeta(PlayerMetaBlock meta)
        {
            if (meta == null)
            {
                return;
            }

            ushort mask = 0;
            if (VisualSoundIndicators) mask |= BitVisualSound;
            if (NumericStatusReadout) mask |= BitNumericReadout;
            if (SubtitlesForDiegeticAudio) mask |= BitDiegeticSubtitles;
            if (ColourblindSafeAccents) mask |= BitColourblindSafe;
            if (MotionBlur == MotionBlurLevel.Low) mask |= BitMotionBlurLow;
            if (CameraShake) mask |= BitCameraShakeOn;
            if (HoldToPressMode == HoldInputMode.Toggle) mask |= BitHoldAsToggle;
            if (TimedActionAutoComplete) mask |= BitTimedAutoComplete;
            if (MonoAudio) mask |= BitMonoAudio;

            meta.AccessibilityBitmask = mask;
            meta.AccessibilityTextScalePercent = TextSizePercent;
        }

        /// <summary>Restores all ten options from <see cref="PlayerMetaBlock"/>.</summary>
        public void ReadFromMeta(PlayerMetaBlock meta)
        {
            if (meta == null)
            {
                ResetToDefaults();
                return;
            }

            var m = meta.AccessibilityBitmask;
            VisualSoundIndicators = (m & BitVisualSound) != 0;
            NumericStatusReadout = (m & BitNumericReadout) != 0;
            SubtitlesForDiegeticAudio = (m & BitDiegeticSubtitles) != 0;
            ColourblindSafeAccents = (m & BitColourblindSafe) != 0;
            MotionBlur = (m & BitMotionBlurLow) != 0 ? MotionBlurLevel.Low : MotionBlurLevel.Off;
            CameraShake = (m & BitCameraShakeOn) != 0;
            HoldToPressMode = (m & BitHoldAsToggle) != 0 ? HoldInputMode.Toggle : HoldInputMode.Hold;
            TimedActionAutoComplete = (m & BitTimedAutoComplete) != 0;
            MonoAudio = (m & BitMonoAudio) != 0;
            TextSizePercent = meta.AccessibilityTextScalePercent <= 0 ? 100 : meta.AccessibilityTextScalePercent;
        }
    }
}
