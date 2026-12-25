using System.Collections.Generic;
using Coldfall.Sim;
using Coldfall.World;
using Unity.Mathematics;
using UnityEngine;

namespace Coldfall.Agents
{
    /// <summary>
    /// Live scene representation of one zombie, driven by <see cref="ZombieBrain"/>.
    /// <para>
    /// <b>Architectural invariant (docs/09, 9.2 and M2 exit criterion 2):</b> this assembly
    /// cannot reference <c>Coldfall.Player</c>, and nothing in this class looks up a player
    /// object, tag, camera or singleton. The agent discovers disturbances solely by running
    /// <see cref="ZombiePerception"/> against <see cref="NoiseWorld.Current"/> (plus sampling the
    /// local <see cref="ScentGrid"/> while searching), and cascades to neighbours solely by
    /// emitting 25 m vocalisations back into that buffer.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class ZombieAgent : MonoBehaviour
    {
        /// <summary>Every active live agent in the streaming ring.</summary>
        public static IReadOnlyList<ZombieAgent> Active => ActiveList;

        private static readonly List<ZombieAgent> ActiveList = new List<ZombieAgent>();

        [SerializeField] private ZombieVariantKind variant = ZombieVariantKind.Walker;
        [SerializeField] private uint agentSeed = 1u;
        [SerializeField] private float daysSinceTurned = 10f;
        [SerializeField] private float gravity = -18f;

        private CharacterController _controller;
        private readonly List<MeleeTarget> _hitTargets = new List<MeleeTarget>();

        private float _verticalVelocity;
        private uint _stepCounter;
        private static int _lastBatchPhysicsFrame = -1;

        /// <summary>Pure simulation state machine for this zombie.</summary>
        public ZombieBrain Brain { get; private set; }

        /// <summary>Configures variant and seed before or immediately after Awake.</summary>
        public void Configure(ZombieVariantKind kind, uint seed, float turnedDays = 10f)
        {
            variant = kind;
            agentSeed = seed == 0u ? 1u : seed;
            daysSinceTurned = turnedDays;

            var pos = transform.position;
            Brain = new ZombieBrain(new float3(pos.x, pos.y, pos.z), variant, agentSeed, daysSinceTurned);
        }

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            var pos = transform.position;
            Brain ??= new ZombieBrain(
                new float3(pos.x, pos.y, pos.z),
                variant,
                agentSeed == 0u ? (uint)Mathf.Abs(GetInstanceID()) + 1u : agentSeed,
                daysSinceTurned);

            GetComponentsInChildren(_hitTargets);
            for (var i = 0; i < _hitTargets.Count; i++)
            {
                _hitTargets[i].Struck += OnStruck;
                _hitTargets[i].Shoved += OnShoved;
            }
        }

        private void OnEnable()
        {
            if (!ActiveList.Contains(this))
            {
                ActiveList.Add(this);
            }
        }

        private void OnDisable()
        {
            ActiveList.Remove(this);
        }

        private void OnDestroy()
        {
            for (var i = 0; i < _hitTargets.Count; i++)
            {
                if (_hitTargets[i] == null)
                {
                    continue;
                }

                _hitTargets[i].Struck -= OnStruck;
                _hitTargets[i].Shoved -= OnShoved;
            }
        }

