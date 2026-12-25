using System.Collections.Generic;
using Coldfall.Sim;
using UnityEngine;

namespace Coldfall.World
{
    /// <summary>
    /// A heat source placed in the scene. Burns fuel on the world tick, feeds its room's air
    /// temperature, and radiates to anything standing near it.
    /// </summary>
    public sealed class FireComponent : MonoBehaviour
    {
        [SerializeField] private HeatSourceKind kind = HeatSourceKind.WoodStove;

        [Tooltip("Kilograms of wood, or canisters for a gas heater.")]
        [SerializeField] private float startingFuel = 12f;

        [Tooltip("Start burning when the scene loads.")]
        [SerializeField] private bool startLit = true;

        [Tooltip("Fuel dryness, 0 to 1. Autumn firewood is damp and burns poorly.")]
        [Range(0f, 1f)]
        [SerializeField] private float fuelDryness = 1f;

        [Tooltip("The room this heats. Leave empty for an outdoor fire, which heats no room.")]
        [SerializeField] private ThermalVolumeComponent room;

        /// <summary>Every fire currently in the scene, for the character to sum radiant heat from.</summary>
        public static readonly List<FireComponent> Active = new List<FireComponent>();

        private SimClock _clock;

        /// <summary>The simulation object behind this component.</summary>
        public Fire Fire { get; private set; }

        /// <summary>True while burning.</summary>
        public bool IsLit => Fire != null && Fire.IsLit;

        private void Awake()
        {
            Fire = new Fire(kind, startingFuel) { FuelDryness = fuelDryness };

            if (startLit)
            {
                Fire.Light();
                if (room != null)
                {
                    room.HeatInput = Fire.RoomPower;
                }
            }
            EnsureRuntimeFlameVisual();
        }

        private GameObject _runtimeFlameGo;
        private Material _runtimeFlameMat;

        private void EnsureRuntimeFlameVisual()
        {
            if (!Application.isPlaying || kind == HeatSourceKind.ElectricHeater || _runtimeFlameGo != null)
            {
                return;
            }

            var shader = Shader.Find("Coldfall/SoftMistParticle");
            if (shader == null)
            {
                return;
            }

            _runtimeFlameGo = new GameObject("RuntimeFireFlames");
            _runtimeFlameGo.transform.SetParent(transform, false);
            _runtimeFlameGo.transform.localPosition = new Vector3(0f, -0.22f, 0f);
            _runtimeFlameGo.hideFlags = HideFlags.DontSave;

            var ps = _runtimeFlameGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.90f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.55f, 1.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.24f, 0.46f);
            main.startColor = new Color(0.96f, 0.56f, 0.16f, 0.85f);
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = startLit ? 22f : 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.22f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1.0f, 0.78f, 0.30f), 0f),
                    new GradientColorKey(new Color(0.90f, 0.40f, 0.10f), 0.55f),
                    new GradientColorKey(new Color(0.28f, 0.24f, 0.22f), 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(0.9f, 0.18f),
                    new GradientAlphaKey(0f, 1f),
                });
            col.color = grad;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.85f, 1f, 0.15f));

            var renderer = _runtimeFlameGo.GetComponent<ParticleSystemRenderer>();
            _runtimeFlameMat = new Material(shader) { hideFlags = HideFlags.DontSave };
            _runtimeFlameMat.SetColor("_BaseColor", new Color(1f, 0.62f, 0.22f, 0.90f));
            renderer.sharedMaterial = _runtimeFlameMat;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (startLit) ps.Play();
        }

        private void OnDestroy()
        {
            if (_runtimeFlameMat != null)
            {
                Destroy(_runtimeFlameMat);
                _runtimeFlameMat = null;
            }
        }

        private void OnEnable()
        {
            Active.Add(this);
            Subscribe(SimClockHost.Current);
        }

        private void OnDisable()
        {
            Active.Remove(this);

            if (_clock != null)
            {
                _clock.WorldTick -= OnWorldTick;
                _clock = null;
            }

            // Leave no heat behind in a room whose fire has been unloaded.
            if (room != null)
            {
                room.HeatInput = 0f;
            }
        }

        private void Update()
        {
            if (_clock == null)
            {
                Subscribe(SimClockHost.Current);
            }
        }

        /// <summary>Radiant heat this fire delivers at a world-space point.</summary>
        public float RadiantAt(Vector3 point)
        {
            if (Fire == null || !Fire.IsLit)
            {
                return 0f;
            }

            // Radiant heat does not pass through walls. Crediting it only inside the fire's own
            // room is crude compared with the occlusion docs/03, 3.3 asks for, but it is correct
            // where it matters: standing outside a wall from a stove must feel nothing.
            var thermal = ThermalWorld.Current;
            if (room != null && thermal != null && thermal.RoomAt(point) != room)
            {
                // Still credit heat when player stands very close to the fire inside a slightly offset floor/wall edge.
                if (Vector3.Distance(transform.position, point) > 2.2f)
                {
                    return 0f;
                }
            }

            return Fire.RadiantAt(Vector3.Distance(transform.position, point));
        }

        /// <summary>
        /// Sets the authored values. Used by the greybox scene generator. Pass null for the room
        /// to mean an outdoor fire, which radiates to anyone near it but heats no room.
        /// </summary>
        public void Configure(
            HeatSourceKind sourceKind, float fuel, bool lit, float dryness,
            ThermalVolumeComponent heatedRoom)
        {
            kind = sourceKind;
            startingFuel = fuel;
            startLit = lit;
            fuelDryness = Mathf.Clamp01(dryness);
            room = heatedRoom;
        }

        /// <summary>Lights the fire, if it can be lit.</summary>
        public bool Light() => Fire != null && Fire.Light();

        /// <summary>Puts the fire out.</summary>
        public void Extinguish() => Fire?.Extinguish();

        /// <summary>Adds fuel.</summary>
        public void AddFuel(float kilograms) => Fire?.AddFuel(kilograms);

        private void Subscribe(SimClock clock)
        {
            if (clock == null || _clock != null)
            {
                return;
            }

            _clock = clock;
            _clock.WorldTick += OnWorldTick;
        }

        private void OnWorldTick(double gameSeconds)
        {
            if (Fire == null)
            {
                return;
            }

            Fire.Step(gameSeconds);

            if (room != null)
            {
                room.HeatInput = Fire.RoomPower;
            }
        }

        private void OnDrawGizmos()
        {
            var lit = Application.isPlaying ? IsLit : startLit;
            Gizmos.color = lit ? new Color(0.88f, 0.54f, 0.18f) : new Color(0.35f, 0.35f, 0.33f);
            Gizmos.DrawWireSphere(transform.position, 0.4f);

            if (!lit)
            {
                return;
            }

            // The light radius, which is also roughly how far this advertises the player at night.
            Gizmos.color = new Color(0.88f, 0.54f, 0.18f, 0.25f);
            Gizmos.DrawWireSphere(transform.position, HeatSourceTable.For(kind).LightRadius);
        }
    }
}
