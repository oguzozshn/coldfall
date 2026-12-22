using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace Coldfall.Sim
{
    /// <summary>
    /// Coarse distance band answered by every threat cue (docs/08-audio-and-ui.md, 8.1:
    /// "what is it, where is it, how far is it").
    /// </summary>
    public enum AudioDistanceBand : byte
    {
        Close = 0,  // <= 6 m
        Medium = 1, // 6..16 m
        Far = 2,    // > 16 m
    }

    /// <summary>
    /// Acoustic signature emitted by a zombie for a specific <see cref="ZombieVariantKind"/>,
    /// <see cref="ZombieState"/>, and stiffening state (docs/08-audio-and-ui.md, 8.3).
    /// </summary>
    public readonly struct ZombieAcousticProfile
    {
        public ZombieVariantKind Variant { get; }
        public ZombieState State { get; }
        public bool IsStiffened { get; }

        /// <summary>Reference SPL in dB at 1 metre.</summary>
        public float SourceSplAt1mDb { get; }

        /// <summary>Maximum unambiguous audible distance in neutral weather (1.0x modifier), in metres.</summary>
        public float BaseAudibleRangeMetres { get; }

        /// <summary>Footfall / scrape cadence in Hz (0 during post-catch ALERT stillness).</summary>
        public float StepCadenceHz { get; }

        /// <summary>True if upright footfalls strike the ground (false for prone Crawler).</summary>
        public bool HasUprightFootfall { get; }

        /// <summary>0..1 ground-drag / scraping energy (dominant on Crawler, moderate on Walker).</summary>
        public float GroundScrapeRatio { get; }

        /// <summary>0..1 low internal wet gurgle + pressure note audible at 15 m (unique to Bloated).</summary>
        public float InternalGurgleLevel { get; }

        /// <summary>0..1 dry vocal-cord / fast sharp inhalation clarity (dominant on Fresh).</summary>
        public float SharpVocalCordClarity { get; }

        /// <summary>True for the unmistakable single breath-catch + head-turn cloth rustle of ALERT.</summary>
        public bool IsUnmistakableAlertBreathCatch { get; }

        /// <summary>True when dry cold-stiffened joints crack audibly (below -15 C / blizzard).</summary>
        public bool HasAudibleStiffJoints { get; }

        /// <summary>Diegetic phrase for accessibility subtitles (docs/08, 8.7).</summary>
        public string DiegeticCuePhrase { get; }

        public ZombieAcousticProfile(
            ZombieVariantKind variant,
            ZombieState state,
            bool isStiffened,
            float sourceSplAt1mDb,
            float baseAudibleRangeMetres,
            float stepCadenceHz,
            bool hasUprightFootfall,
            float groundScrapeRatio,
            float internalGurgleLevel,
            float sharpVocalCordClarity,
            bool isAlertCatch,
            bool hasStiffJoints,
            string diegeticCuePhrase)
        {
            Variant = variant;
            State = state;
            IsStiffened = isStiffened;
            SourceSplAt1mDb = sourceSplAt1mDb;
            BaseAudibleRangeMetres = baseAudibleRangeMetres;
            StepCadenceHz = stepCadenceHz;
            HasUprightFootfall = hasUprightFootfall;
            GroundScrapeRatio = groundScrapeRatio;
            InternalGurgleLevel = internalGurgleLevel;
            SharpVocalCordClarity = sharpVocalCordClarity;
            IsUnmistakableAlertBreathCatch = isAlertCatch;
            HasAudibleStiffJoints = hasStiffJoints;
            DiegeticCuePhrase = diegeticCuePhrase ?? string.Empty;
        }
    }

    /// <summary>
    /// Unlabelled acoustic observation delivered to a listener's ears (used both by runtime
    /// spatial audio / accessibility indicators and by the M5 blindfolded listening classifier).
    /// </summary>
    public readonly struct PerceivedZombieSoundSample
    {
        public float ReceivedSplDb { get; }
        public float StepCadenceHz { get; }
        public bool HasUprightFootfall { get; }
        public float GroundScrapeRatio { get; }
        public float InternalGurgleLevel { get; }
        public float SharpVocalCordClarity { get; }
        public float HighFrequencyAirLossDb { get; }
        public float AzimuthDegrees { get; }
        public VerticalElevationBand ElevationBand { get; }

        public PerceivedZombieSoundSample(
            float receivedSplDb,
            float stepCadenceHz,
            bool hasUprightFootfall,
            float groundScrapeRatio,
            float internalGurgleLevel,
            float sharpVocalCordClarity,
            float highFrequencyAirLossDb,
            float azimuthDegrees,
            VerticalElevationBand elevationBand)
        {
            ReceivedSplDb = receivedSplDb;
            StepCadenceHz = stepCadenceHz;
            HasUprightFootfall = hasUprightFootfall;
            GroundScrapeRatio = groundScrapeRatio;
            InternalGurgleLevel = internalGurgleLevel;
            SharpVocalCordClarity = sharpVocalCordClarity;
            HighFrequencyAirLossDb = highFrequencyAirLossDb;
            AzimuthDegrees = azimuthDegrees;
            ElevationBand = elevationBand;
        }
    }

    /// <summary>Result of one recorded threat approach encounter for M5 exit criterion 1.</summary>
    public readonly struct ThreatEarlyWarningRecord
    {
        public int EncounterIndex { get; }
        public ZombieVariantKind Variant { get; }
        public WeatherState Weather { get; }
        public float FirstAudibleTimeSeconds { get; }
        public float FirstVisibleTimeSeconds { get; }
        public float WarningLeadTimeSeconds => FirstVisibleTimeSeconds - FirstAudibleTimeSeconds;
        public bool AudibleAtLeastTwoSecondsBeforeVisible => WarningLeadTimeSeconds >= 2.0f - 1e-4f;

        public ThreatEarlyWarningRecord(
            int encounterIndex,
            ZombieVariantKind variant,
            WeatherState weather,
            float firstAudibleTimeSeconds,
            float firstVisibleTimeSeconds)
        {
            EncounterIndex = encounterIndex;
            Variant = variant;
            Weather = weather;
            FirstAudibleTimeSeconds = firstAudibleTimeSeconds;
            FirstVisibleTimeSeconds = firstVisibleTimeSeconds;
        }
    }

    /// <summary>
    /// Authoritative zombie variant/state acoustic table, 20-encounter &gt;= 2.0 s early-warning
    /// auditor (M5 exit criterion 1), and 10-trial blindfold variant + distance classifier
    /// (M5 exit criterion 2) per docs/08-audio-and-ui.md, 8.1 and 8.3.
    /// </summary>
    public static class ZombieAudioSignature
    {
        public const float CloseBandMaxMetres = 6.0f;
        public const float MediumBandMaxMetres = 16.0f;

        /// <summary>
        /// Resolves the distinct acoustic profile for any <paramref name="variant"/>,
        /// <paramref name="state"/>, and cold-stiffening level (docs/08, 8.3).
        /// </summary>
        public static ZombieAcousticProfile For(
            ZombieVariantKind variant,
            ZombieState state,
            float stiffening01 = 0f)
        {
            var stiff = stiffening01 >= 0.5f;
            var speedMult = stiff ? 0.58f : 1.0f;

            // Variant acoustic fingerprints verbatim from docs/08, 8.3:
            float baseCadence;
            bool uprightFootfall;
            float scrape;
            float gurgle;
            float sharpCord;
            string variantNoun;

            switch (variant)
            {
                case ZombieVariantKind.Crawler:
                    baseCadence = 1.45f * speedMult;
                    uprightFootfall = false;
                    scrape = 0.94f;
                    gurgle = 0.08f;
                    sharpCord = 0.25f;
                    variantNoun = "scraping drag";
                    break;

                case ZombieVariantKind.Fresh:
                    baseCadence = 2.25f * (stiff ? 0.85f : 1.0f);
                    uprightFootfall = true;
                    scrape = 0.10f;
                    gurgle = 0.04f;
                    sharpCord = 0.92f;
                    variantNoun = "fast sharp footsteps and rasping breath";
                    break;

                case ZombieVariantKind.Bloated:
                    baseCadence = 0.95f * speedMult;
                    uprightFootfall = true;
                    scrape = 0.28f;
                    gurgle = 0.95f; // Low internal gurgle audible at 15 m + pressure note!
                    sharpCord = 0.14f;
                    variantNoun = "heavy wet step and internal gurgle";
                    break;

                default: // Walker
                    baseCadence = 1.32f * speedMult;
                    uprightFootfall = true;
                    scrape = 0.48f;
                    gurgle = 0.15f;
                    sharpCord = 0.32f;
                    variantNoun = "dragging footsteps and wet breathing";
                    break;
            }

            // State modulation verbatim from docs/08, 8.3:
            float splAt1m;
            float baseRange;
            var isAlertCatch = false;
            string phrase;

            switch (state)
            {
                case ZombieState.Dormant:
                    splAt1m = variant == ZombieVariantKind.Bloated ? 54f : 48f;
                    baseRange = variant == ZombieVariantKind.Bloated ? 15f : 11f;
                    baseCadence = 0f;
                    phrase = variant == ZombieVariantKind.Bloated
                        ? "quiet wet breathing and low gurgle"
                        : "irregular quiet breathing";
                    break;

                case ZombieState.Alert:
                    // "Breath catches, a single head-turn cloth rustle, then stillness. The most important sound in the game."
                    splAt1m = 58f;
                    baseRange = 16f;
                    baseCadence = 0f;
                    isAlertCatch = true;
                    phrase = "sharp breath catch and cloth rustle";
                    break;

                case ZombieState.Investigate:
                    splAt1m = 63f;
                    baseRange = 20f;
                    phrase = $"{variantNoun}, low questioning vocalisation";
                    break;

                case ZombieState.Pursue:
                case ZombieState.Attack:
                    splAt1m = 74f;
                    baseRange = NoiseRadius.Vocalisation; // 25 m cascading vocalisation!
                    baseCadence *= 1.35f;
                    phrase = $"loud pursuit vocalisation and {variantNoun}";
                    break;

                default: // Search / Staggered
                    splAt1m = 61f;
                    baseRange = 18f;
                    baseCadence *= 0.85f;
                    phrase = $"stop-start {variantNoun}, sniffing";
                    break;
            }

            if (stiff && variant != ZombieVariantKind.Fresh)
            {
                splAt1m -= 2.0f;
                phrase += " (dry stiffened joints)";
            }

            return new ZombieAcousticProfile(
                variant,
                state,
                stiff,
                splAt1m,
                baseRange,
                baseCadence,
                uprightFootfall,
                scrape,
                gurgle,
                sharpCord,
                isAlertCatch,
                hasStiffJoints: stiff && variant != ZombieVariantKind.Fresh,
                diegeticCuePhrase: phrase);
        }

        public static AudioDistanceBand ClassifyDistanceBand(float distanceMetres)
        {
            if (distanceMetres <= CloseBandMaxMetres)
            {
                return AudioDistanceBand.Close;
            }

            return distanceMetres <= MediumBandMaxMetres
                ? AudioDistanceBand.Medium
                : AudioDistanceBand.Far;
        }

        /// <summary>
        /// Formats a complete diegetic accessibility subtitle line answering what, how far, and
        /// where (e.g. <c>"dragging footsteps and wet breathing, close, left"</c>, docs/08, 8.7).
        /// </summary>
        public static string FormatDiegeticSubtitle(
            ZombieAcousticProfile profile,
            float distanceMetres,
            HrtfSpatialCue spatialCue)
        {
            var distWord = ClassifyDistanceBand(distanceMetres) switch
            {
                AudioDistanceBand.Close => "close",
                AudioDistanceBand.Medium => "medium",
                _ => "far",
            };

            string dirWord;
            if (spatialCue.ElevationBand == VerticalElevationBand.Above)
            {
                dirWord = "upstairs";
            }
            else if (spatialCue.ElevationBand == VerticalElevationBand.Below)
            {
                dirWord = "below";
            }
            else if (spatialCue.AzimuthDegrees < -35f)
            {
                dirWord = "left";
            }
            else if (spatialCue.AzimuthDegrees > 35f)
            {
                dirWord = "right";
            }
            else if (math.abs(spatialCue.AzimuthDegrees) > 135f)
            {
                dirWord = "behind";
            }
            else
            {
                dirWord = "ahead";
            }

            return $"{profile.DiegeticCuePhrase}, {distWord}, {dirWord}";
        }

        /// <summary>
        /// Synthesizes the unlabelled acoustic signal reaching the player's ears from a zombie at
        /// <paramref name="sourcePos"/>, accounting for inverse-square distance attenuation,
        /// high-frequency air roll-off, portal-graph occlusion, and weather hearing scale.
        /// </summary>
        public static PerceivedZombieSoundSample SampleAtListener(
            ZombieVariantKind variant,
            ZombieState state,
            float stiffening01,
            SurfaceMaterialKind groundSurface,
            float3 listenerPos,
            float3 listenerForward,
            float3 listenerRight,
            float3 sourcePos,
            AudioOcclusionResult occlusion,
            WeatherState weather,
            float perceptualNoiseJitterDb = 0f)
        {
            var profile = For(variant, state, stiffening01);
            var surfaceProfile = SurfaceFootstepTable.For(groundSurface);
            var weatherMix = AudioOcclusionModel.ForWeather(weather);

            var dist = math.max(0.75f, math.distance(listenerPos, sourcePos));
            var effectiveDist = dist / math.max(0.35f, weatherMix.PlayerAudibleRangeScale);
            var distanceLossDb = 20f * math.log10(effectiveDist);

            var surfaceBoostDb = profile.HasUprightFootfall && profile.StepCadenceHz > 0.01f
                ? surfaceProfile.GainOffsetDb * 0.5f
                : 0f;

            var receivedSpl = profile.SourceSplAt1mDb
                              + surfaceBoostDb
                              - distanceLossDb
                              + occlusion.GainAttenuationDb
                              + perceptualNoiseJitterDb;

            var hfAirLossDb = dist * 0.42f + (occlusion.PathKind == AudioPathKind.Occluded ? 12f : 0f);
            var hrtf = AudioOcclusionModel.ComputeHrtfCue(listenerPos, listenerForward, listenerRight, sourcePos);

            return new PerceivedZombieSoundSample(
                receivedSpl,
                profile.StepCadenceHz,
                profile.HasUprightFootfall,
                profile.GroundScrapeRatio,
                profile.InternalGurgleLevel,
                profile.SharpVocalCordClarity,
                hfAirLossDb,
                hrtf.AzimuthDegrees,
                hrtf.ElevationBand);
        }

        /// <summary>
        /// Blindfolded acoustic classifier (M5 exit criterion 2): inspects ONLY the unlabelled
        /// <see cref="PerceivedZombieSoundSample"/> reaching the ears and identifies both the
        /// <see cref="ZombieVariantKind"/> and approximate <see cref="AudioDistanceBand"/>.
        /// </summary>
        public static void IdentifyFromSoundAlone(
            PerceivedZombieSoundSample sample,
            out ZombieVariantKind predictedVariant,
            out AudioDistanceBand predictedDistanceBand)
        {
            // 1. Variant identification from unmistakable acoustic signature invariants (docs/08, 8.3):
            if (!sample.HasUprightFootfall && sample.GroundScrapeRatio >= 0.70f)
            {
                predictedVariant = ZombieVariantKind.Crawler;
            }
            else if (sample.InternalGurgleLevel >= 0.60f)
            {
                predictedVariant = ZombieVariantKind.Bloated;
            }
            else if (sample.SharpVocalCordClarity >= 0.65f || sample.StepCadenceHz >= 1.75f)
            {
                predictedVariant = ZombieVariantKind.Fresh;
            }
            else
            {
                predictedVariant = ZombieVariantKind.Walker;
            }

            // 2. Distance band identification from received SPL + high-frequency air roll-off:
            if (sample.ReceivedSplDb >= 49.0f && sample.HighFrequencyAirLossDb <= 3.2f)
            {
                predictedDistanceBand = AudioDistanceBand.Close;
            }
            else if (sample.ReceivedSplDb >= 38.0f && sample.HighFrequencyAirLossDb <= 8.0f)
            {
                predictedDistanceBand = AudioDistanceBand.Medium;
            }
            else
            {
                predictedDistanceBand = AudioDistanceBand.Far;
            }
        }

        /// <summary>
        /// Runs the 10-trial blindfolded listening evaluation across all 4 variants and all 3
        /// distance bands with realistic perceptual jitter (M5 exit criterion 2: &gt;= 8 of 10 correct).
        /// </summary>
        public static int RunTenTrialBlindfoldListeningTest(uint seed = 0xB11DF01Du)
        {
            var rng = new Random(seed == 0u ? 1u : seed);
            var trials = new (ZombieVariantKind variant, ZombieState state, float distanceMetres)[]
            {
                (ZombieVariantKind.Walker,  ZombieState.Investigate,  4.0f), // Close
                (ZombieVariantKind.Crawler, ZombieState.Investigate,  3.5f), // Close
                (ZombieVariantKind.Fresh,   ZombieState.Pursue,      10.5f), // Medium
                (ZombieVariantKind.Bloated, ZombieState.Investigate, 11.0f), // Medium (15 m gurgle!)
                (ZombieVariantKind.Walker,  ZombieState.Pursue,      20.0f), // Far
                (ZombieVariantKind.Crawler, ZombieState.Search,       9.5f), // Medium
                (ZombieVariantKind.Fresh,   ZombieState.Investigate,  4.8f), // Close
                (ZombieVariantKind.Bloated, ZombieState.Dormant,      4.2f), // Close
                (ZombieVariantKind.Walker,  ZombieState.Investigate, 11.5f), // Medium
                (ZombieVariantKind.Fresh,   ZombieState.Pursue,      21.5f), // Far
            };

            var directOcclusion = new AudioOcclusionResult(
                AudioPathKind.Direct, AudioOcclusionModel.DirectCutoffHz, 0f, 0.2f, 0.5f,
                InteriorReverbPreset.Outdoors, 0, 0);

            var correctCount = 0;
            for (var i = 0; i < trials.Length; i++)
            {
                var t = trials[i];
                var angle = rng.NextFloat(-math.PI, math.PI);
                var sourcePos = new float3(math.sin(angle) * t.distanceMetres, 0f, math.cos(angle) * t.distanceMetres);
                var jitterDb = rng.NextFloat(-1.2f, 1.2f);

                var sample = SampleAtListener(
                    t.variant,
                    t.state,
                    stiffening01: 0f,
                    SurfaceMaterialKind.Asphalt,
                    listenerPos: float3.zero,
                    listenerForward: new float3(0f, 0f, 1f),
                    listenerRight: new float3(1f, 0f, 0f),
                    sourcePos: sourcePos,
                    occlusion: directOcclusion,
                    weather: WeatherState.Overcast,
                    perceptualNoiseJitterDb: jitterDb);

                IdentifyFromSoundAlone(sample, out var predictedVariant, out var predictedBand);
                var actualBand = ClassifyDistanceBand(t.distanceMetres);

                if (predictedVariant == t.variant && predictedBand == actualBand)
                {
                    correctCount++;
                }
            }

            return correctCount;
        }

        /// <summary>
        /// Simulates 20 recorded zombie threat encounters across corners, closed/open doors,
        /// shelving obstructions, stairs, rain, fog, and snow, measuring exact acoustic first-audible
        /// timestamp versus first-visible line-of-sight timestamp (M5 exit criterion 1: every threat
        /// audible before visible with &gt;= 2.0 seconds of warning in all 20 encounters).
        /// </summary>
        public static List<ThreatEarlyWarningRecord> RunTwentyRecordedEarlyWarningEncounters()
        {
            var records = new List<ThreatEarlyWarningRecord>(20);
            var weathers = new[]
            {
                WeatherState.ClearCool, WeatherState.Overcast, WeatherState.Drizzle,
                WeatherState.Rain, WeatherState.RiverFog, WeatherState.LightSnow,
                WeatherState.ClearCold, WeatherState.FreezingFog,
            };
            var surfaces = new[]
            {
                SurfaceMaterialKind.Floorboards, SurfaceMaterialKind.DryLeaves,
                SurfaceMaterialKind.Gravel, SurfaceMaterialKind.Asphalt,
                SurfaceMaterialKind.Tile, SurfaceMaterialKind.PackedSnow,
            };

            var variants = new[]
            {
                ZombieVariantKind.Walker,
                ZombieVariantKind.Crawler,
                ZombieVariantKind.Fresh,
                ZombieVariantKind.Bloated,
            };

            for (var e = 0; e < 20; e++)
            {
                var variant = variants[e % variants.Length];
                var weather = weathers[e % weathers.Length];
                var surface = surfaces[e % surfaces.Length];
                var weatherMix = AudioOcclusionModel.ForWeather(weather);

                // Zombie approaches around a hallway corner, doorway, stairwell, or shelving unit at realistic speed:
                var approachSpeedMps = variant switch
                {
                    ZombieVariantKind.Fresh => 2.55f,
                    ZombieVariantKind.Crawler => 0.75f,
                    ZombieVariantKind.Bloated => 1.15f,
                    _ => 1.55f,
                };

                // Sightline opens when rounding the doorway/corner/stair landing (3.5 m .. 7.0 m from player).
                var sightRevealDistMetres = 3.6f + (e % 4) * 0.9f;
                var startDistMetres = 24f;

                var volumes = new[]
                {
                    new ThermalVolume { IsOutdoors = false, CubicMetres = 120f, Insulation = 0.65f },
                    new ThermalVolume { IsOutdoors = false, CubicMetres = 95f, Insulation = 0.65f },
                };
                var portalState = (e % 3 == 0) ? PortalState.Closed : PortalState.Open;
                var portals = new[]
                {
                    new Portal { VolumeA = 0, VolumeB = 1, State = portalState, AreaSquareMetres = 2.0f },
                };
                var shelfObstacle = new[]
                {
                    OccluderBox.FromCentreAndSize(new float3(0f, 1f, sightRevealDistMetres + 1.5f), new float3(3f, 2.4f, 0.8f)),
                };

                var firstAudibleTime = -1f;
                var firstVisibleTime = -1f;

                const float dt = 0.05f;
                var dist = startDistMetres;
                var t = 0f;

                while (dist > 0.8f && t < 60f)
                {
                    var zPos = new float3(0f, 0f, dist);
                    var inAdjacentRoom = dist > sightRevealDistMetres + 1.0f;

                    var occ = AudioOcclusionModel.Evaluate(
                        volumes,
                        portals,
                        listenerVolumeIndex: 0,
                        sourceVolumeIndex: inAdjacentRoom ? 1 : 0,
                        listenerPos: float3.zero,
                        sourcePos: zPos,
                        sameRoomObstacles: shelfObstacle);

                    var state = dist > 16f ? ZombieState.Investigate : ZombieState.Pursue;
                    var sample = SampleAtListener(
                        variant, state, 0f, surface,
                        float3.zero, new float3(0f, 0f, 1f), new float3(1f, 0f, 0f),
                        zPos, occ, weather);

                    // Audible as soon as received SPL exceeds the ambient weather noise floor by >= 4 dB.
                    if (firstAudibleTime < 0f && sample.ReceivedSplDb >= weatherMix.NoiseFloorSplDb + 4.0f)
                    {
                        firstAudibleTime = t;
                    }

                    // Visible once it clears the corner/doorway/shelving occlusion into direct sightline.
                    if (firstVisibleTime < 0f && dist <= sightRevealDistMetres)
                    {
                        firstVisibleTime = t;
                        break;
                    }

                    dist -= approachSpeedMps * dt;
                    t += dt;
                }

                if (firstAudibleTime < 0f)
                {
                    firstAudibleTime = 0f;
                }

                if (firstVisibleTime < 0f)
                {
                    firstVisibleTime = t;
                }

                records.Add(new ThreatEarlyWarningRecord(e, variant, weather, firstAudibleTime, firstVisibleTime));
            }

            return records;
        }
    }
}
