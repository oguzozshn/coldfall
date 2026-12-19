using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// One live listener handed to <see cref="ZombiePerceptionJob"/>.
    /// </summary>
    public struct PerceptionListener
    {
        /// <summary>Where the listener is standing.</summary>
        public float3 Position;

        /// <summary>
        /// Hearing multiplier from the freezing threshold and variant (1.0 normal, 0.5 stiffened).
        /// </summary>
        public float HearingMultiplier;

        /// <summary>
        /// Non-zero deterministic seed for this listener on this tick, so positional estimation
        /// error is reproducible across runs and frame rates.
        /// </summary>
        public uint RandomSeed;
    }

    /// <summary>
    /// What one listener made of the active noises on a perception step.
    /// <para>
    /// Deliberately carries only the estimated position and never the true source: an AI state
    /// machine consuming this struct cannot accidentally cheat and path to the player's exact
    /// coordinates.
    /// </para>
    /// </summary>
    public struct HeardStimulus
    {
        /// <summary>Non-zero when at least one active noise reached this listener.</summary>
        public byte Heard;

        /// <summary>Where the listener believes the sound came from (ground-plane error applied).</summary>
        public float3 EstimatedPosition;

        /// <summary>What kind of noise won the listener's attention.</summary>
        public NoiseType Type;

        /// <summary>How far inside the attenuated radius the listener stood, in metres.</summary>
        public float MarginMetres;

        /// <summary>Timestamp of the winning noise event, in game seconds.</summary>
        public double EventGameTime;

        /// <summary>True when <see cref="Heard"/> is non-zero.</summary>
        public bool WasHeard => Heard != 0;
    }

    /// <summary>
    /// The Burst parallel hearing job of docs/09-technical-architecture.md, 9.2: checks every
    /// live agent against every active noise event, attenuating through walls and weather, and
    /// writes an imprecise investigate target per agent.
    /// </summary>
    [BurstCompile]
    public struct ZombiePerceptionJob : IJobParallelFor
    {
        /// <summary>Every live listener.</summary>
        [ReadOnly] public NativeArray<PerceptionListener> Listeners;

        /// <summary>Active noise events copied from <see cref="NoiseBuffer"/>.</summary>
        [ReadOnly] public NativeArray<NoiseEvent> Events;

        /// <summary>How many entries in <see cref="Events"/> are valid on this step.</summary>
        public int ActiveEventCount;

        /// <summary>Solid wall and closed-portal boxes that each remove 60% of remaining radius.</summary>
        [ReadOnly] public NativeArray<OccluderBox> Walls;

        /// <summary>Current weather hearing modifier from <see cref="WeatherTable.HearingModifier"/>.</summary>
        public float WeatherModifier;

        /// <summary>Current game time in seconds.</summary>
        public double Now;

        /// <summary>Positional error per metre of distance.</summary>
        public float ErrorPerMetre;

        /// <summary>One result per listener.</summary>
        [WriteOnly] public NativeArray<HeardStimulus> Results;

        /// <summary>Evaluates hearing for listener <paramref name="index"/>.</summary>
        public void Execute(int index)
        {
            var listener = Listeners[index];
            var bestMargin = 0f;
            var bestIndex = -1;

            var count = ActiveEventCount < Events.Length ? ActiveEventCount : Events.Length;

            for (var i = 0; i < count; i++)
            {
                var candidate = Events[i];
                if (Now - candidate.GameTime > NoiseBuffer.RetentionSeconds)
                {
                    continue;
                }

                var wallsBetween = CountWalls(listener.Position, candidate.Position);
                var effective = NoiseBuffer.EffectiveRadius(
                    candidate.Radius,
                    wallsBetween,
                    WeatherModifier,
                    listener.HearingMultiplier);

                var distance = math.distance(listener.Position, candidate.Position);
                var margin = effective - distance;

                if (margin <= 0f || margin <= bestMargin)
                {
                    continue;
                }

                bestMargin = margin;
                bestIndex = i;
            }

            if (bestIndex < 0)
            {
                Results[index] = default;
                return;
            }

            var winning = Events[bestIndex];
            var seed = listener.RandomSeed == 0u ? (uint)(index + 1) * 0x9E3779B9u : listener.RandomSeed;
            // Mix the event index in so distinct noises heard on the same tick do not share an angle.
            seed ^= (uint)(bestIndex + 1) * 0x85EBCA6Bu;
            if (seed == 0u)
            {
                seed = 1u;
            }

            var random = new Random(seed);
            var estimate = NoiseBuffer.EstimateSource(
                listener.Position, winning.Position, ref random, ErrorPerMetre);

            Results[index] = new HeardStimulus
            {
                Heard = 1,
                EstimatedPosition = estimate,
                Type = winning.Type,
                MarginMetres = bestMargin,
                EventGameTime = winning.GameTime,
            };
        }

        private int CountWalls(float3 from, float3 to)
        {
            var hitCount = 0;
            for (var w = 0; w < Walls.Length; w++)
            {
                if (Walls[w].IntersectsSegment(from, to))
                {
                    hitCount++;
                }
            }

            return hitCount;
        }
    }

    /// <summary>
    /// Managed entry point for <see cref="ZombiePerceptionJob"/>, mirroring
    /// <see cref="ThermalDiffusion"/> for unit tests and callers holding plain arrays.
    /// </summary>
    public static class ZombiePerception
    {
        /// <summary>Default positional error per metre of distance.</summary>
        public const float DefaultErrorPerMetre = 0.18f;

        /// <summary>
        /// Runs the Burst hearing job over <paramref name="listeners"/> against
        /// <paramref name="buffer"/> and writes into <paramref name="results"/>.
        /// </summary>
        public static void Step(
            NoiseBuffer buffer,
            PerceptionListener[] listeners,
            OccluderBox[] walls,
            float weatherModifier,
            double now,
            HeardStimulus[] results,
            float errorPerMetre = DefaultErrorPerMetre)
        {
            if (buffer == null || listeners == null || results == null || listeners.Length == 0)
            {
                return;
            }

            walls ??= System.Array.Empty<OccluderBox>();

            var nativeListeners = new NativeArray<PerceptionListener>(listeners, Allocator.TempJob);
            var nativeEvents = new NativeArray<NoiseEvent>(
                math.max(1, buffer.Count), Allocator.TempJob);
            var nativeWalls = new NativeArray<OccluderBox>(walls, Allocator.TempJob);
            var nativeResults = new NativeArray<HeardStimulus>(listeners.Length, Allocator.TempJob);

            try
            {
                var activeCount = buffer.CopyActive(nativeEvents, now);

                new ZombiePerceptionJob
                {
                    Listeners = nativeListeners,
                    Events = nativeEvents,
                    ActiveEventCount = activeCount,
                    Walls = nativeWalls,
                    WeatherModifier = weatherModifier,
                    Now = now,
                    ErrorPerMetre = errorPerMetre,
                    Results = nativeResults,
                }.Schedule(listeners.Length, 16).Complete();

                for (var i = 0; i < listeners.Length && i < results.Length; i++)
                {
                    results[i] = nativeResults[i];
                }
            }
            finally
            {
                nativeListeners.Dispose();
                nativeEvents.Dispose();
                nativeWalls.Dispose();
                nativeResults.Dispose();
            }
        }
    }
}
