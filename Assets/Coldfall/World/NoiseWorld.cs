using System.Collections.Generic;
using Coldfall.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace Coldfall.World
{
    /// <summary>
    /// Scene host for the authoritative <see cref="NoiseBuffer"/>, the 4 m <see cref="ScentGrid"/>,
    /// and the sound-occluding wall boxes read by <see cref="ZombiePerceptionJob"/>.
    /// <para>
    /// Mirrors <see cref="ThermalWorld"/>: holds no reference to <c>Coldfall.Player</c>, so every
    /// noise producer writes into <see cref="Emit"/> and every agent reads only from here.
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(-790)]
    public sealed class NoiseWorld : MonoBehaviour
    {
        [Tooltip("Width and height of the 4 m scent grid in cells. 375 cells = 1.5 km.")]
        [SerializeField] private int scentGridResolution = 128;

        /// <summary>The active instance, or null outside play mode.</summary>
        public static NoiseWorld Current { get; private set; }

        private readonly List<OccluderBox> _wallList = new List<OccluderBox>();
        private OccluderBox[] _walls = System.Array.Empty<OccluderBox>();
        private SimClock _clock;

        /// <summary>The authoritative 10-second noise ring buffer.</summary>
        public NoiseBuffer Buffer { get; } = new NoiseBuffer(256);

        /// <summary>The valley scent grid, diffused every ten game-minutes.</summary>
        public ScentGrid Scent { get; private set; }

        /// <summary>Zero-allocation persistent Burst batch simulator for up to 120 live agents.</summary>
        public ZombieBatchSimulator BatchPerception { get; private set; }

        /// <summary>Optional district nodes fed loud attraction events on the world graph.</summary>
        public DistrictNode[] Districts { get; set; }

        /// <summary>Snapshot of solid wall and closed-portal boxes for Burst perception.</summary>
        public OccluderBox[] Walls => _walls;

        private void Awake()
        {
            Current = this;
            var res = Mathf.Max(16, scentGridResolution);
            var pos = transform.position;
            Scent = new ScentGrid(res, res, ScentGrid.DefaultCellSizeMetres, new float2(pos.x, pos.z));
            BatchPerception = new ZombieBatchSimulator(HordeMetaSim.MaxLiveAgents);
            RebuildOccluders();
        }

        private void OnEnable()
        {
            Subscribe(SimClockHost.Current);
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void OnDestroy()
        {
            Unsubscribe();
            Scent?.Dispose();
            Scent = null;
            BatchPerception?.Dispose();
            BatchPerception = null;

            if (Current == this)
            {
                Current = null;
            }
        }

        private void Update()
        {
            if (_clock == null)
            {
                Subscribe(SimClockHost.Current);
            }
        }

        /// <summary>
        /// Emits a noise event at <paramref name="position"/> and feeds district attraction if loud.
        /// </summary>
        public void Emit(Vector3 position, float radiusMetres, NoiseType type)
        {
            if (radiusMetres <= 0f)
            {
                return;
            }

            var now = SimClockHost.Current?.ElapsedGameSeconds ?? Time.timeAsDouble;
            var pos = new float3(position.x, position.y, position.z);
            Buffer.Emit(pos, radiusMetres, type, now);

            if (Districts != null && radiusMetres >= 30f)
            {
                HordeMetaSim.ApplyNoiseAttraction(Districts, new NoiseEvent(pos, radiusMetres, type, now));
            }
        }

        /// <summary>
        /// Deposits scent at a Unity world-space <see cref="Vector3"/>, keeping callers such as
        /// <c>Coldfall.Player</c> free of a <c>Unity.Mathematics</c> dependency.
        /// </summary>
        public void DepositScent(Vector3 position, float baseAmount = 0.18f, float bleedPerHour = 0f, bool isCooking = false)
        {
            Scent?.Deposit(new float3(position.x, position.y, position.z), baseAmount, bleedPerHour, isCooking);
        }

        /// <summary>
        /// Counts how many sound-blocking walls and closed/boarded portals sit between two points.
        /// </summary>
        public int WallsBetween(Vector3 from, Vector3 to)
        {
            var a = new float3(from.x, from.y, from.z);
            var b = new float3(to.x, to.y, to.z);
            var count = 0;

            for (var i = 0; i < _walls.Length; i++)
            {
                if (_walls[i].IntersectsSegment(a, b))
                {
                    count++;
                }
            }

            return count;
        }

        /// <summary>
        /// Scans static wall geometry and closed/boarded thermal portals into <see cref="Walls"/>.
        /// </summary>
        public void RebuildOccluders()
        {
            _wallList.Clear();

            var colliders = FindObjectsByType<BoxCollider>(FindObjectsSortMode.None);
            for (var i = 0; i < colliders.Length; i++)
            {
                var box = colliders[i];
                if (box == null || box.isTrigger || !box.gameObject.isStatic)
                {
                    continue;
                }

                // Skip flat ground slabs so horizontal hearing rays do not graze the floor.
                var bounds = box.bounds;
                if (bounds.size.y < 0.7f && (bounds.size.x > 4f || bounds.size.z > 4f))
                {
                    continue;
                }

                _wallList.Add(new OccluderBox(
                    new float3(bounds.min.x, bounds.min.y, bounds.min.z),
                    new float3(bounds.max.x, bounds.max.y, bounds.max.z)));
            }

            var portals = FindObjectsByType<ThermalPortalComponent>(FindObjectsSortMode.None);
            for (var i = 0; i < portals.Length; i++)
            {
                var portal = portals[i];
                if (portal == null)
                {
                    continue;
                }

                // Open and broken openings let sound pass freely; closed, boarded and sealed ones attenuate it.
                if (portal.State == PortalState.Open || portal.State == PortalState.Broken)
                {
                    continue;
                }

                var p = portal.transform.position;
                _wallList.Add(OccluderBox.FromCentreAndSize(
                    new float3(p.x, p.y, p.z),
                    new float3(1.1f, 2.1f, 0.30f)));
            }

            _walls = _wallList.ToArray();
            BatchPerception?.SetWalls(_walls);
        }

        private void Subscribe(SimClock clock)
        {
            if (clock == null || _clock != null)
            {
                return;
            }

            _clock = clock;
            _clock.WorldTick += OnWorldTick;
        }

        private void Unsubscribe()
        {
            if (_clock == null)
            {
                return;
            }

            _clock.WorldTick -= OnWorldTick;
            _clock = null;
        }

        private void OnWorldTick(double gameSeconds)
        {
            RebuildOccluders();

            if (Scent == null)
            {
                return;
            }

            var weather = WeatherHost.Current;
            var state = weather != null ? weather.Current : WeatherState.Overcast;
            var celsius = weather?.AmbientCelsius ?? 8f;
            Scent.AdvanceMinutes((float)(gameSeconds / 60d), state, celsius);
        }
    }
}
