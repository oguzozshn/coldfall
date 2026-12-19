using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The freezing threshold of docs/04-zombies-and-combat.md, 4.2 — the <b>only</b>
    /// environmental modifier on zombie behaviour.
    /// <para>
    /// There is no continuous temperature-to-metabolism curve anywhere in the game: a zombie in a
    /// 22 degC heated kitchen and a zombie in a 4 degC autumn drizzle behave identically (M2 exit
    /// criterion 6). Only ambient air at or below -15 degC, or an outdoor blizzard, stiffens them,
    /// interpolating smoothly over sixty seconds.
    /// </para>
    /// </summary>
    public struct ZombieFreezing
    {
        /// <summary>Ambient temperature at or below which zombies stiffen, in Celsius.</summary>
        public const float ThresholdCelsius = -15f;

        /// <summary>Game seconds to transition fully between Normal and Stiffened.</summary>
        public const float TransitionSeconds = 60f;

        /// <summary>Normal pursuit speed in metres per second. Docs/04, 4.2.</summary>
        public const float NormalPursuitSpeed = 3.2f;

        /// <summary>Stiffened pursuit speed in metres per second. Docs/04, 4.2.</summary>
        public const float StiffenedPursuitSpeed = 1.8f;

        /// <summary>Normal hearing multiplier. Docs/04, 4.2.</summary>
        public const float NormalHearingMultiplier = 1.0f;

        /// <summary>Stiffened hearing multiplier. Docs/04, 4.2.</summary>
        public const float StiffenedHearingMultiplier = 0.5f;

        /// <summary>Normal Alert reaction delay in seconds. Docs/04, 4.2.</summary>
        public const float NormalReactionDelaySeconds = 0.4f;

        /// <summary>Stiffened Alert reaction delay in seconds. Docs/04, 4.2.</summary>
        public const float StiffenedReactionDelaySeconds = 1.4f;

        /// <summary>Normal grapple strength multiplier. Docs/04, 4.2.</summary>
        public const float NormalGrappleStrength = 1.0f;

        /// <summary>Stiffened grapple strength multiplier. Docs/04, 4.2.</summary>
        public const float StiffenedGrappleStrength = 0.7f;

        /// <summary>Normal grapple break-out window in seconds. Docs/04, 4.7.</summary>
        public const float NormalBreakOutWindowSeconds = 0.9f;

        /// <summary>Stiffened grapple break-out window in seconds. Docs/04, 4.7 and M2 criterion 5.</summary>
        public const float StiffenedBreakOutWindowSeconds = 2.2f;

        /// <summary>Seconds to rise from a knockdown when normal.</summary>
        public const float NormalRiseSeconds = 1.1f;

        /// <summary>Seconds to rise from a knockdown when stiffened.</summary>
        public const float StiffenedRiseSeconds = 2.8f;

        /// <summary>Current stiffness blend, 0 (Normal) to 1 (Stiffened).</summary>
        public float Stiffness { get; private set; }

        /// <summary>True once at least half-way into the Stiffened state.</summary>
        public bool IsStiffened => Stiffness >= 0.5f;

        /// <summary>Pursuit speed before variant scaling, in metres per second.</summary>
        public float PursuitSpeed => math.lerp(NormalPursuitSpeed, StiffenedPursuitSpeed, Stiffness);

        /// <summary>Hearing multiplier before variant scaling.</summary>
        public float HearingMultiplier =>
            math.lerp(NormalHearingMultiplier, StiffenedHearingMultiplier, Stiffness);

        /// <summary>Alert reaction delay before variant scaling, in seconds.</summary>
        public float ReactionDelaySeconds =>
            math.lerp(NormalReactionDelaySeconds, StiffenedReactionDelaySeconds, Stiffness);

        /// <summary>Grapple strength multiplier.</summary>
        public float GrappleStrength =>
            math.lerp(NormalGrappleStrength, StiffenedGrappleStrength, Stiffness);

        /// <summary>Player grapple break-out window in seconds.</summary>
        public float BreakOutWindowSeconds =>
            math.lerp(NormalBreakOutWindowSeconds, StiffenedBreakOutWindowSeconds, Stiffness);

        /// <summary>Time required to stand back up after being knocked down, in seconds.</summary>
        public float RiseSeconds => math.lerp(NormalRiseSeconds, StiffenedRiseSeconds, Stiffness);

        /// <summary>
        /// True if the local environment triggers stiffening.
        /// <para>
        /// Indoors shields an agent from driven snow and wind (so a blizzard at -6 degC no longer
        /// stiffens them once they follow the player inside), but does <b>not</b> lift stiffening
        /// if the room itself is at or below -15 degC on a deep winter night.
        /// </para>
        /// </summary>
        public static bool ShouldStiffen(float ambientCelsius, WeatherState weather, bool isIndoors)
        {
            if (ambientCelsius <= ThresholdCelsius)
            {
                return true;
            }

            return !isIndoors && weather == WeatherState.Blizzard;
        }

        /// <summary>
        /// Advances the 60-second transition towards Normal or Stiffened.
        /// </summary>
        /// <param name="gameSeconds">Elapsed time in seconds.</param>
        /// <param name="ambientCelsius">Local air temperature at the agent's position.</param>
        /// <param name="weather">Current valley weather state.</param>
        /// <param name="isIndoors">True if the agent is inside an enclosed room.</param>
        /// <param name="immuneToStiffening">True for a recently turned Fresh variant.</param>
        public void Step(
            double gameSeconds,
            float ambientCelsius,
            WeatherState weather,
            bool isIndoors,
            bool immuneToStiffening = false)
        {
            if (gameSeconds <= 0d)
            {
                return;
            }

            if (immuneToStiffening)
            {
                Stiffness = 0f;
                return;
            }

            var target = ShouldStiffen(ambientCelsius, weather, isIndoors) ? 1f : 0f;
            var maxDelta = (float)(gameSeconds / TransitionSeconds);

            if (Stiffness < target)
            {
                Stiffness = math.min(target, Stiffness + maxDelta);
            }
            else if (Stiffness > target)
            {
                Stiffness = math.max(target, Stiffness - maxDelta);
            }
        }

        /// <summary>Sets stiffness directly, for loading or spawning in deep winter.</summary>
        public void SetImmediate(float stiffness)
        {
            Stiffness = math.clamp(stiffness, 0f, 1f);
        }
    }
}
