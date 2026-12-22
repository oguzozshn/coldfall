using System;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Acoustic transmission class between a sound source and listener (docs/08-audio-and-ui.md, 8.2).
    /// <para>
    /// Occlusion and obstruction are deliberately distinct gameplay signals:
    /// <list type="bullet">
    /// <item><b>Occlusion</b> (another room, separated by a closed/boarded portal or wall): heavy low-pass (~620 Hz), large volume cut.</item>
    /// <item><b>Obstruction</b> (same room, blocked sightline): mild low-pass (~2200 Hz), small volume cut, room reverb unchanged.</item>
    /// </list>
    /// </para>
    /// </summary>
    public enum AudioPathKind
    {
        /// <summary>Same volume, clear line of sight.</summary>
        Direct = 0,

        /// <summary>Same volume, blocked line of sight (e.g. behind shelving). Reverb preserved.</summary>
        Obstructed = 1,

        /// <summary>Different volumes connected through an Open or Broken portal.</summary>
        OpenPortal = 2,

        /// <summary>Different volumes separated by Closed, Boarded, or Sealed portals or solid walls.</summary>
        Occluded = 3,
    }

    /// <summary>
    /// Authored interior reverb zone archetypes of docs/08-audio-and-ui.md, 8.2.
    /// </summary>
    public enum InteriorReverbPreset
    {
        /// <summary>Open valley air: minimal early reflections, thin ambience.</summary>
        Outdoors = 0,

        /// <summary>Small tiled bathroom or washroom: bright, short slap.</summary>
        Bathroom = 1,

        /// <summary>Furnished living room, kitchen, or cabin shelter.</summary>
        SmallRoom = 2,

        /// <summary>Narrow corridor or stairwell.</summary>
        Hallway = 3,

        /// <summary>Concrete garage, fire-station bay, or workshop.</summary>
        Garage = 4,

        /// <summary>High-vaulted church nave.</summary>
        ChurchNave = 5,

        /// <summary>Hallow Dam turbine hall: cavernous landmark reverb (docs/08, 8.2).</summary>
        TurbineHall = 6,
    }

    /// <summary>
    /// Vertical floor separation band for multi-storey buildings (up to 3 storeys + basement, docs/08, 8.2).
    /// </summary>
    public enum VerticalElevationBand
    {
        /// <summary>Downstairs or in the basement below the listener.</summary>
        Below = -1,

        /// <summary>On the same storey as the listener.</summary>
        SameFloor = 0,

        /// <summary>Upstairs above the listener.</summary>
        Above = 1,
    }

    /// <summary>
    /// Binaural HRTF and vertical localization parameters for one 3D sound source (docs/08, 8.2).
    /// </summary>
    public readonly struct HrtfSpatialCue
    {
        /// <summary>Signed horizontal angle in degrees (-180..+180; negative = left, positive = right, 0 = ahead).</summary>
        public float AzimuthDegrees { get; }

        /// <summary>Signed vertical elevation angle in degrees (-90..+90).</summary>
        public float ElevationDegrees { get; }

        /// <summary>Discrete storey classification: basement/below, same floor, or upstairs/above.</summary>
        public VerticalElevationBand ElevationBand { get; }

        /// <summary>Stereo binaural pan (-1 left to +1 right). Collapses to 0 when MonoAudio is enabled.</summary>
        public float StereoPan { get; }

        /// <summary>Interaural time delay in milliseconds (0..0.68 ms; 0 in mono fallback).</summary>
        public float InterauralTimeDelayMs { get; }

        /// <summary>Pinna elevation spectral notch frequency in Hz (~5.4 kHz below, ~7.4 kHz level, ~9.6 kHz above).</summary>
        public float PinnaNotchHz { get; }

        /// <summary>High-shelf spectral tilt in dB (+2.0 dB upstairs air cue, -3.5 dB basement shadow).</summary>
        public float ElevationHighShelfDb { get; }

        /// <summary>Sub-180 Hz structure-borne joist/slab boost in dB when separated vertically across floors.</summary>
        public float StructureLowBoostDb { get; }

        /// <summary>Creates a spatial HRTF cue descriptor.</summary>
        public HrtfSpatialCue(
            float azimuthDegrees,
            float elevationDegrees,
            VerticalElevationBand elevationBand,
            float stereoPan,
            float interauralTimeDelayMs,
            float pinnaNotchHz,
            float elevationHighShelfDb,
            float structureLowBoostDb)
        {
            AzimuthDegrees = azimuthDegrees;
            ElevationDegrees = elevationDegrees;
            ElevationBand = elevationBand;
            StereoPan = stereoPan;
            InterauralTimeDelayMs = interauralTimeDelayMs;
            PinnaNotchHz = pinnaNotchHz;
            ElevationHighShelfDb = elevationHighShelfDb;
            StructureLowBoostDb = structureLowBoostDb;
        }
    }

    /// <summary>
    /// Weather acoustic mixer parameters matching <see cref="WeatherTable.HearingModifier"/>
    /// identically (docs/08-audio-and-ui.md, 8.3).
    /// </summary>
    public readonly struct WeatherAudioMix
    {
        /// <summary>Weather state evaluated.</summary>
        public WeatherState Weather { get; }

        /// <summary>
        /// Exact perception hearing modifier from <see cref="WeatherTable.HearingModifier"/>:
        /// rain masks (0.50-0.85), fog carries (1.25), blizzard smothers (0.35).
        /// </summary>
        public float HearingModifier { get; }

        /// <summary>
        /// Multiplier on audible carry distance for the player's own ears — identical to
        /// <see cref="HearingModifier"/> so the player intuits zombie perception honestly.
        /// </summary>
        public float PlayerAudibleRangeScale => HearingModifier;

        /// <summary>Ambient weather masking bed level in dB (-36 dB in still fog up to -4 dB in a blizzard).</summary>
        public float MaskingBedDb { get; }

        /// <summary>Ambient noise floor SPL used by early-warning audibility checks.</summary>
        public float NoiseFloorSplDb { get; }

        /// <summary>Far-field atmospheric low-pass cutoff in Hz (smothered in blizzard, crisp in fog).</summary>
        public float AtmosphericLowPassHz { get; }

        /// <summary>Creates a weather audio mix state.</summary>
        public WeatherAudioMix(
            WeatherState weather,
            float hearingModifier,
            float maskingBedDb,
            float noiseFloorSplDb,
            float atmosphericLowPassHz)
        {
            Weather = weather;
            HearingModifier = hearingModifier;
            MaskingBedDb = maskingBedDb;
            NoiseFloorSplDb = noiseFloorSplDb;
            AtmosphericLowPassHz = atmosphericLowPassHz;
        }
    }

    /// <summary>
    /// Computed occlusion/obstruction filter and reverb parameters for one sound emitter.
    /// </summary>
    public readonly struct AudioOcclusionResult
    {
        /// <summary>Whether the path is Direct, Obstructed, OpenPortal, or Occluded.</summary>
        public AudioPathKind PathKind { get; }

        /// <summary>Low-pass filter cutoff in Hz (~620 Hz single-wall occlusion, ~2200 Hz obstruction, 22000 Hz direct).</summary>
        public float LowPassCutoffHz { get; }

        /// <summary>Gain attenuation in negative decibels (0 dB direct, -3.5 dB obstructed, -14 dB+ occluded).</summary>
        public float GainAttenuationDb { get; }

        /// <summary>Linear amplitude multiplier derived from <see cref="GainAttenuationDb"/>.</summary>
        public float LinearGain { get; }

        /// <summary>Reverb wet send level (0..1). Identical between Direct and Obstructed in the same room.</summary>
        public float ReverbSendLinear { get; }

        /// <summary>Decay time RT60 in seconds for the listener's room reverb zone.</summary>
        public float ReverbDecaySeconds { get; }

        /// <summary>Resolved reverb zone preset for the listener's current volume.</summary>
        public InteriorReverbPreset ListenerReverbPreset { get; }

        /// <summary>Number of portal hops along the best acoustic path.</summary>
        public int PortalHops { get; }

        /// <summary>Number of closed, boarded, or sealed barriers crossed.</summary>
        public int ClosedBarriersCrossed { get; }

        /// <summary>Creates an occlusion evaluation result.</summary>
        public AudioOcclusionResult(
            AudioPathKind pathKind,
            float lowPassCutoffHz,
            float gainAttenuationDb,
            float reverbSendLinear,
            float reverbDecaySeconds,
            InteriorReverbPreset listenerReverbPreset,
            int portalHops,
            int closedBarriersCrossed)
        {
            PathKind = pathKind;
            LowPassCutoffHz = lowPassCutoffHz;
            GainAttenuationDb = gainAttenuationDb;
            LinearGain = AudioOcclusionModel.DbToLinear(gainAttenuationDb);
            ReverbSendLinear = reverbSendLinear;
            ReverbDecaySeconds = reverbDecaySeconds;
            ListenerReverbPreset = listenerReverbPreset;
            PortalHops = portalHops;
            ClosedBarriersCrossed = closedBarriersCrossed;
        }
    }

    /// <summary>
    /// Computes portal-graph audio occlusion versus same-room obstruction, interior reverb zones,
    /// vertical storey HRTF cues, and weather hearing mix (docs/08-audio-and-ui.md, 8.2-8.3).
    /// <para>
    /// Reads the exact <see cref="ThermalVolume"/> and <see cref="Portal"/> structures used by
    /// <see cref="ThermalDiffusion"/>: opening or boarding a window/door changes both room heat
    /// loss and sound transmission with zero duplicate geometry.
    /// </para>
    /// </summary>
    public static class AudioOcclusionModel
    {
        /// <summary>Unfiltered full-bandwidth cutoff in Hz.</summary>
        public const float DirectCutoffHz = 22000f;

        /// <summary>Same-room blocked-sightline mild low-pass cutoff in Hz (docs/08, 8.2).</summary>
        public const float ObstructedCutoffHz = 2200f;

        /// <summary>Same-room blocked-sightline small volume cut in dB (docs/08, 8.2).</summary>
        public const float ObstructedAttenuationDb = -3.5f;

        /// <summary>Single closed-portal / wall heavy low-pass cutoff in Hz (~620 Hz).</summary>
        public const float SingleWallOccludedCutoffHz = 620f;

        /// <summary>Single boarded-portal low-pass cutoff in Hz.</summary>
        public const float BoardedPortalOccludedCutoffHz = 540f;

        /// <summary>Solid unported wall / sealed portal low-pass cutoff in Hz.</summary>
        public const float SealedWallOccludedCutoffHz = 420f;

        /// <summary>Minimum low-pass floor across multi-room occlusion, in Hz.</summary>
        public const float MinOccludedCutoffHz = 320f;

        /// <summary>Closed door/window gain cut in dB.</summary>
        public const float ClosedPortalAttenuationDb = -14.0f;

        /// <summary>Boarded door/window gain cut in dB.</summary>
        public const float BoardedPortalAttenuationDb = -16.5f;

        /// <summary>Sealed portal or solid structural wall gain cut in dB.</summary>
        public const float SealedWallAttenuationDb = -22.0f;

        /// <summary>Open doorway diffraction gain cut in dB.</summary>
        public const float OpenPortalAttenuationDb = -2.2f;

        /// <summary>Broken window opening diffraction gain cut in dB.</summary>
        public const float BrokenPortalAttenuationDb = -1.5f;

        /// <summary>Vertical height difference in metres separating one storey / basement.</summary>
        public const float StoreyElevationThresholdMetres = 1.8f;

        private const int MaxGraphVolumes = 128;

        /// <summary>
        /// Evaluates occlusion or obstruction between <paramref name="sourcePos"/> (in
        /// <paramref name="sourceVolumeIndex"/>) and <paramref name="listenerPos"/> (in
        /// <paramref name="listenerVolumeIndex"/>) over the authored <see cref="ThermalVolume"/>
        /// and <see cref="Portal"/> graph.
        /// </summary>
        public static AudioOcclusionResult Evaluate(
            ThermalVolume[] volumes,
            Portal[] portals,
            int listenerVolumeIndex,
            int sourceVolumeIndex,
            float3 listenerPos,
            float3 sourcePos,
            OccluderBox[] sameRoomObstacles = null,
            InteriorReverbPreset? reverbOverride = null)
        {
            var listenerVolume = GetSafeVolume(volumes, listenerVolumeIndex);
            var preset = reverbOverride ?? InferReverbPreset(listenerVolume);
            GetReverbParameters(preset, out var baseReverbSend, out var reverbDecaySeconds);

            // Case 1: Same room / volume -> Direct or Obstructed (room reverb unchanged!).
            if (listenerVolumeIndex == sourceVolumeIndex)
            {
                var lineBlocked = HasIntersectingObstacle(listenerPos, sourcePos, sameRoomObstacles);
                if (!lineBlocked)
                {
                    return new AudioOcclusionResult(
                        AudioPathKind.Direct,
                        DirectCutoffHz,
                        0f,
                        baseReverbSend,
                        reverbDecaySeconds,
                        preset,
                        portalHops: 0,
                        closedBarriersCrossed: 0);
                }

                return new AudioOcclusionResult(
                    AudioPathKind.Obstructed,
                    ObstructedCutoffHz,
                    ObstructedAttenuationDb,
                    baseReverbSend,
                    reverbDecaySeconds,
                    preset,
                    portalHops: 0,
                    closedBarriersCrossed: 0);
            }

            // Case 2: Different thermal volumes -> find minimum-attenuation acoustic path across Portals.
            if (volumes == null || portals == null || portals.Length == 0
                || listenerVolumeIndex < 0 || sourceVolumeIndex < 0
                || listenerVolumeIndex >= volumes.Length || sourceVolumeIndex >= volumes.Length)
            {
                var fallbackWalls = math.max(1, CountIntersectingObstacles(listenerPos, sourcePos, sameRoomObstacles));
                return BuildSolidWallOcclusion(fallbackWalls, baseReverbSend, reverbDecaySeconds, preset);
            }

            FindBestPortalPath(
                volumes.Length,
                portals,
                sourceVolumeIndex,
                listenerVolumeIndex,
                out var foundPath,
                out var totalLossDb,
                out var pathCutoffHz,
                out var hops,
                out var closedBarriers);

            if (!foundPath)
            {
                return BuildSolidWallOcclusion(1, baseReverbSend, reverbDecaySeconds, preset);
            }

            if (closedBarriers == 0)
            {
                // Connected entirely via Open or Broken portals!
                var openReverbSend = baseReverbSend * 0.88f;
                return new AudioOcclusionResult(
                    AudioPathKind.OpenPortal,
                    pathCutoffHz,
                    totalLossDb,
                    openReverbSend,
                    reverbDecaySeconds,
                    preset,
                    hops,
                    closedBarriersCrossed: 0);
            }

            // Crossed at least one Closed, Boarded, or Sealed portal -> Occluded ("in another room").
            var occludedReverbSend = baseReverbSend * math.pow(0.45f, closedBarriers);
            return new AudioOcclusionResult(
                AudioPathKind.Occluded,
                math.clamp(pathCutoffHz, MinOccludedCutoffHz, SingleWallOccludedCutoffHz),
                totalLossDb,
                occludedReverbSend,
                reverbDecaySeconds,
                preset,
                hops,
                closedBarriers);
        }

        /// <summary>
        /// Computes vertical upstairs/basement and horizontal binaural HRTF localization parameters
        /// (docs/08-audio-and-ui.md, 8.2).
        /// </summary>
        public static HrtfSpatialCue ComputeHrtfCue(
            float3 listenerPos,
            float3 listenerForward,
            float3 listenerRight,
            float3 sourcePos,
            bool monoAudio = false,
            bool listenerHasConcussion = false)
        {
            var delta = sourcePos - listenerPos;
            var dist = math.length(delta);
            if (dist < 1e-4f)
            {
                return new HrtfSpatialCue(
                    0f, 0f, VerticalElevationBand.SameFloor, 0f, 0f, 7400f, 0f, 0f);
            }

            var fwd = NormalizeFlatOrDefault(listenerForward, new float3(0f, 0f, 1f));
            var right = NormalizeFlatOrDefault(listenerRight, new float3(1f, 0f, 0f));

            var flatDelta = new float3(delta.x, 0f, delta.z);
            var flatLen = math.length(flatDelta);

            var azimuthRad = flatLen > 1e-4f
                ? math.atan2(math.dot(flatDelta, right), math.dot(flatDelta, fwd))
                : 0f;
            var azimuthDeg = math.degrees(azimuthRad);
            var elevationDeg = math.degrees(math.asin(math.clamp(delta.y / dist, -1f, 1f)));

            var band = delta.y >= StoreyElevationThresholdMetres
                ? VerticalElevationBand.Above
                : delta.y <= -StoreyElevationThresholdMetres
                    ? VerticalElevationBand.Below
                    : VerticalElevationBand.SameFloor;

            var pan = monoAudio ? 0f : math.clamp(math.sin(azimuthRad), -1f, 1f);
            if (!monoAudio && listenerHasConcussion)
            {
                // Body.HasConcussion blurs directional certainty without muting threat presence.
                pan *= 0.35f;
            }

            var itdMs = monoAudio ? 0f : math.abs(pan) * 0.66f;

            float pinnaNotchHz;
            float highShelfDb;
            float structureLowBoostDb;

            switch (band)
            {
                case VerticalElevationBand.Above:
                    pinnaNotchHz = 9600f;
                    highShelfDb = 2.0f;
                    structureLowBoostDb = 2.8f;
                    break;

                case VerticalElevationBand.Below:
                    pinnaNotchHz = 5400f;
                    highShelfDb = -3.5f;
                    structureLowBoostDb = 3.4f;
                    break;

                default:
                    pinnaNotchHz = 7400f + math.clamp(elevationDeg / 45f, -1f, 1f) * 900f;
                    highShelfDb = 0f;
                    structureLowBoostDb = 0f;
                    break;
            }

            return new HrtfSpatialCue(
                azimuthDeg,
                elevationDeg,
                band,
                pan,
                itdMs,
                pinnaNotchHz,
                highShelfDb,
                structureLowBoostDb);
        }

        /// <summary>
        /// Computes the weather hearing mix for <paramref name="weather"/>, matching
        /// <see cref="WeatherTable.HearingModifier"/> identically (docs/08-audio-and-ui.md, 8.3).
        /// </summary>
        public static WeatherAudioMix ForWeather(WeatherState weather)
        {
            var modifier = WeatherTable.HearingModifier(weather);

            float maskingBedDb;
            float noiseFloorSplDb;
            float lowPassHz;

            switch (weather)
            {
                case WeatherState.RiverFog:
                case WeatherState.FreezingFog:
                    // Still air: sound carries 1.25x and ambient masking drops to near-silence.
                    maskingBedDb = -36f;
                    noiseFloorSplDb = 20f;
                    lowPassHz = 19500f;
                    break;

                case WeatherState.Drizzle:
                    maskingBedDb = -20f;
                    noiseFloorSplDb = 27f;
                    lowPassHz = 13500f;
                    break;

                case WeatherState.Rain:
                    maskingBedDb = -13f;
                    noiseFloorSplDb = 31f;
                    lowPassHz = 10500f;
                    break;

                case WeatherState.Downpour:
                    maskingBedDb = -7f;
                    noiseFloorSplDb = 35f;
                    lowPassHz = 7800f;
                    break;

                case WeatherState.LightSnow:
                case WeatherState.WetSnow:
                    maskingBedDb = -22f;
                    noiseFloorSplDb = 25f;
                    lowPassHz = 11000f;
                    break;

                case WeatherState.HeavySnow:
                    maskingBedDb = -12f;
                    noiseFloorSplDb = 31f;
                    lowPassHz = 5600f;
                    break;

                case WeatherState.Blizzard:
                    // Blizzard smothers (0.35x): howling wind bed and heavy snow absorption.
                    maskingBedDb = -3.5f;
                    noiseFloorSplDb = 37f;
                    lowPassHz = 3200f;
                    break;

                default:
                    // ClearCool, Overcast, ColdSnap, ClearCold, OvercastCold.
                    maskingBedDb = -28f;
                    noiseFloorSplDb = 24f;
                    lowPassHz = 17500f;
                    break;
            }

            return new WeatherAudioMix(weather, modifier, maskingBedDb, noiseFloorSplDb, lowPassHz);
        }

        /// <summary>Infers an interior reverb zone archetype from a <see cref="ThermalVolume"/>.</summary>
        public static InteriorReverbPreset InferReverbPreset(ThermalVolume volume)
        {
            if (volume.IsOutdoors)
            {
                return InteriorReverbPreset.Outdoors;
            }

            if (volume.CubicMetres >= 900f)
            {
                return InteriorReverbPreset.TurbineHall;
            }

            if (volume.CubicMetres >= 340f)
            {
                return InteriorReverbPreset.ChurchNave;
            }

            if (volume.CubicMetres >= 165f)
            {
                return InteriorReverbPreset.Garage;
            }

            if (volume.CubicMetres <= 24f)
            {
                return InteriorReverbPreset.Bathroom;
            }

            if (volume.Insulation < 0.55f && volume.CubicMetres >= 90f)
            {
                return InteriorReverbPreset.Hallway;
            }

            return InteriorReverbPreset.SmallRoom;
        }

        /// <summary>Returns canonical wet send level and RT60 decay seconds for a reverb zone preset.</summary>
        public static void GetReverbParameters(
            InteriorReverbPreset preset, out float wetSendLinear, out float decaySeconds)
        {
            switch (preset)
            {
                case InteriorReverbPreset.Outdoors:
                    wetSendLinear = 0.06f;
                    decaySeconds = 0.25f;
                    break;

                case InteriorReverbPreset.Bathroom:
                    wetSendLinear = 0.38f;
                    decaySeconds = 0.85f;
                    break;

                case InteriorReverbPreset.SmallRoom:
                    wetSendLinear = 0.22f;
                    decaySeconds = 0.55f;
                    break;

                case InteriorReverbPreset.Hallway:
                    wetSendLinear = 0.34f;
                    decaySeconds = 1.15f;
                    break;

                case InteriorReverbPreset.Garage:
                    wetSendLinear = 0.42f;
                    decaySeconds = 1.65f;
                    break;

                case InteriorReverbPreset.ChurchNave:
                    wetSendLinear = 0.54f;
                    decaySeconds = 3.10f;
                    break;

                case InteriorReverbPreset.TurbineHall:
                    wetSendLinear = 0.72f;
                    decaySeconds = 4.85f;
                    break;

                default:
                    wetSendLinear = 0.20f;
                    decaySeconds = 0.50f;
                    break;
            }
        }

        /// <summary>Converts decibels to linear amplitude.</summary>
        public static float DbToLinear(float db) => math.pow(10f, db / 20f);

        /// <summary>Converts linear amplitude to decibels (clamped at -96 dB).</summary>
        public static float LinearToDb(float linear) =>
            linear <= 1.5849e-5f ? -96f : 20f * math.log10(linear);

        /// <summary>Acoustic loss and cutoff of a single <see cref="Portal"/> by its <see cref="PortalState"/>.</summary>
        public static void GetPortalAcousticCost(
            Portal portal,
            out float attenuationDb,
            out float lowPassCutoffHz,
            out bool countsAsClosedBarrier)
        {
            // Larger openings pass slightly more acoustic energy when open/broken.
            var areaBonusDb = portal.AreaSquareMetres > 2.2f ? 0.4f : 0f;

            switch (portal.State)
            {
                case PortalState.Broken:
                    attenuationDb = BrokenPortalAttenuationDb + areaBonusDb;
                    lowPassCutoffHz = 9500f;
                    countsAsClosedBarrier = false;
                    break;

                case PortalState.Open:
                    attenuationDb = OpenPortalAttenuationDb + areaBonusDb;
                    lowPassCutoffHz = 7200f;
                    countsAsClosedBarrier = false;
                    break;

                case PortalState.Closed:
                    attenuationDb = ClosedPortalAttenuationDb;
                    lowPassCutoffHz = SingleWallOccludedCutoffHz;
                    countsAsClosedBarrier = true;
                    break;

                case PortalState.Boarded:
                    attenuationDb = BoardedPortalAttenuationDb;
                    lowPassCutoffHz = BoardedPortalOccludedCutoffHz;
                    countsAsClosedBarrier = true;
                    break;

                default:
                    // PortalState.Sealed
                    attenuationDb = SealedWallAttenuationDb;
                    lowPassCutoffHz = SealedWallOccludedCutoffHz;
                    countsAsClosedBarrier = true;
                    break;
            }
        }

        private static void FindBestPortalPath(
            int volumeCount,
            Portal[] portals,
            int startVolume,
            int targetVolume,
            out bool found,
            out float lossDb,
            out float cutoffHz,
            out int hops,
            out int closedBarriers)
        {
            var n = math.min(volumeCount, MaxGraphVolumes);
            if (startVolume >= n || targetVolume >= n)
            {
                found = false;
                lossDb = SealedWallAttenuationDb;
                cutoffHz = SealedWallOccludedCutoffHz;
                hops = 0;
                closedBarriers = 1;
                return;
            }

            Span<float> bestCost = stackalloc float[n];
            Span<float> bestCutoff = stackalloc float[n];
            Span<int> bestHops = stackalloc int[n];
            Span<int> bestBarriers = stackalloc int[n];
            Span<byte> visited = stackalloc byte[n];

            for (var i = 0; i < n; i++)
            {
                bestCost[i] = float.MaxValue;
                bestCutoff[i] = DirectCutoffHz;
                bestHops[i] = 0;
                bestBarriers[i] = 0;
                visited[i] = 0;
            }

            bestCost[startVolume] = 0f;

            for (var iter = 0; iter < n; iter++)
            {
                var u = -1;
                var minCost = float.MaxValue;
                for (var i = 0; i < n; i++)
                {
                    if (visited[i] == 0 && bestCost[i] < minCost)
                    {
                        minCost = bestCost[i];
                        u = i;
                    }
                }

                if (u < 0 || u == targetVolume)
                {
                    break;
                }

                visited[u] = 1;

                for (var p = 0; p < portals.Length; p++)
                {
                    var portal = portals[p];
                    var v = -1;
                    if (portal.VolumeA == u)
                    {
                        v = portal.VolumeB;
                    }
                    else if (portal.VolumeB == u)
                    {
                        v = portal.VolumeA;
                    }

                    if (v < 0 || v >= n || visited[v] != 0)
                    {
                        continue;
                    }

                    GetPortalAcousticCost(portal, out var stepAttenDb, out var stepCutoffHz, out var isBarrier);
                    var stepCost = -stepAttenDb; // positive dB loss for Dijkstra minimization
                    var candidateCost = bestCost[u] + stepCost;

                    if (candidateCost < bestCost[v])
                    {
                        bestCost[v] = candidateCost;
                        var nextBarriers = bestBarriers[u] + (isBarrier ? 1 : 0);
                        // Compounding walls progressively darken the low-pass cutoff.
                        var compoundedCutoff = math.min(bestCutoff[u], stepCutoffHz);
                        if (isBarrier && bestBarriers[u] > 0)
                        {
                            compoundedCutoff *= 0.72f;
                        }

                        bestCutoff[v] = math.max(MinOccludedCutoffHz, compoundedCutoff);
                        bestHops[v] = bestHops[u] + 1;
                        bestBarriers[v] = nextBarriers;
                    }
                }
            }

            if (bestCost[targetVolume] >= float.MaxValue * 0.5f)
            {
                found = false;
                lossDb = SealedWallAttenuationDb;
                cutoffHz = SealedWallOccludedCutoffHz;
                hops = 0;
                closedBarriers = 1;
                return;
            }

            found = true;
            lossDb = -bestCost[targetVolume];
            cutoffHz = bestCutoff[targetVolume];
            hops = bestHops[targetVolume];
            closedBarriers = bestBarriers[targetVolume];
        }

        private static AudioOcclusionResult BuildSolidWallOcclusion(
            int wallCount,
            float baseReverbSend,
            float reverbDecaySeconds,
            InteriorReverbPreset preset)
        {
            var barriers = math.max(1, wallCount);
            var lossDb = SealedWallAttenuationDb - (barriers - 1) * 9.0f;
            var cutoff = math.max(MinOccludedCutoffHz, SealedWallOccludedCutoffHz * math.pow(0.75f, barriers - 1));
            var reverbSend = baseReverbSend * math.pow(0.40f, barriers);

            return new AudioOcclusionResult(
                AudioPathKind.Occluded,
                cutoff,
                lossDb,
                reverbSend,
                reverbDecaySeconds,
                preset,
                portalHops: 0,
                closedBarriersCrossed: barriers);
        }

        private static ThermalVolume GetSafeVolume(ThermalVolume[] volumes, int index)
        {
            if (volumes == null || index < 0 || index >= volumes.Length)
            {
                return new ThermalVolume { IsOutdoors = true, CubicMetres = 1_000_000f, WindExposure = 1f };
            }

            return volumes[index];
        }

        private static bool HasIntersectingObstacle(float3 a, float3 b, OccluderBox[] obstacles) =>
            CountIntersectingObstacles(a, b, obstacles) > 0;

        private static int CountIntersectingObstacles(float3 a, float3 b, OccluderBox[] obstacles)
        {
            if (obstacles == null || obstacles.Length == 0)
            {
                return 0;
            }

            var hits = 0;
            for (var i = 0; i < obstacles.Length; i++)
            {
                if (obstacles[i].IntersectsSegment(a, b))
                {
                    hits++;
                }
            }

            return hits;
        }

        private static float3 NormalizeFlatOrDefault(float3 v, float3 fallback)
        {
            var flat = new float3(v.x, 0f, v.z);
            var len = math.length(flat);
            return len > 1e-4f ? flat / len : fallback;
        }
    }
}