        private void FixedUpdate()
        {
            if (Brain == null || Brain.IsDead)
            {
                return;
            }

            _stepCounter++;
            var dt = Time.fixedDeltaTime;
            var pos = transform.position;
            var pos3 = new float3(pos.x, pos.y, pos.z);

            var noiseWorld = NoiseWorld.Current;
            var thermal = ThermalWorld.Current;
            var weather = WeatherHost.Current;
            var clock = SimClockHost.Current;

            var now = clock?.ElapsedGameSeconds ?? Time.timeAsDouble;
            var indoors = thermal != null && thermal.IsIndoors(pos);
            var ambient = thermal != null
                ? thermal.CelsiusAt(pos)
                : weather?.AmbientCelsius ?? 8f;
            var weatherState = weather != null ? weather.Current : WeatherState.Overcast;

            var heard = default(HeardStimulus);
            if (noiseWorld != null && noiseWorld.BatchPerception != null && noiseWorld.Buffer.Count > 0)
            {
                RunSharedBatchIfNeeded(noiseWorld, weatherState, now);
                var slot = ActiveList.IndexOf(this);
                if (slot >= 0 && slot < noiseWorld.BatchPerception.MaxAgents)
                {
                    heard = noiseWorld.BatchPerception.GetResult(slot);
                }
            }

            var scent = noiseWorld?.Scent != null && Brain.State == ZombieState.Search
                ? noiseWorld.Scent.SampleGradient(pos3)
                : float3.zero;

            var sightRange = Mathf.Clamp(
                WeatherTable.For(weatherState).VisibilityMetres * 0.22f * Brain.EffectiveSightMultiplier,
                4f,
                22f);
            var canSee = GrappleWorldRegistry.CanSeeTarget(
                pos + Vector3.up * 1.55f,
                transform.forward,
                sightRange,
                halfConeDegrees: 58f,
                out var seenPos);

            Brain.Step(dt, new ZombieBrainInput
            {
                Position = pos3,
                GameTime = now,
                AmbientCelsius = ambient,
                Weather = weatherState,
                IsIndoors = indoors,
                Heard = heard,
                TargetVisible = canSee,
                VisibleTargetPosition = canSee ? new float3(seenPos.x, seenPos.y, seenPos.z) : float3.zero,
                ScentDirection = scent,
            }, noiseWorld?.Buffer);

            if (Brain.TriggeredAttackThisStep)
            {
                if (GrappleWorldRegistry.TryGrabWithinRange(
                        pos, ZombieBrain.AttackRangeMetres + 0.55f, Brain.Freezing, Brain.IsProne, out var shovedOff)
                    && shovedOff)
                {
                    Brain.ApplyShove();
                }
            }

            StepLocomotion(dt);
        }

        private static void RunSharedBatchIfNeeded(NoiseWorld noiseWorld, WeatherState weatherState, double now)
        {
            var frame = Time.renderedFrameCount * 8 + Mathf.RoundToInt(Time.fixedTime * 50f);
            if (_lastBatchPhysicsFrame == frame)
            {
                return;
            }

            _lastBatchPhysicsFrame = frame;
            var batch = noiseWorld.BatchPerception;
            var count = Mathf.Min(ActiveList.Count, batch.MaxAgents);

            for (var i = 0; i < count; i++)
            {
                var agent = ActiveList[i];
                if (agent == null || agent.Brain == null)
                {
                    batch.SetListener(i, float3.zero, 0f, 1u);
                    continue;
                }

                var p = agent.transform.position;
                batch.SetListener(
                    i,
                    new float3(p.x, p.y, p.z),
                    agent.Brain.EffectiveHearingMultiplier,
                    agent.Brain.Seed ^ ((uint)frame * 0x9E3779B9u));
            }

            batch.RunPerception(noiseWorld.Buffer, count, WeatherTable.HearingModifier(weatherState), now);
        }

        private void StepLocomotion(float dt)
        {
            if (_controller == null || !_controller.enabled)
            {
                return;
            }

            var current = transform.position;
            var target = new Vector3(Brain.TargetPosition.x, current.y, Brain.TargetPosition.z);
            var toTarget = target - current;
            toTarget.y = 0f;

            var planar = Vector3.zero;
            if (toTarget.sqrMagnitude > 0.01f)
            {
                var dir = toTarget.normalized;
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    Quaternion.LookRotation(dir, Vector3.up),
                    dt * (Brain.Freezing.IsStiffened ? 3.5f : 7f));

                if (Brain.DesiredSpeed > 0.01f)
                {
                    if (!TryAttackBlockingBarricade(dir, dt))
                    {
                        planar = dir * Brain.DesiredSpeed;
                    }
                }
            }

