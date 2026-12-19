using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The seven states of the individual zombie state machine in docs/04-zombies-and-combat.md, 4.4.
    /// </summary>
    public enum ZombieState
    {
        /// <summary>Idle or wandering slowly inside a leash. Cheapest tick, no pathing.</summary>
        Dormant,

        /// <summary>Stopped and orienting towards a stimulus for 0.4-1.4 s. The break-LOS window.</summary>
        Alert,

        /// <summary>Pathing towards an estimated noise position; opens unlocked doors and vocalises.</summary>
        Investigate,

        /// <summary>Direct pursuit of a visible target; attacks barricades blocking the path.</summary>
        Pursue,

        /// <summary>Within reach: grapple-and-bite or strike.</summary>
        Attack,

        /// <summary>Target lost: spirals around last known position and follows the scent gradient (40-120 s).</summary>
        Search,

        /// <summary>Returning towards origin at raised alertness for 90 s before going Dormant.</summary>
        Lost,
    }

    /// <summary>
    /// Sensory and environmental inputs for one step of <see cref="ZombieBrain"/>.
    /// </summary>
    public struct ZombieBrainInput
    {
        /// <summary>Current world position of this agent.</summary>
        public float3 Position;

        /// <summary>Current game time in seconds.</summary>
        public double GameTime;

        /// <summary>Local ambient temperature in Celsius.</summary>
        public float AmbientCelsius;

        /// <summary>Current weather state.</summary>
        public WeatherState Weather;

        /// <summary>True if the agent is inside a sheltered building volume.</summary>
        public bool IsIndoors;

        /// <summary>Hearing output from <see cref="ZombiePerceptionJob"/> for this step.</summary>
        public HeardStimulus Heard;

        /// <summary>True if <see cref="SightPerception"/> currently sees a live target.</summary>
        public bool TargetVisible;

        /// <summary>World position of the visible target, valid only when <see cref="TargetVisible"/> is true.</summary>
        public float3 VisibleTargetPosition;

        /// <summary>Uphill scent unit vector from <see cref="ScentGrid.SampleGradient"/>, or zero.</summary>
        public float3 ScentDirection;
    }

    /// <summary>
    /// Outcome of hitting or shoving a zombie.
    /// </summary>
    public struct ZombieDamageOutcome
    {
        /// <summary>Final health removed.</summary>
        public float DamageApplied;

        /// <summary>True if this blow killed the zombie.</summary>
        public bool Killed;

        /// <summary>True if a limb blow crippled a standing zombie into a crawler.</summary>
        public bool CrippledToCrawler;

        /// <summary>True if a Bloated zombie ruptured into a spore and noise cloud.</summary>
        public bool BloatedBurst;
    }

    /// <summary>
    /// Pure simulation state machine for one zombie (docs/04-zombies-and-combat.md, 4.4).
    /// <para>
    /// Holds no Unity scene references and knows nothing about <c>Coldfall.Player</c>. Cascade
    /// between neighbours happens solely by emitting 25 m <see cref="NoiseType.Vocalisation"/>
    /// events into <see cref="NoiseBuffer"/> on entering <see cref="ZombieState.Alert"/> or
    /// <see cref="ZombieState.Pursue"/>: there is no aggro-share flag anywhere in the class.
    /// </para>
    /// </summary>
    public sealed class ZombieBrain
    {
        /// <summary>Maximum health of a zombie.</summary>
        public const float MaxHealth = 100f;

        /// <summary>Distance within which pursuit becomes an attack or grapple, in metres.</summary>
        public const float AttackRangeMetres = 1.25f;

        /// <summary>Distance considered "arrived" at an investigation point, in metres.</summary>
        public const float ArrivalRadiusMetres = 0.85f;

        /// <summary>Radius of idle wander around <see cref="OriginPosition"/>, in metres.</summary>
        public const float DormantLeashMetres = 3.5f;

        /// <summary>Base walking speed during Investigate and Search, in metres per second.</summary>
        public const float BaseWalkSpeed = 1.35f;

        /// <summary>Seconds without line of sight before Pursue gives way to Search.</summary>
        public const float LoseSightGraceSeconds = 1.2f;

        /// <summary>Minimum Search duration in seconds. Docs/04, 4.4.</summary>
        public const float MinSearchSeconds = 40f;

        /// <summary>Maximum Search duration in seconds. Docs/04, 4.4.</summary>
        public const float MaxSearchSeconds = 120f;

        /// <summary>Seconds spent in Lost at raised alertness before returning to Dormant. Docs/04, 4.4.</summary>
        public const float LostTimeoutSeconds = 90f;

        /// <summary>Minimum gap between vocalisations from the same zombie, preventing feedback loops.</summary>
        public const float VocalisationCooldownSeconds = 6f;

        /// <summary>Cooldown between grapple/attack attempts in seconds.</summary>
        public const float AttackCooldownSeconds = 1.6f;

        private ZombieFreezing _freezing;
        private Random _random;
        private bool _alertFromNoise;
        private float _stateTimer;
        private float _blindTimer;
        private float _staggerRemaining;
        private float _attackCooldownRemaining;
        private double _lastVocalisedTime = -1000d;
        private double _lastHeardEventTime = -1000d;
        private bool _raisedAlertness;
        private float _crippledMultiplier = 1f;

        /// <summary>Unique deterministic seed assigned at creation.</summary>
        public uint Seed { get; }

        /// <summary>Variant of this zombie.</summary>
        public ZombieVariantKind Variant { get; private set; }

        /// <summary>Game days since this individual turned. Relevant to <see cref="ZombieVariantKind.Fresh"/>.</summary>
        public float DaysSinceTurned { get; set; }

        /// <summary>Where the zombie belongs when Dormant or returning in Lost.</summary>
        public float3 OriginPosition { get; }

        /// <summary>Current AI state.</summary>
        public ZombieState State { get; private set; } = ZombieState.Dormant;

        /// <summary>Remaining health, 0 to <see cref="MaxHealth"/>.</summary>
        public float Health { get; private set; } = MaxHealth;

        /// <summary>True once <see cref="Health"/> reaches zero.</summary>
        public bool IsDead => Health <= 0f;

        /// <summary>True while knocked onto the ground by a shove or heavy torso blow.</summary>
        public bool IsKnockedDown { get; private set; }

        /// <summary>True while prone (either born a Crawler or crippled into one).</summary>
        public bool IsProne => ZombieVariantTable.For(Variant).IsProne || _crippledMultiplier < 0.6f;

        /// <summary>Current freezing state and interpolated modifiers.</summary>
        public ZombieFreezing Freezing => _freezing;

        /// <summary>Sets stiffness immediately, for spawning in deep winter and for tests.</summary>
        public void SetStiffnessImmediate(float stiffness) => _freezing.SetImmediate(stiffness);

        /// <summary>World position the brain currently wants to move or orient towards.</summary>
        public float3 TargetPosition { get; private set; }

        /// <summary>Desired ground speed for this step, in metres per second.</summary>
        public float DesiredSpeed { get; private set; }

        /// <summary>True on a step where the zombie initiated an attack/grapple swing.</summary>
        public bool TriggeredAttackThisStep { get; private set; }

        /// <summary>True if a Fresh zombie is still young enough to ignore stiffening.</summary>
        public bool IsImmuneToStiffening =>
            Variant == ZombieVariantKind.Fresh
            && DaysSinceTurned < ZombieVariantTable.FreshFreezeImmunityDays;

        /// <summary>Effective hearing multiplier combining freezing and variant.</summary>
        public float EffectiveHearingMultiplier =>
            _freezing.HearingMultiplier * ZombieVariantTable.For(Variant).PerceptionMultiplier;

        /// <summary>Effective sight multiplier from variant and raised alertness.</summary>
        public float EffectiveSightMultiplier =>
            ZombieVariantTable.For(Variant).PerceptionMultiplier * (_raisedAlertness ? 1.15f : 1f);

        /// <summary>Effective Alert reaction delay in seconds.</summary>
        public float EffectiveReactionDelay
        {
            get
            {
                var delay = _freezing.ReactionDelaySeconds
                            * ZombieVariantTable.For(Variant).ReactionDelayMultiplier;
                return _raisedAlertness ? delay * 0.55f : delay;
            }
        }

        /// <summary>Effective pursuit speed in metres per second.</summary>
        public float EffectivePursuitSpeed =>
            _freezing.PursuitSpeed
            * ZombieVariantTable.For(Variant).SpeedMultiplier
            * _crippledMultiplier;

        /// <summary>Creates a zombie brain.</summary>
        public ZombieBrain(
            float3 originPosition,
            ZombieVariantKind variant = ZombieVariantKind.Walker,
            uint seed = 1u,
            float daysSinceTurned = 10f)
        {
            OriginPosition = originPosition;
            TargetPosition = originPosition;
            Variant = variant;
            Seed = seed == 0u ? 1u : seed;
            DaysSinceTurned = daysSinceTurned;
            _random = new Random(Seed);
        }

        /// <summary>
        /// Advances the freezing transition and the AI state machine by <paramref name="gameSeconds"/>.
        /// </summary>
        /// <param name="gameSeconds">Simulation step in seconds.</param>
        /// <param name="input">Sensory and environmental readings for this step.</param>
        /// <param name="noiseOut">Noise buffer into which vocalisations are emitted. May be null in silent tests.</param>
        public void Step(double gameSeconds, ZombieBrainInput input, NoiseBuffer noiseOut = null)
        {
            TriggeredAttackThisStep = false;

            if (IsDead || gameSeconds <= 0d)
            {
                DesiredSpeed = 0f;
                return;
            }

            var dt = (float)gameSeconds;
            DaysSinceTurned += dt / 86400f;

            _freezing.Step(
                gameSeconds,
                input.AmbientCelsius,
                input.Weather,
                input.IsIndoors,
                IsImmuneToStiffening);

            if (_attackCooldownRemaining > 0f)
            {
                _attackCooldownRemaining = math.max(0f, _attackCooldownRemaining - dt);
            }

            if (_staggerRemaining > 0f)
            {
                _staggerRemaining -= dt;
                if (_staggerRemaining <= 0f)
                {
                    _staggerRemaining = 0f;
                    IsKnockedDown = false;
                }

                DesiredSpeed = 0f;
                return;
            }

            var heardNew = IsActionableNoise(input);

            switch (State)
            {
                case ZombieState.Dormant:
                    StepDormant(input, heardNew, noiseOut);
                    break;

                case ZombieState.Alert:
                    StepAlert(dt, input, heardNew, noiseOut);
                    break;

                case ZombieState.Investigate:
                    StepInvestigate(dt, input, heardNew, noiseOut);
                    break;

                case ZombieState.Pursue:
                    StepPursue(dt, input, heardNew);
                    break;

                case ZombieState.Attack:
                    StepAttack(input, noiseOut);
                    break;

                case ZombieState.Search:
                    StepSearch(dt, input, heardNew, noiseOut);
                    break;

                case ZombieState.Lost:
                    StepLost(dt, input, heardNew, noiseOut);
                    break;
            }
        }

        /// <summary>
        /// Applies a shove from docs/04, 4.7: deals no damage, interrupts an attack/grapple,
        /// staggers a normal zombie, and knocks a Stiffened zombie onto the floor.
        /// </summary>
        public void ApplyShove()
        {
            if (IsDead)
            {
                return;
            }

            TriggeredAttackThisStep = false;

            if (_freezing.IsStiffened && !IsProne)
            {
                IsKnockedDown = true;
                _staggerRemaining = _freezing.RiseSeconds;
            }
            else
            {
                _staggerRemaining = math.max(_staggerRemaining, 0.75f);
            }

            if (State == ZombieState.Attack)
            {
                State = ZombieState.Pursue;
            }
        }

        /// <summary>
        /// Resolves a melee strike against a hit zone (docs/04, 4.6 and 4.7).
        /// </summary>
        /// <param name="baseDamage">Weapon base damage scaled by charge and player arm health.</param>
        /// <param name="zone">Head, Torso or Limb.</param>
        /// <param name="position">World position for any Bloated burst noise.</param>
        /// <param name="gameTime">Current game time in seconds.</param>
        /// <param name="noiseOut">Optional noise buffer for a Bloated burst.</param>
        /// <param name="quietDormantExecution">True for a stealth knife strike on a Dormant target.</param>
        public ZombieDamageOutcome ApplyMeleeHit(
            float baseDamage,
            ZombieHitZone zone,
            float3 position,
            double gameTime,
            NoiseBuffer noiseOut = null,
            bool quietDormantExecution = false)
        {
            if (IsDead || baseDamage <= 0f)
            {
                return default;
            }

            float applied;
            if (quietDormantExecution && State == ZombieState.Dormant && zone == ZombieHitZone.Head)
            {
                applied = Health;
            }
            else
            {
                applied = baseDamage * ZombieVariantTable.HitZoneMultiplier(zone);
            }

            Health = math.max(0f, Health - applied);

            var outcome = new ZombieDamageOutcome
            {
                DamageApplied = applied,
                Killed = Health <= 0f,
            };

            if (zone == ZombieHitZone.Torso && !outcome.Killed)
            {
                _staggerRemaining = math.max(_staggerRemaining, 0.45f);
            }
            else if (zone == ZombieHitZone.Limb && !outcome.Killed && applied >= 18f && !IsProne)
            {
                _crippledMultiplier = 0.45f;
                Variant = ZombieVariantKind.Crawler;
                outcome.CrippledToCrawler = true;
            }

            // Docs/04, 4.6: Bloated bursts on heavy damage into a spore and noise cloud.
            if (ZombieVariantTable.For(Variant).BurstsOnHeavyHit
                && (applied >= ZombieVariantTable.BloatedBurstDamageThreshold || outcome.Killed))
            {
                Health = 0f;
                outcome.Killed = true;
                outcome.BloatedBurst = true;
                noiseOut?.Emit(
                    position,
                    ZombieVariantTable.BloatedBurstNoiseRadius,
                    NoiseType.Impact,
                    gameTime);
            }

            return outcome;
        }

        private void StepDormant(ZombieBrainInput input, bool heardNew, NoiseBuffer noiseOut)
        {
            DesiredSpeed = 0f;

            if (input.TargetVisible)
            {
                EnterAlert(input.VisibleTargetPosition, fromNoise: false, input.Position, input.GameTime, noiseOut);
                return;
            }

            if (heardNew)
            {
                _lastHeardEventTime = input.Heard.EventGameTime;
                EnterAlert(input.Heard.EstimatedPosition, fromNoise: true, input.Position, input.GameTime, noiseOut);
            }
        }

        private void StepAlert(float dt, ZombieBrainInput input, bool heardNew, NoiseBuffer noiseOut)
        {
            DesiredSpeed = 0f;

            if (input.TargetVisible)
            {
                TargetPosition = input.VisibleTargetPosition;
            }
            else if (heardNew)
            {
                _lastHeardEventTime = input.Heard.EventGameTime;
                TargetPosition = input.Heard.EstimatedPosition;
                _alertFromNoise = true;
            }

            _stateTimer -= dt;
            if (_stateTimer > 0f)
            {
                return;
            }

            if (input.TargetVisible)
            {
                EnterPursue(input.VisibleTargetPosition, input.Position, input.GameTime, noiseOut);
                return;
            }

            if (_alertFromNoise)
            {
                EnterInvestigate(TargetPosition);
                return;
            }

            // Sight-only alert and the player ducked out of view inside the reaction window.
            EnterLost();
        }

        private void StepInvestigate(float dt, ZombieBrainInput input, bool heardNew, NoiseBuffer noiseOut)
        {
            if (input.TargetVisible)
            {
                EnterPursue(input.VisibleTargetPosition, input.Position, input.GameTime, noiseOut);
                return;
            }

            if (heardNew)
            {
                _lastHeardEventTime = input.Heard.EventGameTime;
                TargetPosition = input.Heard.EstimatedPosition;
                _stateTimer = 45f;
            }

            _stateTimer -= dt;
            var distance = FlatDistance(input.Position, TargetPosition);

            if (distance <= ArrivalRadiusMetres || _stateTimer <= 0f)
            {
                EnterSearch(TargetPosition);
                return;
            }

            DesiredSpeed = WalkSpeed();
        }

        private void StepPursue(float dt, ZombieBrainInput input, bool heardNew)
        {
            if (input.TargetVisible)
            {
                _blindTimer = 0f;
                TargetPosition = input.VisibleTargetPosition;

                if (FlatDistance(input.Position, TargetPosition) <= AttackRangeMetres)
                {
                    State = ZombieState.Attack;
                    DesiredSpeed = 0f;
                    if (_attackCooldownRemaining <= 0f)
                    {
                        TriggeredAttackThisStep = true;
                        _attackCooldownRemaining = AttackCooldownSeconds;
                    }

                    return;
                }

                DesiredSpeed = EffectivePursuitSpeed;
                return;
            }

            if (heardNew)
            {
                _lastHeardEventTime = input.Heard.EventGameTime;
                TargetPosition = input.Heard.EstimatedPosition;
            }

            _blindTimer += dt;
            if (_blindTimer >= LoseSightGraceSeconds)
            {
                EnterSearch(TargetPosition);
                return;
            }

            DesiredSpeed = EffectivePursuitSpeed;
        }

        private void StepAttack(ZombieBrainInput input, NoiseBuffer noiseOut)
        {
            DesiredSpeed = 0f;

            if (!input.TargetVisible)
            {
                EnterSearch(TargetPosition);
                return;
            }

            TargetPosition = input.VisibleTargetPosition;
            if (FlatDistance(input.Position, TargetPosition) > AttackRangeMetres * 1.25f)
            {
                EnterPursue(TargetPosition, input.Position, input.GameTime, noiseOut);
                return;
            }

            if (_attackCooldownRemaining <= 0f)
            {
                TriggeredAttackThisStep = true;
                _attackCooldownRemaining = AttackCooldownSeconds;
            }
        }

        private void StepSearch(float dt, ZombieBrainInput input, bool heardNew, NoiseBuffer noiseOut)
        {
            if (input.TargetVisible)
            {
                EnterPursue(input.VisibleTargetPosition, input.Position, input.GameTime, noiseOut);
                return;
            }

            if (heardNew)
            {
                _lastHeardEventTime = input.Heard.EventGameTime;
                EnterInvestigate(input.Heard.EstimatedPosition);
                return;
            }

            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                EnterLost();
                return;
            }

            // Follow the scent gradient if one is present; otherwise spiral around the last known spot.
            if (math.lengthsq(input.ScentDirection) > 0.01f)
            {
                TargetPosition = input.Position + input.ScentDirection * 4f;
            }
            else if (FlatDistance(input.Position, TargetPosition) <= ArrivalRadiusMetres)
            {
                var angle = _random.NextFloat(0f, math.PI * 2f);
                var radius = _random.NextFloat(2.5f, 8f);
                TargetPosition += new float3(math.cos(angle) * radius, 0f, math.sin(angle) * radius);
            }

            DesiredSpeed = WalkSpeed();
        }

        private void StepLost(float dt, ZombieBrainInput input, bool heardNew, NoiseBuffer noiseOut)
        {
            if (input.TargetVisible)
            {
                EnterAlert(input.VisibleTargetPosition, fromNoise: false, input.Position, input.GameTime, noiseOut);
                return;
            }

            if (heardNew)
            {
                _lastHeardEventTime = input.Heard.EventGameTime;
                EnterAlert(input.Heard.EstimatedPosition, fromNoise: true, input.Position, input.GameTime, noiseOut);
                return;
            }

            _stateTimer -= dt;
            if (_stateTimer <= 0f)
            {
                _raisedAlertness = false;
                State = ZombieState.Dormant;
                TargetPosition = OriginPosition;
                DesiredSpeed = 0f;
                return;
            }

            TargetPosition = OriginPosition;
            DesiredSpeed = FlatDistance(input.Position, OriginPosition) > DormantLeashMetres
                ? WalkSpeed() * 0.75f
                : 0f;
        }

        private void EnterAlert(
            float3 stimulusPosition, bool fromNoise, float3 selfPosition, double gameTime, NoiseBuffer noiseOut)
        {
            State = ZombieState.Alert;
            TargetPosition = stimulusPosition;
            _alertFromNoise = fromNoise;
            _stateTimer = EffectiveReactionDelay;
            DesiredSpeed = 0f;
            TryVocalise(selfPosition, gameTime, noiseOut);
        }

        private void EnterInvestigate(float3 estimate)
        {
            State = ZombieState.Investigate;
            TargetPosition = estimate;
            _stateTimer = 45f;
            DesiredSpeed = WalkSpeed();
        }

        private void EnterPursue(float3 targetPosition, float3 selfPosition, double gameTime, NoiseBuffer noiseOut)
        {
            var wasPursuing = State == ZombieState.Pursue || State == ZombieState.Attack;
            State = ZombieState.Pursue;
            TargetPosition = targetPosition;
            _blindTimer = 0f;
            _raisedAlertness = true;
            DesiredSpeed = EffectivePursuitSpeed;

            if (!wasPursuing)
            {
                TryVocalise(selfPosition, gameTime, noiseOut);
            }
        }

        private void EnterSearch(float3 around)
        {
            State = ZombieState.Search;
            TargetPosition = around;
            _stateTimer = _random.NextFloat(MinSearchSeconds, MaxSearchSeconds);
            _raisedAlertness = true;
            DesiredSpeed = WalkSpeed();
        }

        private void EnterLost()
        {
            State = ZombieState.Lost;
            TargetPosition = OriginPosition;
            _stateTimer = LostTimeoutSeconds;
            _raisedAlertness = true;
            DesiredSpeed = WalkSpeed() * 0.75f;
        }

        private void TryVocalise(float3 selfPosition, double gameTime, NoiseBuffer noiseOut)
        {
            if (noiseOut == null || gameTime - _lastVocalisedTime < VocalisationCooldownSeconds)
            {
                return;
            }

            _lastVocalisedTime = gameTime;
            noiseOut.Emit(selfPosition, NoiseRadius.Vocalisation, NoiseType.Vocalisation, gameTime);
        }

        private bool IsActionableNoise(ZombieBrainInput input)
        {
            if (!input.Heard.WasHeard)
            {
                return false;
            }

            // Ignore an event already reacted to, and ignore a vocalisation originating from our own spot.
            if (input.Heard.EventGameTime <= _lastHeardEventTime)
            {
                return false;
            }

            if (input.Heard.Type == NoiseType.Vocalisation
                && math.abs(input.Heard.EventGameTime - _lastVocalisedTime) < 1e-3d)
            {
                return false;
            }

            return true;
        }

        private float WalkSpeed() =>
            BaseWalkSpeed
            * math.lerp(1f, 0.65f, _freezing.Stiffness)
            * ZombieVariantTable.For(Variant).SpeedMultiplier
            * _crippledMultiplier;

        private static float FlatDistance(float3 a, float3 b) =>
            math.distance(new float2(a.x, a.z), new float2(b.x, b.z));
    }
}
