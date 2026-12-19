using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// How tightly a district's population is clumped together. Docs/04-zombies-and-combat.md, 4.5.
    /// </summary>
    public enum AggregationLevel : byte
    {
        /// <summary>Individuals spread thinly across yards, woods and rooms.</summary>
        Scattered = 0,

        /// <summary>Small knots of three to six within shouting distance.</summary>
        Loose = 1,

        /// <summary>Dense packs formed around sustained noise or after day 28 consolidation.</summary>
        Packed = 2,
    }

    /// <summary>
    /// One district node on the valley's coarse meta-simulation graph (~40 nodes in M4).
    /// </summary>
    public struct DistrictNode
    {
        /// <summary>World-space centre of the district.</summary>
        public float3 Centre;

        /// <summary>Approximate radius of the node in metres.</summary>
        public float RadiusMetres;

        /// <summary>Total zombies belonging to this node (materialised or unmaterialised).</summary>
        public int Population;

        /// <summary>Current clumping of this node's population.</summary>
        public AggregationLevel Aggregation;

        /// <summary>Local altitude temperature offset relative to valley floor, in Celsius.</summary>
        public float AltitudeOffsetCelsius;

        /// <summary>Current pull from gunshots, generators, light at night or smoke plumes.</summary>
        public float Attraction;

        /// <summary>Non-zero while local conditions stiffen this district's population.</summary>
        public byte IsStiffened;

        /// <summary>Non-zero for town-centre and highway-corridor nodes that accumulate after day 28.</summary>
        public byte IsConsolidationSink;

        /// <summary>Remaining game minutes of preserved alert state after the player left this node.</summary>
        public float PreservedAlertMinutes;

        /// <summary>Corpses left in this district, tracked for spore haze and the 40-corpse mesh cap.</summary>
        public int CorpseCount;

        /// <summary>True while fleeing across the boundary has not yet laundered pursuit.</summary>
        public bool HasPreservedAlert => PreservedAlertMinutes > 0f;
    }

    /// <summary>
    /// A traversable route (road, trail, tree line or rail cut) joining two <see cref="DistrictNode"/>s.
    /// </summary>
    public struct DistrictEdge
    {
        /// <summary>Index of the first node.</summary>
        public int NodeA;

        /// <summary>Index of the second node.</summary>
        public int NodeB;

        /// <summary>Route length in metres. Longer routes migrate more slowly.</summary>
        public float LengthMetres;

        /// <summary>
        /// Fractional zombies currently walking along the edge (<c>+</c> towards <see cref="NodeB"/>,
        /// <c>-</c> towards <see cref="NodeA"/>). Whole individuals transfer once this crosses +/-1.
        /// </summary>
        public float PendingFlow;
    }

    /// <summary>
    /// Burst world-tick job for the horde meta-simulation of docs/04, 4.5 and docs/09, 9.2.
    /// <para>
    /// Consequences arrive late: a gunshot raises attraction immediately, and over the next eight
    /// to twenty game hours population physically walks along edges into that district. Transfers
    /// move exact integers between <c>NodeA</c> and <c>NodeB</c>, so migration can <b>never</b>
    /// create or destroy a zombie.
    /// </para>
    /// </summary>
    [BurstCompile]
    public struct HordeMetaSimJob : IJob
    {
        /// <summary>Day on which winter consolidation begins. Docs/04, 4.5 and docs/10, M4.</summary>
        public const int ConsolidationStartDay = 28;

        /// <summary>Attraction decay rate per game hour (~7 h half-life).</summary>
        public const float AttractionDecayPerHour = 0.10f;

        /// <summary>Base zombies per game hour per unit of attraction difference on a 250 m road.</summary>
        public const float FlowPerAttractionPerHour = 0.055f;

        /// <summary>District nodes, updated in place.</summary>
        public NativeArray<DistrictNode> Nodes;

        /// <summary>Migration edges, updated in place.</summary>
        public NativeArray<DistrictEdge> Edges;

        /// <summary>Scratch buffer of length <c>Edges.Length</c> so edge evaluation is order-independent.</summary>
        public NativeArray<float> EdgeDeltas;

        /// <summary>Elapsed world-tick time in game minutes (1.0 per standard world tick).</summary>
        public float GameMinutes;

        /// <summary>Valley-floor outdoor air temperature in Celsius.</summary>
        public float ValleyAmbientCelsius;

        /// <summary>Current weather state.</summary>
        public WeatherState Weather;

        /// <summary>Current calendar day (1-based).</summary>
        public int CurrentDay;

        /// <summary>Deterministic tick seed for subtle background drift.</summary>
        public uint TickSeed;

        /// <summary>Advances attraction decay, stiffening, aggregation and edge migration.</summary>
        public void Execute()
        {
            var nodeCount = Nodes.Length;
            var edgeCount = Edges.Length;
            if (nodeCount == 0 || GameMinutes <= 0f)
            {
                return;
            }

            var hours = GameMinutes / 60f;
            var consolidate = CurrentDay >= ConsolidationStartDay;

            // 1. Update node environmental flags and decay timers.
            var decayFactor = math.exp(-AttractionDecayPerHour * hours);
            for (var i = 0; i < nodeCount; i++)
            {
                var node = Nodes[i];
                var localCelsius = ValleyAmbientCelsius + node.AltitudeOffsetCelsius;
                node.IsStiffened = ZombieFreezing.ShouldStiffen(localCelsius, Weather, isIndoors: false)
                    ? (byte)1
                    : (byte)0;

                node.Attraction *= decayFactor;
                if (node.Attraction < 0.01f)
                {
                    node.Attraction = 0f;
                }

                if (node.PreservedAlertMinutes > 0f)
                {
                    node.PreservedAlertMinutes = math.max(0f, node.PreservedAlertMinutes - GameMinutes);
                }

                node.Aggregation = ComputeAggregation(node.Population, node.Attraction, consolidate);
                Nodes[i] = node;
            }

            if (edgeCount == 0 || EdgeDeltas.Length < edgeCount)
            {
                return;
            }

            // 2. Compute desired flow deltas from a frozen snapshot of Nodes.
            var seed = TickSeed == 0u ? 0x9E3779B9u : TickSeed;
            var random = new Unity.Mathematics.Random(seed);

            for (var e = 0; e < edgeCount; e++)
            {
                var edge = Edges[e];
                if (edge.NodeA < 0 || edge.NodeA >= nodeCount || edge.NodeB < 0 || edge.NodeB >= nodeCount
                    || edge.NodeA == edge.NodeB)
                {
                    EdgeDeltas[e] = 0f;
                    continue;
                }

                var a = Nodes[edge.NodeA];
                var b = Nodes[edge.NodeB];

                var pullA = EffectivePull(a, consolidate);
                var pullB = EffectivePull(b, consolidate);
                var diff = pullB - pullA;

                // Gentle background drift so quiet districts still breathe slowly over days.
                var drift = random.NextFloat(-0.18f, 0.18f);
                var rawRatePerHour = diff * FlowPerAttractionPerHour + drift;

                // Longer routes take proportionally longer to walk.
                var distanceScale = 250f / math.max(60f, edge.LengthMetres);

                // Stiffened source populations trudge at 1.8 / 3.2 of normal speed.
                var sourceStiff = rawRatePerHour >= 0f ? a.IsStiffened != 0 : b.IsStiffened != 0;
                var speedScale = sourceStiff
                    ? ZombieFreezing.StiffenedPursuitSpeed / ZombieFreezing.NormalPursuitSpeed
                    : 1f;

                EdgeDeltas[e] = rawRatePerHour * distanceScale * speedScale * hours;
            }

            // 3. Accumulate fractional travel and move whole individuals while strictly conserving population.
            for (var e = 0; e < edgeCount; e++)
            {
                var edge = Edges[e];
                if (edge.NodeA < 0 || edge.NodeA >= nodeCount || edge.NodeB < 0 || edge.NodeB >= nodeCount
                    || edge.NodeA == edge.NodeB)
                {
                    continue;
                }

                edge.PendingFlow = math.clamp(edge.PendingFlow + EdgeDeltas[e], -25f, 25f);

                if (edge.PendingFlow >= 1f)
                {
                    var source = Nodes[edge.NodeA];
                    var dest = Nodes[edge.NodeB];
                    var move = math.min(source.Population, (int)math.floor(edge.PendingFlow));

                    if (move > 0)
                    {
                        source.Population -= move;
                        dest.Population += move;
                        Nodes[edge.NodeA] = source;
                        Nodes[edge.NodeB] = dest;
                        edge.PendingFlow -= move;
                    }
                    else if (source.Population == 0)
                    {
                        edge.PendingFlow = 0f;
                    }
                }
                else if (edge.PendingFlow <= -1f)
                {
                    var source = Nodes[edge.NodeB];
                    var dest = Nodes[edge.NodeA];
                    var move = math.min(source.Population, (int)math.floor(-edge.PendingFlow));

                    if (move > 0)
                    {
                        source.Population -= move;
                        dest.Population += move;
                        Nodes[edge.NodeB] = source;
                        Nodes[edge.NodeA] = dest;
                        edge.PendingFlow += move;
                    }
                    else if (source.Population == 0)
                    {
                        edge.PendingFlow = 0f;
                    }
                }

                Edges[e] = edge;
            }
        }

        private static float EffectivePull(DistrictNode node, bool consolidate)
        {
            var pull = node.Attraction;

            if (consolidate)
            {
                // From day 28 populations merge towards the town centre, the highway corridor, and
                // existing larger packs, emptying the rural fringes between them.
                if (node.IsConsolidationSink != 0)
                {
                    pull += 14f;
                }

                pull += math.min(12f, node.Population * 0.18f);
            }

            return pull;
        }

        private static AggregationLevel ComputeAggregation(int population, float attraction, bool consolidate)
        {
            if (population <= 3)
            {
                return AggregationLevel.Scattered;
            }

            if (consolidate && population >= 12 || attraction >= 25f && population >= 10 || population >= 30)
            {
                return AggregationLevel.Packed;
            }

            return population >= 8 || attraction >= 10f
                ? AggregationLevel.Loose
                : AggregationLevel.Scattered;
        }
    }

    /// <summary>
    /// Managed rules and entry points for the horde meta-simulation (docs/04, 4.5 and docs/09, 9.8).
    /// </summary>
    public static class HordeMetaSim
    {
        /// <summary>Hard performance cap on live materialised agents. Docs/04, 4.5 and docs/09, 9.8.</summary>
        public const int MaxLiveAgents = 120;

        /// <summary>Minimum distance from the player at which a spawn anchor may materialise an agent.</summary>
        public const float MinMaterializeDistanceMetres = 25f;

        /// <summary>Game minutes for which alert and aggregation persist after leaving a node.</summary>
        public const float PreservedPursuitMinutes = 10f;

        /// <summary>District corpse cap above which oldest bodies collapse to static meshes. Docs/04, 4.10.</summary>
        public const int DynamicCorpseCapPerNode = 40;

        /// <summary>Runs one meta-simulation step over managed arrays.</summary>
        public static void Step(
            DistrictNode[] nodes,
            DistrictEdge[] edges,
            float gameMinutes,
            float valleyAmbientCelsius,
            WeatherState weather,
            int currentDay,
            uint tickSeed = 1u)
        {
            if (nodes == null || nodes.Length == 0 || gameMinutes <= 0f)
            {
                return;
            }

            edges ??= Array.Empty<DistrictEdge>();

            var nativeNodes = new NativeArray<DistrictNode>(nodes, Allocator.TempJob);
            var nativeEdges = new NativeArray<DistrictEdge>(edges, Allocator.TempJob);
            var nativeDeltas = new NativeArray<float>(math.max(1, edges.Length), Allocator.TempJob);

            try
            {
                new HordeMetaSimJob
                {
                    Nodes = nativeNodes,
                    Edges = nativeEdges,
                    EdgeDeltas = nativeDeltas,
                    GameMinutes = gameMinutes,
                    ValleyAmbientCelsius = valleyAmbientCelsius,
                    Weather = weather,
                    CurrentDay = currentDay,
                    TickSeed = tickSeed,
                }.Run();

                nativeNodes.CopyTo(nodes);
                if (edges.Length > 0)
                {
                    nativeEdges.CopyTo(edges);
                }
            }
            finally
            {
                nativeNodes.Dispose();
                nativeEdges.Dispose();
                nativeDeltas.Dispose();
            }
        }

        /// <summary>
        /// Raises district attraction from a loud noise event (shotgun, pistol, car alarm,
        /// generator, breaking glass). Quiet footsteps do not reshape the valley graph.
        /// </summary>
        public static void ApplyNoiseAttraction(DistrictNode[] nodes, NoiseEvent noise)
        {
            if (nodes == null || noise.Radius < 30f)
            {
                return;
            }

            // A 320 m shotgun blast adds ~64 attraction at the origin node and tapers across neighbours.
            var peakAttraction = noise.Radius * 0.20f;
            var reach = noise.Radius * 1.5f;

            for (var i = 0; i < nodes.Length; i++)
            {
                var distance = math.distance(nodes[i].Centre, noise.Position);
                var effectiveDist = math.max(0f, distance - nodes[i].RadiusMetres);
                if (effectiveDist > reach)
                {
                    continue;
                }

                var falloff = 1f - effectiveDist / reach;
                nodes[i].Attraction += peakAttraction * falloff * falloff;
            }
        }

        /// <summary>Total population across every district node.</summary>
        public static int TotalPopulation(DistrictNode[] nodes)
        {
            if (nodes == null)
            {
                return 0;
            }

            var total = 0;
            for (var i = 0; i < nodes.Length; i++)
            {
                total += nodes[i].Population;
            }

            return total;
        }

        /// <summary>
        /// How many agents may be materialised when entering <paramref name="node"/> given
        /// <paramref name="alreadyLiveCount"/> live agents elsewhere in the streaming ring.
        /// </summary>
        public static int MaterializeBudget(DistrictNode node, int alreadyLiveCount)
        {
            var remainingCap = math.max(0, MaxLiveAgents - math.max(0, alreadyLiveCount));
            return math.min(math.max(0, node.Population), remainingCap);
        }

        /// <summary>
        /// Records a node dematerialisation when the player leaves its streaming ring, preserving
        /// alert status for ten game-minutes so crossing a boundary never launders pursuit.
        /// </summary>
        public static void Dematerialize(ref DistrictNode node, int survivingLiveAgents, bool anyWasAlerted)
        {
            node.Population = math.max(0, survivingLiveAgents);
            if (anyWasAlerted)
            {
                node.PreservedAlertMinutes = PreservedPursuitMinutes;
            }
        }

        /// <summary>
        /// True if an authored spawn anchor is legal right now: outside the player's camera frustum
        /// cone and at least 25 m away (docs/04, 4.5).
        /// </summary>
        public static bool CanMaterializeAnchor(
            float3 anchor,
            float3 playerPosition,
            float3 playerForward,
            float horizontalFovDegrees = 90f)
        {
            var toAnchor = anchor - playerPosition;
            var distance = math.length(toAnchor);
            if (distance < MinMaterializeDistanceMetres)
            {
                return false;
            }

            var flatForward = new float2(playerForward.x, playerForward.z);
            var flatToAnchor = new float2(toAnchor.x, toAnchor.z);
            var fLen = math.length(flatForward);
            var aLen = math.length(flatToAnchor);

            if (fLen <= 1e-4f || aLen <= 1e-4f)
            {
                return true;
            }

            // A small margin outside the camera's horizontal FOV prevents edge-of-screen pop-in.
            var halfFovRadians = math.radians(math.clamp(horizontalFovDegrees * 0.5f + 8f, 5f, 175f));
            var cosAngle = math.dot(flatForward / fLen, flatToAnchor / aLen);
            return cosAngle < math.cos(halfFovRadians);
        }
    }
}
