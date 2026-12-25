using System.Collections.Generic;
using Coldfall.Sim;
using Coldfall.World;
using UnityEngine;

namespace Coldfall.Player
{
    /// <summary>
    /// Joins the player in the scene to the simulation: reads where they are standing and what
    /// the weather is doing, and steps their core temperature, needs and clothing wetness.
    /// <para>
    /// Everything of consequence happens in <c>Coldfall.Sim</c>. This component resolves the
    /// inputs and hands them over; it computes nothing itself, which is what keeps the model
    /// testable without a scene.
    /// </para>
    /// </summary>
    [RequireComponent(typeof(FirstPersonController))]
    public sealed class SurvivalCharacter : MonoBehaviour
    {
        [Tooltip("Start in the winter set instead of the deliberately insufficient starting one.")]
        [SerializeField] private bool startInWinterClothing;


        private FirstPersonController _controller;
        private SimClock _clock;
        private float _footstepTimer;
        private int _currentBuildingId;

        /// <summary>The character's core temperature.</summary>
        public CoreTemperature Core { get; } = new CoreTemperature();

        /// <summary>Calories, hydration and fatigue.</summary>
        public SurvivalNeeds Needs { get; } = new SurvivalNeeds();

        /// <summary>Wounds, blood and the bacterial infection load.</summary>
        public Body Body { get; } = new Body();

        /// <summary>Active illnesses.</summary>
        public Illnesses Illnesses { get; } = new Illnesses();

        /// <summary>Short-horizon melee, shove and sprint wind.</summary>
        public CombatStamina Stamina { get; } = new CombatStamina();

        /// <summary>The fungal bite clock and 72-hour antifungal course.</summary>
        public BiteInfection Bite { get; } = new BiteInfection();

        /// <summary>Mean wetness on the feet, which is what gives the character trench foot.</summary>
        public float FeetWetness => ClothingInsulation.ForZone(Garments, BodyZone.Feet).Wetness;

        /// <summary>What they are wearing.</summary>
        public List<Garment> Garments { get; private set; }

        /// <summary>Air temperature where they are standing, from the last tick.</summary>
        public float AmbientCelsius { get; private set; }

        /// <summary>Wind at the body, after shelter, from the last tick.</summary>
        public float WindKilometresPerHour { get; private set; }

        /// <summary>Radiant heat credited on the last tick.</summary>
        public float RadiantHeat { get; private set; }

        /// <summary>True when standing inside an authored room.</summary>
        public bool IsIndoors { get; private set; }

        /// <summary>Mean wetness across the worn set, 0 to 1.</summary>
        public float MeanWetness
        {
            get
            {
                if (Garments == null || Garments.Count == 0)
                {
                    return 0f;
                }

                var sum = 0f;
                foreach (var garment in Garments)
                {
                    sum += garment.Wetness;
                }

                return sum / Garments.Count;
            }
        }

        /// <summary>What the character is currently doing, derived from how fast they are moving.</summary>
        public ActivityLevel Activity
        {
            get
            {
                if (_controller == null)
                {
                    return ActivityLevel.Rest;
                }

                var speed = _controller.HorizontalSpeed;
                if (speed < 0.2f)
                {
                    return ActivityLevel.Rest;
                }

                return speed > 3f ? ActivityLevel.Hard : ActivityLevel.Light;
            }
        }

        private void Awake()
        {
            _controller = GetComponent<FirstPersonController>();
            Garments = startInWinterClothing ? Loadouts.Winter() : Loadouts.Starting();
        }

        private void OnEnable()
        {
            Subscribe(SimClockHost.Current);
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            if (_clock == null)
            {
                Subscribe(SimClockHost.Current);
            }
        }

        private void FixedUpdate()
        {
            var dt = Time.fixedDeltaTime;
            var speed = _controller != null ? _controller.HorizontalSpeed : 0f;
            var sprinting = speed > 3f && (_controller == null || !_controller.IsCrouching);
            var ceiling = Body.StaminaCapMultiplier * Illnesses.StaminaMultiplier * Bite.StaminaCapMultiplier;
            var bulk = ClothingInsulation.TotalBulk(Garments);

            Stamina.Step(dt, sprinting, ceiling, Needs.IsDehydrated, bulk);
            StepFootstepNoise(dt, speed, sprinting);
        }

        private void StepFootstepNoise(float dt, float speed, bool sprinting)
        {
            var noise = NoiseWorld.Current;
            if (noise == null || speed < 0.25f)
            {
                _footstepTimer = 0f;
                return;
            }

            var interval = sprinting ? 0.34f : 0.56f;
            _footstepTimer += dt;
            if (_footstepTimer < interval)
            {
                return;
            }

            _footstepTimer -= interval;
            var crouching = _controller != null && _controller.IsCrouching;
            var radius = crouching
                ? NoiseRadius.CrouchWalk
                : sprinting ? NoiseRadius.Sprint : NoiseRadius.Walk;

            noise.Emit(transform.position, radius, NoiseType.Footstep);
        }

        private void Subscribe(SimClock clock)
        {
            if (clock == null || _clock != null)
            {
                return;
            }

            _clock = clock;
            _clock.NeedsTick += OnNeedsTick;
            _clock.BodyTick += OnBodyTick;
            _clock.WorldTick += OnWorldTick;
        }

