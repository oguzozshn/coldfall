using System;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The ten condition-driven audio mix snapshot states of docs/08-audio-and-ui.md, 8.4.
    /// In a no-HUD game, the audio mix reports the body.
    /// </summary>
    [Flags]
    public enum AudioMixSnapshotFlags : ushort
    {
        Neutral = 0,
        Exertion = 1 << 0,
        Cold = 1 << 1,
        ModerateHypothermia = 1 << 2,
        SevereHypothermia = 1 << 3,
        Bleeding = 1 << 4,
        Fever = 1 << 5,
        Grappled = 1 << 6,
        Pain = 1 << 7,
        Indoors = 1 << 8,
    }

    /// <summary>
    /// Blended audio bus parameters computed from the player's physiological and spatial state
    /// (docs/08-audio-and-ui.md, 8.4).
    /// </summary>
    public readonly struct AudioMixSnapshotResult
    {
        public AudioMixSnapshotFlags ActiveFlags { get; }
        public float WorldAmbienceGainDb { get; }
        public float WeatherWindGainDb { get; }
        public float ThreatBusGainDb { get; }
        public float ThreatBusLinearGain { get; }
        public float OwnBreathingGainDb { get; }
        public float BreathingCadenceMultiplier { get; }
        public float HeartbeatLevel01 { get; }
        public float HeartbeatBpm { get; }
        public float FeverTinnitusLevel01 { get; }
        public float MasterLowPassCutoffHz { get; }
        public float ReverbDecayMultiplier { get; }
        public bool IsParadoxicalWarmthCalmActive { get; }

        public AudioMixSnapshotResult(
            AudioMixSnapshotFlags activeFlags,
            float worldAmbienceGainDb,
            float weatherWindGainDb,
            float threatBusGainDb,
            float ownBreathingGainDb,
            float breathingCadenceMultiplier,
            float heartbeatLevel01,
            float heartbeatBpm,
            float feverTinnitusLevel01,
            float masterLowPassCutoffHz,
            float reverbDecayMultiplier,
            bool isParadoxicalWarmthCalmActive)
        {
            ActiveFlags = activeFlags;
            WorldAmbienceGainDb = worldAmbienceGainDb;
            WeatherWindGainDb = weatherWindGainDb;
            ThreatBusGainDb = threatBusGainDb;
            ThreatBusLinearGain = AudioOcclusionModel.DbToLinear(threatBusGainDb);
            OwnBreathingGainDb = ownBreathingGainDb;
            BreathingCadenceMultiplier = breathingCadenceMultiplier;
            HeartbeatLevel01 = heartbeatLevel01;
            HeartbeatBpm = heartbeatBpm;
            FeverTinnitusLevel01 = feverTinnitusLevel01;
            MasterLowPassCutoffHz = masterLowPassCutoffHz;
            ReverbDecayMultiplier = reverbDecayMultiplier;
            IsParadoxicalWarmthCalmActive = isParadoxicalWarmthCalmActive;
        }
    }

    /// <summary>
    /// Evaluates the ten condition-blended audio mix states of docs/08-audio-and-ui.md, 8.4.
    /// <para>
    /// <b>Hard architectural law (docs/08, 8.4):</b> <i>"no mix state may remove a threat cue.
    /// Even the severe-hypothermia calm keeps zombie footsteps and the ALERT breath audible, at
    /// reduced level. The mix lies about comfort, never about danger."</i>
    /// </para>
    /// </summary>
    public static class AudioMixStateModel
    {
        /// <summary>
        /// Minimum allowed gain on the threat bus (-9.5 dB => ~0.335x linear amplitude), guaranteeing
        /// zombie footsteps and the ALERT breath-catch remain audible in every mix state!
        /// </summary>
        public const float MinThreatBusGainFloorDb = -9.5f;

        /// <summary>Minimum allowed low-pass cutoff on the threat bus so ALERT high-frequency catch is never erased.</summary>
        public const float MinMasterLowPassFloorHz = 1350f;

        public static AudioMixSnapshotResult Evaluate(
            float coreCelsius,
            float staminaNormalized01,
            float bleedPerHour,
            float bloodPercent,
            bool hasFever,
            bool isGrappled,
            float pain0To100,
            bool isIndoors)
        {
            var flags = AudioMixSnapshotFlags.Neutral;
            var worldDb = 0f;
            var windDb = isIndoors ? -12f : 0f;
            var threatDb = 0f;
            var breathDb = -14f;
            var breathCadence = 1.0f;
            var heartbeat01 = 0f;
            var heartbeatBpm = 68f;
            var tinnitus01 = 0f;
            var lowPassHz = 22000f;
            var reverbMult = isIndoors ? 1.25f : 1.0f;
            var paradoxicalCalm = false;

            if (isIndoors)
            {
                flags |= AudioMixSnapshotFlags.Indoors;
            }

            // 1. Exertion: stamina below 40% -> breathing forward & loud, world ducked 3 dB, heartbeat in.
            if (staminaNormalized01 < 0.40f)
            {
                flags |= AudioMixSnapshotFlags.Exertion;
                var t = math.saturate((0.40f - staminaNormalized01) / 0.40f);
                worldDb -= 3.0f * t;
                breathDb = math.max(breathDb, math.lerp(-6f, 0f, t));
                breathCadence = math.max(breathCadence, math.lerp(1.25f, 1.85f, t));
                heartbeat01 = math.max(heartbeat01, 0.35f + 0.35f * t);
                heartbeatBpm = math.max(heartbeatBpm, math.lerp(110f, 152f, t));
            }

            // 2. Cold / Moderate hypothermia / Severe hypothermia (paradoxical calm).
            if (coreCelsius >= 28.0f && coreCelsius < 31.0f)
            {
                // SEVERE HYPOTHERMIA (28-31 C): Calm. Wind recedes, reverb lengthens, breathing slows.
                flags |= AudioMixSnapshotFlags.SevereHypothermia;
                paradoxicalCalm = true;
                windDb -= 16f;
                worldDb -= 7f;
                threatDb -= 5.5f; // Reduced level, NEVER removed!
                breathDb = -10f;
                breathCadence = 0.55f; // Breathing slows dangerously
                reverbMult *= 1.85f;   // Reverb lengthens
                lowPassHz = math.min(lowPassHz, 2600f);
            }
            else if (coreCelsius >= 31.0f && coreCelsius < 33.0f)
            {
                // MODERATE HYPOTHERMIA (31-33 C): Heavy low-pass, world distant, own body loud.
                flags |= AudioMixSnapshotFlags.ModerateHypothermia;
                worldDb -= 8.5f;
                windDb -= 4f;
                threatDb -= 4.0f;
                breathDb = math.max(breathDb, -3.5f);
                lowPassHz = math.min(lowPassHz, 1650f);
            }
            else if (coreCelsius >= 33.0f && coreCelsius < 35.0f)
            {
                // COLD / MILD HYPOTHERMIA (33-35 C): Shivering breath, slight HF roll-off, teeth chatter.
                flags |= AudioMixSnapshotFlags.Cold;
                breathDb = math.max(breathDb, -6.5f);
                breathCadence = math.max(breathCadence, 1.20f);
                lowPassHz = math.min(lowPassHz, 9200f);
            }

            // 3. Bleeding: heartbeat prominent, pitch/BPM rising with blood loss.
            if (bleedPerHour > 2f)
            {
                flags |= AudioMixSnapshotFlags.Bleeding;
                var lossFactor = math.saturate((100f - bloodPercent) / 70f);
                heartbeat01 = math.max(heartbeat01, math.clamp(0.45f + lossFactor * 0.55f, 0.45f, 1f));
                heartbeatBpm = math.max(heartbeatBpm, math.lerp(96f, 168f, lossFactor));
                worldDb -= 2.0f * lossFactor;
            }

            // 4. Fever: dull pressure, slight pitch instability, tinnitus bed.
            if (hasFever)
            {
                flags |= AudioMixSnapshotFlags.Fever;
                tinnitus01 = 0.42f;
                lowPassHz = math.min(lowPassHz, 6400f);
                worldDb -= 2.0f;
            }

            // 5. Pain above 60: transients softened, own breathing irregular.
            if (pain0To100 > 60f)
            {
                flags |= AudioMixSnapshotFlags.Pain;
                var p = math.saturate((pain0To100 - 60f) / 40f);
                lowPassHz = math.min(lowPassHz, math.lerp(7500f, 3800f, p));
                breathDb = math.max(breathDb, -5f);
            }

            // 6. Grappled: everything else cut hard, close wet threat detail forward!
            if (isGrappled)
            {
                flags |= AudioMixSnapshotFlags.Grappled;
                worldDb -= 18f;
                windDb -= 18f;
                threatDb = 2.5f; // Close wet grapple detail dominates!
                breathDb = 0f;
                heartbeat01 = math.max(heartbeat01, 0.85f);
            }

            // Hard safety clamp: NO mix state may silence or erase threat cues!
            threatDb = math.max(MinThreatBusGainFloorDb, threatDb);
            lowPassHz = math.max(MinMasterLowPassFloorHz, lowPassHz);

            return new AudioMixSnapshotResult(
                flags,
                worldDb,
                windDb,
                threatDb,
                breathDb,
                breathCadence,
                heartbeat01,
                heartbeatBpm,
                tinnitus01,
                lowPassHz,
                reverbMult,
                paradoxicalCalm);
        }
    }
}
