using System.Collections.Generic;
using Coldfall.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace Coldfall.World
{
    /// <summary>
    /// Decoupled world-side interface for anything a zombie can grab in close quarters.
    /// <para>
    /// Allows <c>Coldfall.Agents</c> to initiate a grapple when an attack lands without ever
    /// referencing <c>Coldfall.Player</c> (preserving M2 exit criterion 2).
    /// </para>
    /// </summary>
    public interface IGrabbableTarget
    {
        /// <summary>Current world-space feet position of the target.</summary>
        Vector3 Position { get; }

        /// <summary>
        /// Attempts to grab this target. Sets <paramref name="shovedOff"/> true if the target
        /// countered the grab immediately with a defensive shove.
        /// </summary>
        bool TryReceiveGrab(ZombieFreezing freezing, bool isProneCrawler, out bool shovedOff);
    }

    /// <summary>
    /// World registry of active grabbable entities (the player in single-player; survivors in
    /// future co-op, docs/09, 9.9). Contains zero player-specific types.
    /// </summary>
    public static class GrappleWorldRegistry
    {
        private static readonly List<IGrabbableTarget> Targets = new List<IGrabbableTarget>();

        /// <summary>Registers a grabbable entity on enable.</summary>
        public static void Register(IGrabbableTarget target)
        {
            if (target != null && !Targets.Contains(target))
            {
                Targets.Add(target);
            }
        }

        /// <summary>Unregisters a grabbable entity on disable.</summary>
        public static void Unregister(IGrabbableTarget target)
        {
            Targets.Remove(target);
        }

        /// <summary>
        /// Attempts to grab any registered target within <paramref name="maxReachMetres"/> of
        /// <paramref name="attackerPosition"/>.
        /// </summary>
        public static bool TryGrabWithinRange(
            Vector3 attackerPosition,
            float maxReachMetres,
            ZombieFreezing freezing,
            bool isProneCrawler,
            out bool shovedOff)
        {
            shovedOff = false;
            var maxSq = maxReachMetres * maxReachMetres;

            for (var i = 0; i < Targets.Count; i++)
            {
                var target = Targets[i];
                if (target == null)
                {
                    continue;
                }

                var delta = target.Position - attackerPosition;
                delta.y = 0f;
                if (delta.sqrMagnitude <= maxSq)
                {
                    return target.TryReceiveGrab(freezing, isProneCrawler, out shovedOff);
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Authored district node in the scene for the valley horde meta-simulation (docs/04, 4.5 and
    /// docs/09, 9.4).
    /// </summary>
    public sealed class DistrictNodeComponent : MonoBehaviour
    {
        [SerializeField] private string districtName = "Cross Street";
        [SerializeField] private float radiusMetres = 85f;
        [SerializeField] private int initialPopulation = 12;
        [SerializeField] private float altitudeOffsetCelsius;
        [SerializeField] private bool isConsolidationSink;
        [SerializeField] private List<DistrictNodeComponent> neighbours = new List<DistrictNodeComponent>();
        [SerializeField] private List<Transform> spawnAnchors = new List<Transform>();

        /// <summary>Human-readable district label.</summary>
        public string DistrictName => districtName;

        /// <summary>Index assigned by <see cref="HordeMetaSimHost"/>.</summary>
        public int NodeIndex { get; internal set; } = -1;

        /// <summary>Neighbouring nodes connected by roads, trails or rail cuts.</summary>
        public IReadOnlyList<DistrictNodeComponent> Neighbours => neighbours;

        /// <summary>Authored spawn anchors behind structures or tree lines.</summary>
        public IReadOnlyList<Transform> SpawnAnchors => spawnAnchors;

        /// <summary>Configures a node programmatically during scene setup.</summary>
        public void Configure(
            string label,
            float radius,
            int population,
            float altitudeOffset,
            bool consolidationSink,
            IEnumerable<DistrictNodeComponent> connected,
            IEnumerable<Transform> anchors = null)
        {
            districtName = label;
            radiusMetres = radius;
            initialPopulation = population;
            altitudeOffsetCelsius = altitudeOffset;
            isConsolidationSink = consolidationSink;

            neighbours.Clear();
            if (connected != null)
            {
                neighbours.AddRange(connected);
            }

            spawnAnchors.Clear();
            if (anchors != null)
            {
                spawnAnchors.AddRange(anchors);
            }
        }

        /// <summary>Converts authored inspector fields to the Burst simulation struct.</summary>
        public DistrictNode ToSimNode()
        {
            var p = transform.position;
            return new DistrictNode
            {
                Centre = new float3(p.x, p.y, p.z),
                RadiusMetres = radiusMetres,
                Population = Mathf.Max(0, initialPopulation),
                AltitudeOffsetCelsius = altitudeOffsetCelsius,
                IsConsolidationSink = (byte)(isConsolidationSink ? 1 : 0),
            };
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.75f, 0.42f, 0.24f, 0.55f);
            Gizmos.DrawWireSphere(transform.position, radiusMetres);
            for (var i = 0; i < neighbours.Count; i++)
            {
                if (neighbours[i] != null)
                {
                    Gizmos.DrawLine(transform.position, neighbours[i].transform.position);
                }
            }
        }
    }

    /// <summary>
    /// Persistent bootstrap host driving <see cref="HordeMetaSim"/> on every one-minute world tick
    /// and connecting district attraction to <see cref="NoiseWorld"/>.
    /// </summary>
    [DefaultExecutionOrder(-780)]
    public sealed class HordeMetaSimHost : MonoBehaviour
    {
        public static HordeMetaSimHost Current { get; private set; }

        private DistrictNodeComponent[] _nodeComponents = System.Array.Empty<DistrictNodeComponent>();
        private DistrictNode[] _nodes = System.Array.Empty<DistrictNode>();
        private DistrictEdge[] _edges = System.Array.Empty<DistrictEdge>();
        private SimClock _clock;
        private uint _tickCount;

        /// <summary>Live simulation node array.</summary>
        public DistrictNode[] Nodes => _nodes;

        /// <summary>Live simulation migration edges.</summary>
        public DistrictEdge[] Edges => _edges;

        private void Awake()
        {
            Current = this;
            RebuildGraph();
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

        /// <summary>Collects all <see cref="DistrictNodeComponent"/>s into Burst-ready arrays.</summary>
        public void RebuildGraph()
        {
            _nodeComponents = FindObjectsByType<DistrictNodeComponent>(FindObjectsSortMode.None);
            _nodes = new DistrictNode[_nodeComponents.Length];

            for (var i = 0; i < _nodeComponents.Length; i++)
            {
                _nodeComponents[i].NodeIndex = i;
                _nodes[i] = _nodeComponents[i].ToSimNode();
            }

            var edgeList = new List<DistrictEdge>();
            for (var i = 0; i < _nodeComponents.Length; i++)
            {
                var a = _nodeComponents[i];
                for (var n = 0; n < a.Neighbours.Count; n++)
                {
                    var b = a.Neighbours[n];
                    if (b == null || b.NodeIndex <= i)
                    {
                        continue;
                    }

                    edgeList.Add(new DistrictEdge
                    {
                        NodeA = i,
                        NodeB = b.NodeIndex,
                        LengthMetres = Mathf.Max(60f, Vector3.Distance(a.transform.position, b.transform.position)),
                    });
                }
            }

            _edges = edgeList.ToArray();

            if (NoiseWorld.Current != null)
            {
                NoiseWorld.Current.Districts = _nodes;
            }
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
            if (_nodes.Length == 0)
            {
                return;
            }

            if (NoiseWorld.Current != null && NoiseWorld.Current.Districts != _nodes)
            {
                NoiseWorld.Current.Districts = _nodes;
            }

            _tickCount++;
            var weather = WeatherHost.Current;
            var ambient = weather?.AmbientCelsius ?? 8f;
            var state = weather != null ? weather.Current : WeatherState.Overcast;
            var day = _clock?.Day ?? 1;

            HordeMetaSim.Step(_nodes, _edges, (float)(gameSeconds / 60d), ambient, state, day, _tickCount * 7919u);
        }
    }
}
