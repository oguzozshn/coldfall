using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Distance-based AI tick cadence from docs/09-technical-architecture.md, 9.8.
    /// </summary>
    public enum AgentLodTier : byte
    {
        /// <summary>0-20 m: AI ticks every frame, full rig.</summary>
        EveryFrame = 0,

        /// <summary>20-45 m: AI ticks every 3rd frame, reduced bones.</summary>
        EveryThirdFrame = 1,

        /// <summary>45-90 m: AI ticks every 10th frame, LOD2, no IK.</summary>
        EveryTenthFrame = 2,

        /// <summary>Beyond 90 m: dematerialised to meta-simulation count only.</summary>
        MetaSimOnly = 3,
    }

    /// <summary>
    /// Zero-allocation persistent-buffer Burst scheduler for up to 120 live zombie agents
    /// (docs/09-technical-architecture.md, 9.8 and docs/10-roadmap.md M2 exit criterion 8).
    /// <para>
    /// Pre-allocates every native buffer at construction so steady-state frame stepping across
    /// 120 agents allocates <b>0 bytes</b> on the managed heap and runs a single batched
    /// <see cref="ZombiePerceptionJob"/> per step.
    /// </para>
    /// </summary>
    public sealed class ZombieBatchSimulator : IDisposable
    {
        /// <summary>Outer radius of every-frame full-rig AI ticking, in metres. Docs/09, 9.8.</summary>
        public const float FullRateDistanceMetres = 20f;

        /// <summary>Outer radius of every-3rd-frame AI ticking, in metres. Docs/09, 9.8.</summary>
        public const float ThirdRateDistanceMetres = 45f;

        /// <summary>Outer radius of live agents before dematerialising to meta-sim, in metres. Docs/09, 9.8.</summary>
        public const float MaxLiveDistanceMetres = 90f;

        private NativeArray<PerceptionListener> _listeners;
        private NativeArray<NoiseEvent> _events;
        private NativeArray<OccluderBox> _walls;
        private NativeArray<HeardStimulus> _results;
        private int _wallCount;
        private uint _frameIndex;
        private bool _disposed;

        /// <summary>Maximum agents this batch simulator can hold (120 by default).</summary>
        public int MaxAgents { get; }

        /// <summary>Creates a zero-allocation batch simulator.</summary>
        public ZombieBatchSimulator(int maxAgents = HordeMetaSim.MaxLiveAgents, int maxWalls = 512, int maxEvents = 256)
        {
            MaxAgents = math.max(1, maxAgents);
            _listeners = new NativeArray<PerceptionListener>(MaxAgents, Allocator.Persistent);
            _results = new NativeArray<HeardStimulus>(MaxAgents, Allocator.Persistent);
            _events = new NativeArray<NoiseEvent>(math.max(1, maxEvents), Allocator.Persistent);
            _walls = new NativeArray<OccluderBox>(math.max(1, maxWalls), Allocator.Persistent);
        }

        /// <summary>
        /// Distance tier for an agent at <paramref name="distanceMetres"/> from the viewer.
        /// </summary>
        public static AgentLodTier TierForDistance(float distanceMetres)
        {
            if (distanceMetres <= FullRateDistanceMetres)
            {
                return AgentLodTier.EveryFrame;
            }

            if (distanceMetres <= ThirdRateDistanceMetres)
            {
                return AgentLodTier.EveryThirdFrame;
            }

            return distanceMetres <= MaxLiveDistanceMetres
                ? AgentLodTier.EveryTenthFrame
                : AgentLodTier.MetaSimOnly;
        }

        /// <summary>
        /// True if an agent in <paramref name="tier"/> should run its AI step on <paramref name="frameIndex"/>.
        /// Staggered by <paramref name="agentSlot"/> so 120 agents spread evenly across frames.
        /// </summary>
        public static bool ShouldTickThisFrame(AgentLodTier tier, uint frameIndex, int agentSlot, out int stepMultiplier)
        {
            switch (tier)
            {
                case AgentLodTier.EveryFrame:
                    stepMultiplier = 1;
                    return true;

                case AgentLodTier.EveryThirdFrame:
                    stepMultiplier = 3;
                    return ((frameIndex + (uint)agentSlot) % 3u) == 0u;

                case AgentLodTier.EveryTenthFrame:
                    stepMultiplier = 10;
                    return ((frameIndex + (uint)agentSlot) % 10u) == 0u;

                default:
                    stepMultiplier = 0;
                    return false;
            }
        }

        /// <summary>Copies static wall occluders into the persistent native buffer (called on chunk/world rebuild).</summary>
        public void SetWalls(OccluderBox[] walls)
        {
            if (_disposed)
            {
                return;
            }

            if (walls == null || walls.Length == 0)
            {
                _wallCount = 0;
                return;
            }

            if (walls.Length > _walls.Length)
            {
                _walls.Dispose();
                _walls = new NativeArray<OccluderBox>(walls.Length, Allocator.Persistent);
            }

            _wallCount = walls.Length;
            for (var i = 0; i < _wallCount; i++)
            {
                _walls[i] = walls[i];
            }
        }

        /// <summary>Writes listener data for slot <paramref name="index"/> prior to <see cref="RunPerception"/>.</summary>
        public void SetListener(int index, float3 position, float hearingMultiplier, uint seed)
        {
            if (_disposed || index < 0 || index >= MaxAgents)
            {
                return;
            }

            _listeners[index] = new PerceptionListener
            {
                Position = position,
                HearingMultiplier = hearingMultiplier,
                RandomSeed = seed,
            };
        }

        /// <summary>Reads the perception output for slot <paramref name="index"/> after <see cref="RunPerception"/>.</summary>
        public HeardStimulus GetResult(int index)
        {
            if (_disposed || index < 0 || index >= MaxAgents)
            {
                return default;
            }

            return _results[index];
        }

        /// <summary>
        /// Runs one batched Burst perception job for <paramref name="activeAgentCount"/> listeners
        /// with zero managed allocations.
        /// </summary>
        public void RunPerception(NoiseBuffer buffer, int activeAgentCount, float weatherModifier, double now)
        {
            if (_disposed || buffer == null || activeAgentCount <= 0)
            {
                return;
            }

            var count = math.min(activeAgentCount, MaxAgents);
            var activeEvents = buffer.CopyActive(_events, now);

            var wallSubArray = _walls.GetSubArray(0, _wallCount);

            new ZombiePerceptionJob
            {
                Listeners = _listeners,
                Events = _events,
                ActiveEventCount = activeEvents,
                Walls = wallSubArray,
                WeatherModifier = weatherModifier,
                Now = now,
                ErrorPerMetre = ZombiePerception.DefaultErrorPerMetre,
                Results = _results,
            }.Schedule(count, 16).Complete();
        }

        /// <summary>
        /// Steps an entire town-centre cohort of <see cref="ZombieBrain"/>s for one frame with
        /// distance-LOD tick budgeting and zero managed allocation.
        /// </summary>
        public void StepCohortFrame(
            ZombieBrain[] brains,
            float3[] positions,
            int count,
            float3 referenceViewerPosition,
            double frameDeltaSeconds,
            double now,
            float ambientCelsius,
            WeatherState weather,
            NoiseBuffer noiseBuffer)
        {
            if (_disposed || brains == null || positions == null || count <= 0)
            {
                return;
            }

            _frameIndex++;
            var n = math.min(count, math.min(MaxAgents, math.min(brains.Length, positions.Length)));

            for (var i = 0; i < n; i++)
            {
                var brain = brains[i];
                SetListener(
                    i,
                    positions[i],
                    brain != null ? brain.EffectiveHearingMultiplier : 1f,
                    (brain != null ? brain.Seed : (uint)(i + 1)) ^ (_frameIndex * 0x9E3779B9u));
            }

            RunPerception(noiseBuffer, n, WeatherTable.HearingModifier(weather), now);

            for (var i = 0; i < n; i++)
            {
                var brain = brains[i];
                if (brain == null || brain.IsDead)
                {
                    continue;
                }

                var dist = math.distance(positions[i], referenceViewerPosition);
                var tier = TierForDistance(dist);
                if (!ShouldTickThisFrame(tier, _frameIndex, i, out var mult))
                {
                    continue;
                }

                var stepDt = frameDeltaSeconds * mult;
                brain.Step(stepDt, new ZombieBrainInput
                {
                    Position = positions[i],
                    GameTime = now,
                    AmbientCelsius = ambientCelsius,
                    Weather = weather,
                    IsIndoors = false,
                    Heard = _results[i],
                }, noiseBuffer);

                if (brain.DesiredSpeed > 0.01f)
                {
                    var to = brain.TargetPosition - positions[i];
                    to.y = 0f;
                    var len = math.length(to);
                    if (len > 0.05f)
                    {
                        positions[i] += (to / len) * math.min(len, brain.DesiredSpeed * (float)stepDt);
                    }
                }
            }
        }

        /// <summary>Disposes persistent native buffers.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_listeners.IsCreated) _listeners.Dispose();
            if (_events.IsCreated) _events.Dispose();
            if (_walls.IsCreated) _walls.Dispose();
            if (_results.IsCreated) _results.Dispose();
        }
    }
}
