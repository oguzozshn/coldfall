using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The six active districts plus the sealed County Fairground of docs/05-world-and-map.md, 5.2.
    /// </summary>
    public enum ValleyDistrictKind : byte
    {
        MillRow = 0,
        CrossStreet = 1,
        HallowDam = 2,
        WestridgePines = 3,
        EastcutQuarry = 4,
        TheNarrows = 5,
        CountyFairground = 6,
    }

    /// <summary>
    /// The seven authored skyline landmarks of docs/05-world-and-map.md, 5.3.
    /// Navigation without a minimap relies on seeing at least two of these from any outdoor spot.
    /// </summary>
    public enum ValleyLandmarkKind : byte
    {
        HallowDamWall = 0,
        FireLookoutTower = 1,
        ChurchSteeple = 2,
        QuarryScarAndCrane = 3,
        GrainSilo = 4,
        PinewoodWaterTower = 5,
        FairgroundFerrisWheel = 6,
    }

    /// <summary>Immutable descriptor for one of the seven districts.</summary>
    public readonly struct ValleyDistrictSpec
    {
        public ValleyDistrictKind Kind { get; }
        public string Id { get; }
        public string SignageName { get; }
        public float2 CentreXZ { get; }
        public float2 SizeXZ { get; }
        public float AltitudeCelsiusOffset { get; }
        public float BaseWindMultiplier { get; }
        public bool IsSealedSporeZone { get; }

        public ValleyDistrictSpec(
            ValleyDistrictKind kind,
            string id,
            string signageName,
            float2 centreXZ,
            float2 sizeXZ,
            float altitudeCelsiusOffset,
            float baseWindMultiplier,
            bool isSealedSporeZone = false)
        {
            Kind = kind;
            Id = id;
            SignageName = signageName;
            CentreXZ = centreXZ;
            SizeXZ = sizeXZ;
            AltitudeCelsiusOffset = altitudeCelsiusOffset;
            BaseWindMultiplier = baseWindMultiplier;
            IsSealedSporeZone = isSealedSporeZone;
        }

        public bool ContainsXZ(float2 xz)
        {
            var half = SizeXZ * 0.5f;
            return math.abs(xz.x - CentreXZ.x) <= half.x && math.abs(xz.y - CentreXZ.y) <= half.y;
        }
    }

    /// <summary>Immutable descriptor for one of the seven skyline landmarks.</summary>
    public readonly struct ValleyLandmarkSpec
    {
        public ValleyLandmarkKind Kind { get; }
        public string DisplayName { get; }
        public float3 BasePosition { get; }
        public float StructureHeightMetres { get; }
        public float3 ApexPosition => BasePosition + new float3(0f, StructureHeightMetres, 0f);
        public float MaxClearSightDistanceMetres { get; }

        public ValleyLandmarkSpec(
            ValleyLandmarkKind kind,
            string displayName,
            float3 basePosition,
            float structureHeightMetres,
            float maxClearSightDistanceMetres = 2200f)
        {
            Kind = kind;
            DisplayName = displayName;
            BasePosition = basePosition;
            StructureHeightMetres = structureHeightMetres;
            MaxClearSightDistanceMetres = maxClearSightDistanceMetres;
        }
    }

    /// <summary>Information gathered by climbing the Westridge Fire Lookout Tower (docs/05, 5.3).</summary>
    public readonly struct LookoutObservationReport
    {
        public IReadOnlyList<float3> VisibleSmokePlumes { get; }
        public WeatherState IncomingFrontState { get; }
        public float2 IncomingFrontWindDirectionXZ { get; }
        public bool FairgroundSporeHazeVisible { get; }
        public IReadOnlyList<ValleyLandmarkKind> VisibleLandmarks { get; }

        public LookoutObservationReport(
            IReadOnlyList<float3> visibleSmokePlumes,
            WeatherState incomingFrontState,
            float2 incomingFrontWindDirectionXZ,
            bool fairgroundSporeHazeVisible,
            IReadOnlyList<ValleyLandmarkKind> visibleLandmarks)
        {
            VisibleSmokePlumes = visibleSmokePlumes;
            IncomingFrontState = incomingFrontState;
            IncomingFrontWindDirectionXZ = incomingFrontWindDirectionXZ;
            FairgroundSporeHazeVisible = fairgroundSporeHazeVisible;
            VisibleLandmarks = visibleLandmarks;
        }
    }

    /// <summary>
    /// Authoritative 1.5 x 1.5 km bowl terrain heightfield, 7 districts, 40-node horde
    /// meta-simulation graph, and 7 skyline landmarks of Hallow Valley (docs/05-world-and-map.md, 5.1-5.3).
    /// </summary>
    public static class ValleyTopologyAndLandmarks
    {
        /// <summary>Authoritative region width and length in metres (1.5 x 1.5 km).</summary>
        public const float RegionExtentMetres = 1500f;

        /// <summary>Half-extent from valley origin (-750..+750 m).</summary>
        public const float HalfExtentMetres = 750f;

        /// <summary>Water/ice surface elevation of Hallow Reservoir at the north end of the bowl.</summary>
        public const float ReservoirSurfaceElevationY = 14.0f;

        /// <summary>Authoritative 40 meta-simulation nodes across the valley (docs/05, 5.2 &amp; docs/09, 9.4).</summary>
        public const int CanonicalDistrictNodeCount = 40;

        /// <summary>World-space position of the Hallow Dam auxiliary diesel generator.</summary>
        public static readonly float3 DamGeneratorWorldPosition =
            new float3(-35f, SampleTerrainHeight(-35f, 595f) + 1.0f, 595f);

        /// <summary>World-space position of the EMS truck parked outside the sealed County Fairground gate.</summary>
        public static readonly float3 FairgroundGateEmsTruckPosition =
            new float3(222f, SampleTerrainHeight(222f, 45f), 45f);

        private static readonly ValleyDistrictSpec[] DistrictsList;
        private static readonly ValleyLandmarkSpec[] LandmarksList;

        static ValleyTopologyAndLandmarks()
        {
            DistrictsList = new[]
            {
                new ValleyDistrictSpec(
                    ValleyDistrictKind.MillRow, "mill_row", "Mill Row",
                    new float2(-40f, -210f), new float2(300f, 250f),
                    altitudeCelsiusOffset: 0f, baseWindMultiplier: 0.75f),

                new ValleyDistrictSpec(
                    ValleyDistrictKind.CrossStreet, "cross_street", "Cross Street",
                    new float2(0f, 40f), new float2(250f, 200f),
                    altitudeCelsiusOffset: 0f, baseWindMultiplier: 1.15f),

                new ValleyDistrictSpec(
                    ValleyDistrictKind.HallowDam, "hallow_dam", "Hallow Dam",
                    new float2(0f, 590f), new float2(200f, 200f),
                    altitudeCelsiusOffset: -2.0f, baseWindMultiplier: 1.55f),

                new ValleyDistrictSpec(
                    ValleyDistrictKind.WestridgePines, "westridge_pines", "Westridge Pines",
                    new float2(-460f, 20f), new float2(500f, 700f),
                    altitudeCelsiusOffset: -6.0f, baseWindMultiplier: 1.45f),

                new ValleyDistrictSpec(
                    ValleyDistrictKind.EastcutQuarry, "eastcut_quarry", "Eastcut Quarry",
                    new float2(475f, 95f), new float2(350f, 400f),
                    altitudeCelsiusOffset: -4.0f, baseWindMultiplier: 1.70f),

                new ValleyDistrictSpec(
                    ValleyDistrictKind.TheNarrows, "the_narrows", "The Narrows",
                    new float2(20f, -520f), new float2(280f, 380f),
                    altitudeCelsiusOffset: -0.5f, baseWindMultiplier: 1.60f),

                new ValleyDistrictSpec(
                    ValleyDistrictKind.CountyFairground, "county_fairground", "Hallow County Fairground",
                    new float2(305f, 45f), new float2(160f, 180f),
                    altitudeCelsiusOffset: 0f, baseWindMultiplier: 1.00f, isSealedSporeZone: true),
            };

            LandmarksList = new[]
            {
                // 1. Hallow Dam concrete wall & crest gantry (North reference)
                new ValleyLandmarkSpec(
                    ValleyLandmarkKind.HallowDamWall,
                    "Hallow Dam Wall",
                    new float3(0f, SampleTerrainHeight(0f, 625f), 625f),
                    structureHeightMetres: 48f),

                // 2. Fire lookout tower atop the western ridge (Valley-wide observation reference)
                new ValleyLandmarkSpec(
                    ValleyLandmarkKind.FireLookoutTower,
                    "Westridge Fire Lookout Tower",
                    new float3(-545f, SampleTerrainHeight(-545f, 110f), 110f),
                    structureHeightMetres: 34f),

                // 3. White clapboard church steeple in Cross Street (Town-centre reference)
                new ValleyLandmarkSpec(
                    ValleyLandmarkKind.ChurchSteeple,
                    "Cross Street Church Steeple",
                    new float3(-25f, SampleTerrainHeight(-25f, 68f), 68f),
                    structureHeightMetres: 36f),

                // 4. Quarry scar & derrick crane cut into the eastern slope (East reference)
                new ValleyLandmarkSpec(
                    ValleyLandmarkKind.QuarryScarAndCrane,
                    "Eastcut Quarry Scar & Crane",
                    new float3(520f, SampleTerrainHeight(520f, 125f), 125f),
                    structureHeightMetres: 44f),

                // 5. Tall galvanized grain silo between Mill Row and the state highway
                new ValleyLandmarkSpec(
                    ValleyLandmarkKind.GrainSilo,
                    "Mill Row Feed & Grain Silo",
                    new float3(68f, SampleTerrainHeight(68f, -195f), -195f),
                    structureHeightMetres: 32f),

                // 6. Pinewood water tower along The Narrows southern highway corridor
                new ValleyLandmarkSpec(
                    ValleyLandmarkKind.PinewoodWaterTower,
                    "Pinewood Water Tower",
                    new float3(-75f, SampleTerrainHeight(-75f, -470f), -470f),
                    structureHeightMetres: 38f),

                // 7. Ferris wheel rising above the spore haze of the sealed County Fairground
                new ValleyLandmarkSpec(
                    ValleyLandmarkKind.FairgroundFerrisWheel,
                    "Fairground Ferris Wheel",
                    new float3(310f, SampleTerrainHeight(310f, 50f), 50f),
                    structureHeightMetres: 35f),
            };
        }

        public static IReadOnlyList<ValleyDistrictSpec> Districts => DistrictsList;
        public static IReadOnlyList<ValleyLandmarkSpec> Landmarks => LandmarksList;

        /// <summary>
        /// Continuous, differentiable bowl heightfield (in metres ASL) for any <c>(x, z)</c> inside
        /// the 1.5 x 1.5 km valley (docs/05, 5.1: flat N-S river/highway floor, rising eastern and
        /// western ridges, northern reservoir basin behind Hallow Dam, and flooded Narrows underpass dip).
        /// </summary>
        public static float SampleTerrainHeight(float x, float z)
        {
            var nx = math.clamp(x / HalfExtentMetres, -1.05f, 1.05f);
            var nz = math.clamp(z / HalfExtentMetres, -1.05f, 1.05f);

            // Base valley floor gently slopes down from north (18 m) to south (14 m),
            // while east/west ridges curve smoothly up to ~95-115 m at the rim of the bowl.
            var floorY = 16.0f + nz * 2.2f;
            var eastWestBowl = 86.0f * math.pow(math.abs(nx), 2.35f);
            var northSouthRim = 28.0f * math.pow(math.max(0f, math.abs(nz) - 0.72f) / 0.28f, 2.0f);

            // Northern Hallow Reservoir depression (north of z = 340..560, central channel).
            var lakeFactorX = math.saturate(1f - math.abs(x) / 210f);
            var lakeFactorZ = math.saturate(1f - math.abs(z - 455f) / 115f);
            var reservoirDip = 7.5f * lakeFactorX * lakeFactorZ;

            // Southern Narrows highway underpass dip around (15, -410), which floods 2.2 m deep on Days 3-4.
            var underpassDist = math.length(new float2((x - 15f) / 36f, (z + 410f) / 42f));
            var underpassDip = underpassDist < 1f ? 3.2f * (1f - underpassDist * underpassDist) : 0f;

            // Mild deterministic rolling micro-relief so hills read organically without blocking sightlines.
            var rolling = 1.6f * math.sin(x * 0.011f) * math.cos(z * 0.009f);

            return floorY + eastWestBowl + northSouthRim - reservoirDip - underpassDip + rolling;
        }

        /// <summary>True if <paramref name="xz"/> lies within the playable 1.5 x 1.5 km valley bowl.</summary>
        public static bool IsInsideValleyBounds(float2 xz) =>
            math.abs(xz.x) <= HalfExtentMetres && math.abs(xz.y) <= HalfExtentMetres;

        /// <summary>
        /// True if <paramref name="xz"/> is inside the fenced, spore-hazed County Fairground
        /// interior (sealed in the vertical slice; perimeter &amp; gate EMS truck remain walkable).
        /// </summary>
        public static bool IsInsideSealedFairgroundFence(float2 xz)
        {
            var fg = DistrictsList[(int)ValleyDistrictKind.CountyFairground];
            var innerHalf = fg.SizeXZ * 0.5f - new float2(6f, 6f);
            return math.abs(xz.x - fg.CentreXZ.x) < innerHalf.x
                   && math.abs(xz.y - fg.CentreXZ.y) < innerHalf.y;
        }

        /// <summary>True if <paramref name="xz"/> lies on open Hallow Reservoir water/ice.</summary>
        public static bool IsOnHallowReservoir(float2 xz) =>
            SampleTerrainHeight(xz.x, xz.y) < ReservoirSurfaceElevationY - 0.35f && xz.y > 320f && xz.y < 575f;

        /// <summary>True if <paramref name="xz"/> lies inside The Narrows highway underpass basin.</summary>
        public static bool IsInNarrowsUnderpass(float2 xz) =>
            math.length(new float2((xz.x - 15f) / 30f, (xz.y + 410f) / 36f)) <= 1f;

        /// <summary>Resolves which district owns <paramref name="xz"/> (defaults to nearest district).</summary>
        public static ValleyDistrictSpec ResolveDistrictAt(float2 xz)
        {
            // Check sealed fairground first since it sits east of Cross Street.
            var fg = DistrictsList[(int)ValleyDistrictKind.CountyFairground];
            if (fg.ContainsXZ(xz))
            {
                return fg;
            }

            for (var i = 0; i < DistrictsList.Length - 1; i++)
            {
                if (DistrictsList[i].ContainsXZ(xz))
                {
                    return DistrictsList[i];
                }
            }

            var bestIdx = 0;
            var bestDist = float.MaxValue;
            for (var i = 0; i < DistrictsList.Length - 1; i++)
            {
                var d = math.distancesq(xz, DistrictsList[i].CentreXZ);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestIdx = i;
                }
            }

            return DistrictsList[bestIdx];
        }

        /// <summary>
        /// Computes visible skyline landmarks from <paramref name="observerPos"/> using weather
        /// visibility and terrain-horizon ray marching (docs/05, 5.3 and M4 exit criterion 1:
        /// at least two named landmarks visible from every outdoor position in clear weather).
        /// </summary>
        public static List<ValleyLandmarkKind> GetVisibleLandmarks(
            float3 observerPos,
            WeatherState weather = WeatherState.ClearCool)
        {
            var visible = new List<ValleyLandmarkKind>(7);
            var eye = new float3(
                observerPos.x,
                math.max(observerPos.y, SampleTerrainHeight(observerPos.x, observerPos.z)) + 1.68f,
                observerPos.z);

            var weatherVis = WeatherTable.For(weather).VisibilityMetres;
            // Clear weather lets skyline silhouettes read across the entire 1.5 km bowl; fog/blizzard clips to visibility.
            var clearSkylineMultiplier = weatherVis >= 250f ? 6.0f : 1.35f;
            var maxWeatherDist = weatherVis * clearSkylineMultiplier;

            for (var i = 0; i < LandmarksList.Length; i++)
            {
                var lm = LandmarksList[i];
                var apex = lm.ApexPosition;
                var dist = math.distance(eye, apex);
                if (dist > math.min(lm.MaxClearSightDistanceMetres, maxWeatherDist))
                {
                    continue;
                }

                if (HasTerrainLineOfSight(eye, apex))
                {
                    visible.Add(lm.Kind);
                }
            }

            return visible;
        }

        /// <summary>Convenience count of landmarks visible from <c>(x, z)</c> on the outdoor terrain surface.</summary>
        public static int CountVisibleLandmarksAtXZ(float x, float z, WeatherState weather = WeatherState.ClearCool)
        {
            var pos = new float3(x, SampleTerrainHeight(x, z), z);
            return GetVisibleLandmarks(pos, weather).Count;
        }

        /// <summary>
        /// Produces the intelligence report earned by climbing the Westridge Fire Lookout Tower
        /// (docs/05-world-and-map.md, 5.3).
        /// </summary>
        public static LookoutObservationReport ObserveFromFireLookoutTower(
            WeatherSystem weatherSystem,
            IReadOnlyList<float3> activeCampfireAndChimneyPositions = null)
        {
            var tower = LandmarksList[(int)ValleyLandmarkKind.FireLookoutTower];
            var currentWeather = weatherSystem != null ? weatherSystem.Current : WeatherState.ClearCool;
            var nextFront = weatherSystem != null ? weatherSystem.Next : currentWeather;
            var windDir = new float2(0.78f, -0.62f);

            var plumes = new List<float3>();
            if (activeCampfireAndChimneyPositions != null)
            {
                for (var i = 0; i < activeCampfireAndChimneyPositions.Count; i++)
                {
                    plumes.Add(activeCampfireAndChimneyPositions[i]);
                }
            }

            var visibleLandmarks = GetVisibleLandmarks(tower.ApexPosition, currentWeather);
            var fairgroundHazeVisible = WeatherTable.For(currentWeather).VisibilityMetres >= 100f;

            return new LookoutObservationReport(
                plumes,
                nextFront,
                windDir,
                fairgroundHazeVisible,
                visibleLandmarks);
        }

        /// <summary>
        /// Builds the canonical 40-node <see cref="DistrictNode"/> and <see cref="DistrictEdge"/>
        /// valley meta-simulation graph plus spawn anchors (docs/05, 5.2 and docs/09, 9.4).
        /// Total initial zombie population is conserved across migration (620 zombies valley-wide).
        /// </summary>
        public static void BuildCanonicalDistrictGraph(
            out DistrictNode[] nodes,
            out DistrictEdge[] edges,
            out float3[][] spawnAnchorsPerNode,
            out ValleyDistrictKind[] nodeDistricts)
        {
            var localNodes = new DistrictNode[CanonicalDistrictNodeCount];
            var localAnchors = new float3[CanonicalDistrictNodeCount][];
            var localDistricts = new ValleyDistrictKind[CanonicalDistrictNodeCount];

            var idx = 0;
            void AddGridNodes(
                ValleyDistrictKind kind,
                float2 centre,
                int cols,
                int rows,
                float spacingX,
                float spacingZ,
                int basePop,
                AggregationLevel agg,
                float tempOffset,
                bool consolidationSink)
            {
                for (var r = 0; r < rows; r++)
                {
                    for (var c = 0; c < cols; c++)
                    {
                        var ox = (c - (cols - 1) * 0.5f) * spacingX;
                        var oz = (r - (rows - 1) * 0.5f) * spacingZ;
                        var x = centre.x + ox;
                        var z = centre.y + oz;
                        var y = SampleTerrainHeight(x, z);

                        localNodes[idx] = new DistrictNode
                        {
                            Centre = new float3(x, y, z),
                            RadiusMetres = 58f,
                            Population = basePop + ((idx % 3) * 2),
                            Aggregation = agg,
                            AltitudeOffsetCelsius = tempOffset,
                            Attraction = consolidationSink ? 2.5f : 0.5f,
                            IsConsolidationSink = (byte)(consolidationSink ? 1 : 0),
                        };
                        localDistricts[idx] = kind;
                        localAnchors[idx] = new[]
                        {
                            new float3(x - 18f, SampleTerrainHeight(x - 18f, z - 14f), z - 14f),
                            new float3(x + 19f, SampleTerrainHeight(x + 19f, z + 12f), z + 12f),
                            new float3(x - 10f, SampleTerrainHeight(x - 10f, z + 20f), z + 20f),
                        };
                        idx++;
                    }
                }
            }

            // 40 nodes total:
            // Cross Street: 8 nodes (high density, consolidation sink)
            AddGridNodes(ValleyDistrictKind.CrossStreet, new float2(0f, 40f), 4, 2, 62f, 75f, 28, AggregationLevel.Loose, 0f, true);
            // Mill Row: 8 nodes (medium density, northern row acts as town consolidation sink)
            AddGridNodes(ValleyDistrictKind.MillRow, new float2(-40f, -210f), 4, 2, 72f, 88f, 18, AggregationLevel.Loose, 0f, false);
            localNodes[12].IsConsolidationSink = 1;
            localNodes[13].IsConsolidationSink = 1;
            // The Narrows: 7 nodes (highway corridor + roadblock concentration)
            AddGridNodes(ValleyDistrictKind.TheNarrows, new float2(20f, -510f), 1, 7, 0f, 58f, 13, AggregationLevel.Scattered, -0.5f, false);
            localNodes[22].Population = 34; // Failed Narrows bridge roadblock pileup
            localNodes[22].IsConsolidationSink = 1;
            // Hallow Dam: 5 nodes (low count, high danger)
            AddGridNodes(ValleyDistrictKind.HallowDam, new float2(0f, 575f), 5, 1, 44f, 0f, 7, AggregationLevel.Scattered, -2.0f, false);
            // Westridge Pines: 6 nodes (very low density, -6 C)
            AddGridNodes(ValleyDistrictKind.WestridgePines, new float2(-460f, 20f), 2, 3, 160f, 210f, 4, AggregationLevel.Scattered, -6.0f, false);
            // Eastcut Quarry: 6 nodes (low & clustered, -4 C)
            AddGridNodes(ValleyDistrictKind.EastcutQuarry, new float2(475f, 95f), 2, 3, 120f, 125f, 8, AggregationLevel.Loose, -4.0f, false);

            nodes = localNodes;
            spawnAnchorsPerNode = localAnchors;
            nodeDistricts = localDistricts;

            // Connect every node to its nearest 2-3 neighbours to form a single connected valley road/trail graph.
            var edgeList = new List<DistrictEdge>(96);
            var pairSet = new HashSet<long>();

            for (var i = 0; i < CanonicalDistrictNodeCount; i++)
            {
                var bestA = -1;
                var bestB = -1;
                var bestC = -1;
                var distA = float.MaxValue;
                var distB = float.MaxValue;
                var distC = float.MaxValue;

                for (var j = 0; j < CanonicalDistrictNodeCount; j++)
                {
                    if (i == j)
                    {
                        continue;
                    }

                    var d = math.distance(nodes[i].Centre, nodes[j].Centre);
                    if (d < distA)
                    {
                        distC = distB; bestC = bestB;
                        distB = distA; bestB = bestA;
                        distA = d; bestA = j;
                    }
                    else if (d < distB)
                    {
                        distC = distB; bestC = bestB;
                        distB = d; bestB = j;
                    }
                    else if (d < distC)
                    {
                        distC = d; bestC = j;
                    }
                }

                TryAddUndirectedEdge(edgeList, pairSet, nodes, i, bestA);
                TryAddUndirectedEdge(edgeList, pairSet, nodes, i, bestB);
                TryAddUndirectedEdge(edgeList, pairSet, nodes, i, bestC);
            }

            // Explicit spoke highway/trail links into Cross Street hub so every district connects cleanly.
            TryAddUndirectedEdge(edgeList, pairSet, nodes, 2, 25);  // Cross Street <-> Hallow Dam
            TryAddUndirectedEdge(edgeList, pairSet, nodes, 1, 13);  // Cross Street <-> Mill Row
            TryAddUndirectedEdge(edgeList, pairSet, nodes, 10, 16); // Mill Row <-> The Narrows
            TryAddUndirectedEdge(edgeList, pairSet, nodes, 0, 29);  // Cross Street <-> Westridge Pines
            TryAddUndirectedEdge(edgeList, pairSet, nodes, 3, 34);  // Cross Street <-> Eastcut Quarry

            edges = edgeList.ToArray();
        }

        private static void TryAddUndirectedEdge(
            List<DistrictEdge> edges,
            HashSet<long> pairSet,
            DistrictNode[] nodes,
            int a,
            int b)
        {
            if (a < 0 || b < 0 || a == b)
            {
                return;
            }

            var lo = math.min(a, b);
            var hi = math.max(a, b);
            var key = ((long)lo << 32) | (uint)hi;
            if (!pairSet.Add(key))
            {
                return;
            }

            edges.Add(new DistrictEdge
            {
                NodeA = lo,
                NodeB = hi,
                LengthMetres = math.max(40f, math.distance(nodes[lo].Centre, nodes[hi].Centre)),
                PendingFlow = 0f,
            });
        }

        private static bool HasTerrainLineOfSight(float3 eye, float3 target)
        {
            const int samples = 28;
            for (var s = 1; s < samples; s++)
            {
                var t = s / (float)samples;
                var p = math.lerp(eye, target, t);
                var groundY = SampleTerrainHeight(p.x, p.z);
                if (groundY > p.y + 0.35f)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
