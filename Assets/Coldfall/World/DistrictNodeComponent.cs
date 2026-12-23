using System.Collections.Generic;
using Coldfall.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace Coldfall.World
{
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
}
