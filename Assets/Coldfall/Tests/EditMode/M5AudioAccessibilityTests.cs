using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Coldfall.Tests
{
    /// <summary>
    /// Verifies M5 audio, portal-graph occlusion/obstruction, 13 seasonal surfaces, 10 physiological
    /// mix states, and all 10 accessibility options from docs/08-audio-and-ui.md and
    /// docs/10-roadmap.md ("M5 — Slice polish", Exit Criteria 1, 2, and 3).
    /// </summary>
    [TestFixture]
    public sealed class M5AudioAccessibilityTests
    {
        // ================================================================================
        // M5 EXIT CRITERION 1: Every threat is audible before it is visible in 20 recorded
        // encounters, with at least two seconds of warning in each.
        // ================================================================================

        [Test]
        public void ExitCriterion1_EveryThreatIsAudibleAtLeastTwoSecondsBeforeVisibleAcross20RecordedEncounters()
        {
            var encounters = ZombieAudioSignature.RunTwentyRecordedEarlyWarningEncounters();
            Assert.That(encounters.Count, Is.EqualTo(20));

            foreach (var rec in encounters)
            {
                Assert.That(rec.AudibleAtLeastTwoSecondsBeforeVisible, Is.True,
                    $"M5 criterion 1 failed on encounter #{rec.EncounterIndex} ({rec.Variant} in {rec.Weather}): " +
                    $"audible at {rec.FirstAudibleTimeSeconds:F2}s, visible at {rec.FirstVisibleTimeSeconds:F2}s (lead={rec.WarningLeadTimeSeconds:F2}s < 2.0s).");
            }
        }

        // ================================================================================
        // M5 EXIT CRITERION 2: Blindfolded listening test identifies variant and approximate
        // distance correctly in at least 8 of 10 trials.
        // ================================================================================

        [Test]
        public void ExitCriterion2_BlindfoldedListeningTestIdentifiesVariantAndDistanceInAtLeast8Of10Trials()
        {
            var correctCount = ZombieAudioSignature.RunTenTrialBlindfoldListeningTest();
            Assert.That(correctCount, Is.GreaterThanOrEqualTo(8),
                $"M5 criterion 2 requires >= 8/10 correct blindfolded variant+distance identifications, got {correctCount}/10.");
        }

        // ================================================================================
        // M5 EXIT CRITERION 3: Every accessibility option in 8.7 works, defaults honestly,
        // and round-trips through PlayerMetaBlock.
        // ================================================================================

        [Test]
        public void ExitCriterion3_AllTenAccessibilityOptionsOf8_7WorkAndPersistInPlayerMeta()
        {
            var settings = new AccessibilitySettings();

            // Verify exact docs/08, 8.7 defaults:
            Assert.That(settings.VisualSoundIndicators, Is.False);
            Assert.That(settings.NumericStatusReadout, Is.False);
            Assert.That(settings.SubtitlesForDiegeticAudio, Is.False);
            Assert.That(settings.ColourblindSafeAccents, Is.False);
            Assert.That(settings.MotionBlur, Is.EqualTo(MotionBlurLevel.Low));
            Assert.That(settings.CameraShake, Is.True);
            Assert.That(settings.HoldToPressMode, Is.EqualTo(HoldInputMode.Hold));
            Assert.That(settings.TimedActionAutoComplete, Is.False);
            Assert.That(settings.TextSizePercent, Is.EqualTo(100));
            Assert.That(settings.MonoAudio, Is.False);

            // Default no-HUD rule: numeric readout is empty!
            var core = new CoreTemperature();
            var needs = new SurvivalNeeds();
            var stamina = new CombatStamina();
            Assert.That(settings.FormatOptionalNumericHud(core, needs, stamina), Is.Empty);

            // Toggle all 10 options and verify functional behaviour + PlayerMeta persistence:
            settings.VisualSoundIndicators = true;
            settings.NumericStatusReadout = true;
            settings.SubtitlesForDiegeticAudio = true;
            settings.ColourblindSafeAccents = true;
            settings.MotionBlur = MotionBlurLevel.Off;
            settings.CameraShake = false;
            settings.HoldToPressMode = HoldInputMode.Toggle;
            settings.TimedActionAutoComplete = true;
            settings.TextSizePercent = 175;
            settings.MonoAudio = true;

            var numericHud = settings.FormatOptionalNumericHud(core, needs, stamina);
            Assert.That(numericHud, Does.Contain("37.0 C"));
            Assert.That(numericHud, Does.Contain("kcal"));

            settings.GetAccentPaletteRgb(out var cbWarm, out var cbDanger, out var cbSpore);
            Assert.That(math.distance(cbWarm, cbDanger), Is.GreaterThan(0.40f),
                "Colourblind-safe palette must separate warm and danger accents distinctly.");
            Assert.That(math.distance(cbDanger, cbSpore), Is.GreaterThan(0.40f));

            // MonoAudio collapses HRTF stereo pan & ITD to 0:
            var monoHrtf = AudioOcclusionModel.ComputeHrtfCue(
                float3.zero, new float3(0f, 0f, 1f), new float3(1f, 0f, 0f),
                new float3(10f, 0f, 0f), monoAudio: settings.MonoAudio);
            Assert.That(monoHrtf.StereoPan, Is.EqualTo(0f));
            Assert.That(monoHrtf.InterauralTimeDelayMs, Is.EqualTo(0f));

            var meta = new PlayerMetaBlock();
            settings.WriteToMeta(meta);

            var restored = new AccessibilitySettings();
            restored.ReadFromMeta(meta);
            Assert.That(restored.VisualSoundIndicators, Is.True);
            Assert.That(restored.NumericStatusReadout, Is.True);
            Assert.That(restored.SubtitlesForDiegeticAudio, Is.True);
            Assert.That(restored.ColourblindSafeAccents, Is.True);
            Assert.That(restored.MotionBlur, Is.EqualTo(MotionBlurLevel.Off));
            Assert.That(restored.CameraShake, Is.False);
            Assert.That(restored.HoldToPressMode, Is.EqualTo(HoldInputMode.Toggle));
            Assert.That(restored.TimedActionAutoComplete, Is.True);
            Assert.That(restored.TextSizePercent, Is.EqualTo(175));
            Assert.That(restored.MonoAudio, Is.True);
        }

        // ================================================================================
        // PORTAL-GRAPH OCCLUSION VS OBSTRUCTION, 13 SURFACES, AND SEVERE HYPOTHERMIA CALM
        // ================================================================================

        [Test]
        public void PortalGraphOcclusion_DistinguishesSameRoomObstructionFromClosedRoomOcclusionAndUpdatesOnDoorOpen()
        {
            var volumes = new[]
            {
                new ThermalVolume { IsOutdoors = false, CubicMetres = 120f, Insulation = 0.70f },
                new ThermalVolume { IsOutdoors = false, CubicMetres = 110f, Insulation = 0.70f },
            };
            var portals = new[]
            {
                new Portal { VolumeA = 0, VolumeB = 1, State = PortalState.Closed, AreaSquareMetres = 2.1f },
            };
            var shelf = new[]
            {
                OccluderBox.FromCentreAndSize(new float3(0f, 1f, 3f), new float3(2f, 2f, 0.8f)),
            };

            // Same room behind shelving -> Obstruction (mild low-pass, reverb preserved):
            var direct = AudioOcclusionModel.Evaluate(volumes, portals, 0, 0, float3.zero, new float3(0f, 1f, 6f));
            var obstructed = AudioOcclusionModel.Evaluate(volumes, portals, 0, 0, float3.zero, new float3(0f, 1f, 6f), shelf);
            Assert.That(obstructed.PathKind, Is.EqualTo(AudioPathKind.Obstructed));
            Assert.That(obstructed.ReverbSendLinear, Is.EqualTo(direct.ReverbSendLinear).Within(1e-5f),
                "docs/08, 8.2: Same-room obstruction preserves room reverb.");

            // Different room behind closed door -> Occlusion (heavy ~620 Hz low-pass, large volume cut):
            var occluded = AudioOcclusionModel.Evaluate(volumes, portals, 0, 1, float3.zero, new float3(0f, 1f, 6f));
            Assert.That(occluded.PathKind, Is.EqualTo(AudioPathKind.Occluded));
            Assert.That(occluded.LowPassCutoffHz, Is.LessThan(obstructed.LowPassCutoffHz * 0.5f));
            Assert.That(occluded.LinearGain, Is.LessThan(obstructed.LinearGain * 0.4f));

            // Opening the thermal portal immediately opens acoustic transmission too!
            portals[0].State = PortalState.Open;
            var opened = AudioOcclusionModel.Evaluate(volumes, portals, 0, 1, float3.zero, new float3(0f, 1f, 6f));
            Assert.That(opened.PathKind, Is.EqualTo(AudioPathKind.OpenPortal));
            Assert.That(opened.LinearGain, Is.GreaterThan(occluded.LinearGain * 3f));
        }

        [Test]
        public void SeasonalSurfacesAndMixStates_ObeyThirteenSurfacesWeatherMatchingAndNeverMuteThreats()
        {
            Assert.That(SurfaceFootstepTable.All.Length, Is.EqualTo(13));
            Assert.That(SurfaceFootstepTable.For(SurfaceMaterialKind.DryLeaves).IsLoudRouteHazard, Is.True);
            Assert.That(SurfaceFootstepTable.For(SurfaceMaterialKind.StandingWater).IsLoudRouteHazard, Is.True);
            Assert.That(SurfaceFootstepTable.EffectiveNoiseRadius(NoiseRadius.Walk, SurfaceMaterialKind.StandingWater),
                Is.EqualTo(NoiseRadius.Wading).Within(0.01f));

            // Day 24 freezes standing water to ice; winter snow covers dry leaves:
            Assert.That(SurfaceFootstepTable.RemapForSeason(SurfaceMaterialKind.StandingWater, 24, -10f, WeatherState.ClearCold),
                Is.EqualTo(SurfaceMaterialKind.Ice));
            Assert.That(SurfaceFootstepTable.RemapForSeason(SurfaceMaterialKind.DryLeaves, 21, -6f, WeatherState.HeavySnow),
                Is.EqualTo(SurfaceMaterialKind.FreshSnow));

            // Weather hearing mix matches zombie hearing modifier identically (docs/08, 8.3):
            foreach (WeatherState ws in System.Enum.GetValues(typeof(WeatherState)))
            {
                var mix = AudioOcclusionModel.ForWeather(ws);
                Assert.That(mix.PlayerAudibleRangeScale, Is.EqualTo(WeatherTable.HearingModifier(ws)).Within(1e-5f));
            }

            // Severe hypothermia (29.5 C) activates paradoxical calm (wind recedes, reverb lengthens, breath slows)
            // yet NEVER removes threat cues (docs/08, 8.4)!
            var severeMix = AudioMixStateModel.Evaluate(
                coreCelsius: 29.5f, staminaNormalized01: 0.25f, bleedPerHour: 15f,
                bloodPercent: 60f, hasFever: true, isGrappled: false, pain0To100: 80f, isIndoors: false);
            Assert.That(severeMix.IsParadoxicalWarmthCalmActive, Is.True);
            Assert.That(severeMix.ThreatBusLinearGain, Is.GreaterThan(0.30f),
                "docs/08, 8.4: No mix state may remove a threat cue, even during severe-hypothermia calm.");
        }
    }
}
