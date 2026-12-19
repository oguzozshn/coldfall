using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// An axis-aligned solid box that blocks sound or line of sight.
    /// <para>
    /// Kept as a plain value in <c>Coldfall.Sim</c> so the Burst perception job and the edit-mode
    /// tests can trace through walls and floors without touching Unity's physics scene.
    /// </para>
    /// </summary>
    public struct OccluderBox
    {
        /// <summary>Minimum corner in world metres.</summary>
        public float3 Min;

        /// <summary>Maximum corner in world metres.</summary>
        public float3 Max;

        /// <summary>Creates a box from minimum and maximum corners.</summary>
        public OccluderBox(float3 min, float3 max)
        {
            Min = math.min(min, max);
            Max = math.max(min, max);
        }

        /// <summary>Creates a box from centre and full size.</summary>
        public static OccluderBox FromCentreAndSize(float3 centre, float3 size)
        {
            var halfSize = math.abs(size) * 0.5f;
            return new OccluderBox(centre - halfSize, centre + halfSize);
        }

        /// <summary>True if the closed segment from <paramref name="a"/> to <paramref name="b"/> crosses this box.</summary>
        public bool IntersectsSegment(float3 a, float3 b)
        {
            var delta = b - a;
            var tMin = 0f;
            var tMax = 1f;

            if (!ClipAxis(a.x, delta.x, Min.x, Max.x, ref tMin, ref tMax))
            {
                return false;
            }

            if (!ClipAxis(a.y, delta.y, Min.y, Max.y, ref tMin, ref tMax))
            {
                return false;
            }

            return ClipAxis(a.z, delta.z, Min.z, Max.z, ref tMin, ref tMax);
        }

        private static bool ClipAxis(
            float origin, float direction, float min, float max, ref float tMin, ref float tMax)
        {
            if (math.abs(direction) < 1e-6f)
            {
                return origin >= min && origin <= max;
            }

            var inv = 1f / direction;
            var t1 = (min - origin) * inv;
            var t2 = (max - origin) * inv;

            if (t1 > t2)
            {
                var swap = t1;
                t1 = t2;
                t2 = swap;
            }

            if (t1 > tMin)
            {
                tMin = t1;
            }

            if (t2 < tMax)
            {
                tMax = t2;
            }

            return tMin <= tMax;
        }
    }

    /// <summary>
    /// What a potential visual target looks like to the sight check of docs/04, 4.3.
    /// </summary>
    public struct SightStimulus
    {
        /// <summary>World position of the target.</summary>
        public float3 Position;

        /// <summary>Ambient light on the target, 0 in pitch dark to 1 in daylight.</summary>
        public float LightLevel;

        /// <summary>Current horizontal speed in metres per second.</summary>
        public float SpeedMetresPerSecond;

        /// <summary>True while crouched.</summary>
        public bool IsCrouching;

        /// <summary>True while carrying a lit torch or flashlight.</summary>
        public bool FlashlightOn;
    }

    /// <summary>
    /// The secondary sense from docs/04-zombies-and-combat.md, 4.3: a 130-degree horizontal cone
    /// scaled by light, motion, stance, weather visibility and whether the target switched a
    /// flashlight on.
    /// </summary>
    public static class SightPerception
    {
        /// <summary>Full horizontal field of view in degrees. Docs/04, 4.3.</summary>
        public const float ConeDegrees = 130f;

        /// <summary>Furthest an unlit person can be picked out in clear daylight, in metres.</summary>
        public const float DaylightStandingRange = 42f;

        /// <summary>Extra distance a lit flashlight gives away, in metres.</summary>
        public const float FlashlightBeaconBonus = 28f;

        private static readonly float CosHalfCone = math.cos(math.radians(ConeDegrees * 0.5f));

        /// <summary>
        /// Maximum distance at which <paramref name="stimulus"/> can be seen under the current
        /// weather visibility.
        /// <para>
        /// Docs/04, 4.3 fixes one anchor point explicitly: a still, crouched character in
        /// darkness is invisible beyond six metres. Everything else scales smoothly from there up
        /// to daylight and weather visibility, with a flashlight acting as a beacon.
        /// </para>
        /// </summary>
        public static float EffectiveRange(
            SightStimulus stimulus, float weatherVisibilityMetres, float sightMultiplier = 1f)
        {
            if (weatherVisibilityMetres <= 0f || sightMultiplier <= 0f)
            {
                return 0f;
            }

            var light = math.clamp(stimulus.LightLevel, 0f, 1f);

            // In the dark the eye still catches a silhouette within a few paces; daylight opens
            // the full range.
            var lightFactor = math.lerp(0.20f, 1f, light);

            var stanceFactor = stimulus.IsCrouching ? 0.60f : 1f;

            // Motion breaks camouflage. At rest this is 1; sprinting adds roughly 35%.
            var motion = math.clamp(stimulus.SpeedMetresPerSecond / 4.6f, 0f, 1f);
            var motionFactor = math.lerp(1f, 1.35f, motion);

            // At light = 0, crouched, speed = 0: 42 * 0.20 * 0.60 * 1.0 = 5.04 m (strictly <= 6 m).
            var range = DaylightStandingRange * lightFactor * stanceFactor * motionFactor;

            if (stimulus.FlashlightOn)
            {
                // A torch in the dark defeats darkness and crouching alike: they see the beam, not
                // the posture behind it.
                range = math.max(range, DaylightStandingRange * 0.75f) + FlashlightBeaconBonus;
            }

            range *= sightMultiplier;

            // Weather visibility is a hard physical ceiling: even a torch disappears in a fifteen-
            // metre whiteout, though its glow carries slightly further than an unlit coat.
            var weatherCap = stimulus.FlashlightOn
                ? weatherVisibilityMetres * 1.25f
                : weatherVisibilityMetres;

            return math.min(range, weatherCap);
        }

        /// <summary>
        /// True if an observer at <paramref name="observerPosition"/> facing
        /// <paramref name="observerForward"/> can see <paramref name="stimulus"/>.
        /// </summary>
        public static bool CanSee(
            float3 observerPosition, float3 observerForward, SightStimulus stimulus,
            float weatherVisibilityMetres, OccluderBox[] occluders = null, float sightMultiplier = 1f)
        {
            var toTarget = stimulus.Position - observerPosition;
            var distance = math.length(toTarget);

            var maxRange = EffectiveRange(stimulus, weatherVisibilityMetres, sightMultiplier);
            if (distance > maxRange)
            {
                return false;
            }

            if (distance > 0.05f)
            {
                var flatForward = new float2(observerForward.x, observerForward.z);
                var flatToTarget = new float2(toTarget.x, toTarget.z);

                var forwardLen = math.length(flatForward);
                var targetLen = math.length(flatToTarget);

                if (forwardLen > 1e-4f && targetLen > 1e-4f)
                {
                    var cosAngle = math.dot(flatForward / forwardLen, flatToTarget / targetLen);
                    if (cosAngle < CosHalfCone)
                    {
                        return false;
                    }
                }
            }

            if (occluders != null)
            {
                for (var i = 0; i < occluders.Length; i++)
                {
                    if (occluders[i].IntersectsSegment(observerPosition, stimulus.Position))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }
}