        private void Unsubscribe()
        {
            if (_clock == null)
            {
                return;
            }

            _clock.NeedsTick -= OnNeedsTick;
            _clock.BodyTick -= OnBodyTick;
            _clock.WorldTick -= OnWorldTick;
            _clock = null;
        }

        /// <summary>Refreshes indoor/outdoor ambient air, wind, and radiant heat immediately (e.g., right after spawn or load).</summary>
        public void RefreshSurroundingsImmediate()
        {
            ReadSurroundings();
        }

        /// <summary>
        /// Resolves the character's surroundings. Indoors the air comes from the room's own
        /// diffused temperature and the wind is gone; outdoors both come from the weather.
        /// </summary>
        private void ReadSurroundings()
        {
            var weather = WeatherHost.Current;
            var thermal = ThermalWorld.Current;
            var position = transform.position;

            if (thermal != null)
            {
                var room = thermal.RoomAt(position);
                IsIndoors = room != null;
                _currentBuildingId = room != null ? room.GetInstanceID() : 0;
                AmbientCelsius = room != null ? room.Celsius : thermal.OutdoorCelsius;
            }
            else
            {
                IsIndoors = false;
                _currentBuildingId = 0;
                AmbientCelsius = weather?.AmbientCelsius ?? 8f;
            }

            // Summed over every lit fire by distance, so sitting at the fire and standing across
            // the room are different things, and a campfire warms the person at it rather than
            // the valley around it.
            RadiantHeat = 0f;
            for (var i = 0; i < FireComponent.Active.Count; i++)
            {
                var fire = FireComponent.Active[i];
                if (fire != null)
                {
                    RadiantHeat += fire.RadiantAt(position);
                }
            }

            var outdoorWind = weather?.WindKilometresPerHour ?? 0f;
            WindKilometresPerHour = IsIndoors ? 0f : outdoorWind;
        }

        private void OnNeedsTick(double gameSeconds)
        {
            ReadSurroundings();

            var conditions = new ThermalConditions
            {
                AmbientCelsius = AmbientCelsius,
                WindKilometresPerHour = WindKilometresPerHour,
                Activity = Activity,
                RadiantHeat = RadiantHeat,
                IsStarving = Needs.IsStarving,
            };

            Core.Step(gameSeconds, conditions, Garments);

            Needs.Step(gameSeconds, new NeedsContext
            {
                Activity = Activity,
                // Shivering is read from the balance rather than from the temperature, so the
                // calorie cost and the heat it buys can never disagree.
                IsShivering = Core.LastBalance.Shivering > 0f,
                IsAsleep = false,
                HydrationDrainMultiplier = Illnesses.HydrationDrainMultiplier,
            });

            // Wounds and illness reach the character through how fast they can move. Nothing
            // tells the player a number; they simply find the hill harder than it was.
            if (_controller != null)
            {
                _controller.SpeedMultiplier = Body.MovementMultiplier * (Bite.CanRun ? 1f : 0.45f);
            }

            var noise = NoiseWorld.Current;
            if (noise != null)
            {
                noise.DepositScent(transform.position, baseAmount: 0.18f, bleedPerHour: Body.BleedPerHour);

                if (Stamina.IsGasping)
                {
                    noise.Emit(transform.position, 6f * Body.BreathingNoiseMultiplier, NoiseType.Body);
                }
            }
        }

        private void OnBodyTick(double gameSeconds)
        {
            Body.Step(gameSeconds, FeetWetness);
            Illnesses.Step(gameSeconds, Core.Celsius, MeanWetness);

            // Docs/03, 3.10 and M1 criterion 5: a chest infection turns the character's own body
            // into a discrete 10 m noise event they cannot hold in.
            if (Illnesses.CoughedThisTick)
            {
                NoiseWorld.Current?.Emit(transform.position, IllnessTable.CoughNoiseRadius, NoiseType.Body);
            }

            Bite.Step(gameSeconds, new AntifungalMonitorContext
            {
                IsIndoors = IsIndoors,
                BuildingId = _currentBuildingId,
                IsSprinting = Activity == ActivityLevel.Hard,
                IsFighting = false,
                IsChopping = false,
                IsAsleep = false,
                HydrationPercent = Needs.HydrationPercent,
                Calories = Needs.Calories,
                CoreCelsius = Core.Celsius + Bite.FeverCelsiusOffset,
            }, Illnesses);

            // A wound left dirty long enough stops being a wound and becomes an illness.
            if (Body.HasFever && !Illnesses.Has(IllnessKind.WoundInfection))
            {
                Illnesses.Catch(IllnessKind.WoundInfection);
            }

            Body.OnAntibiotics = Illnesses.OnAntibiotics;
        }

        private void OnWorldTick(double gameSeconds)
        {
            var weather = WeatherHost.Current;
            if (weather == null || Garments == null)
            {
                return;
            }

            ReadSurroundings();

            var conditions = weather.WetnessFor(
                shelter: IsIndoors ? 1f : 0f,
                radiantHeat: RadiantHeat,
                exertion: Activity == ActivityLevel.Hard ? 1f : Activity == ActivityLevel.Light ? 0.35f : 0f,
                indoors: IsIndoors,
                clothingBulk: ClothingInsulation.TotalBulk(Garments));

            WetnessSystem.Step(Garments, conditions, gameSeconds);
        }
    }
}