            if (_controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2f;
            }
            else
            {
                _verticalVelocity += gravity * dt;
            }

            _controller.Move((planar + Vector3.up * _verticalVelocity) * dt);
        }

        private bool TryAttackBlockingBarricade(Vector3 forward, float dt)
        {
            var origin = transform.position + Vector3.up * 1.0f;
            if (!Physics.Raycast(origin, forward, out var hit, 1.1f, ~0, QueryTriggerInteraction.Collide))
            {
                return false;
            }

            var portal = hit.collider.GetComponentInParent<ThermalPortalComponent>();
            if (portal == null || portal.State != PortalState.Boarded || !portal.Barricade.IsBarricaded)
            {
                return false;
            }

            portal.DamageBarricade(12f * Brain.Freezing.GrappleStrength * dt);
            return true;
        }

        private void OnStruck(float charge01, ZombieHitZone zone, Vector3 point)
        {
            if (Brain == null || Brain.IsDead)
            {
                return;
            }

            var baseDamage = Mathf.Lerp(10f, 36f, Mathf.Clamp01(charge01));
            var now = SimClockHost.Current?.ElapsedGameSeconds ?? Time.timeAsDouble;
            var outcome = Brain.ApplyMeleeHit(
                baseDamage,
                zone,
                new float3(point.x, point.y, point.z),
                now,
                NoiseWorld.Current?.Buffer);

            var hasLicensedModel = transform.Find("LicensedModel") != null;
            CombatFeedbackState.ReportHit(
                zone,
                outcome.DamageApplied,
                Brain.Health / ZombieBrain.MaxHealth,
                outcome.Killed);

            // Physical micro-knockback so every melee impact reads immediately on the body.
            if (!outcome.Killed && _controller != null && _controller.enabled)
            {
                var away = transform.position - point;
                away.y = 0f;
                if (away.sqrMagnitude > 1e-4f)
                {
                    _controller.Move(away.normalized * Mathf.Lerp(0.18f, 0.42f, Mathf.Clamp01(charge01)));
                }
            }

            if (outcome.Killed)
            {
                CombatFeedbackState.ReportZombieKilled();
            }

            if (outcome.Killed && _controller != null)
            {
                _controller.enabled = false;
                if (!hasLicensedModel)
                {
                    transform.localScale = new Vector3(transform.localScale.x, 0.25f, transform.localScale.z);
                }

                // Make dead zombies lootable corpses (Phase 2).
                if (!TryGetComponent<WorldContainerComponent>(out _))
                {
                    var loot = gameObject.AddComponent<WorldContainerComponent>();
                    var roll = agentSeed % 4u;
                    var items = roll == 0u ? new[] { "cloth_rag", "canned_beans" }
                        : roll == 1u ? new[] { "sterile_bandage", "cloth_rag" }
                        : roll == 2u ? new[] { "water_bottle_tainted", "box_of_matches" }
                        : new[] { "cloth_rag", "dry_firewood" };
                    loot.Configure(
                        $"corpse_{agentSeed}",
                        "Fallen Corpse",
                        "valley",
                        1.8f,
                        indoors: false,
                        fridge: false,
                        freezer: false,
                        seededItemIds: items);
                }
            }
            else if (outcome.CrippledToCrawler && !hasLicensedModel)
            {
                transform.localScale = new Vector3(transform.localScale.x, 0.5f, transform.localScale.z);
            }
        }

        private void OnShoved(Vector3 point)
        {
            if (Brain == null || Brain.IsDead)
            {
                return;
            }

            Brain.ApplyShove();

            if (_controller != null && _controller.enabled)
            {
                var away = transform.position - point;
                away.y = 0f;
                if (away.sqrMagnitude > 1e-4f)
                {
                    _controller.Move(away.normalized * (Brain.IsKnockedDown ? 0.85f : 0.45f));
                }
            }
        }
    }
}
