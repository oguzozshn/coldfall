using System.Collections.Generic;
using Coldfall.Sim;
using UnityEngine;

namespace Coldfall.World
{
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
