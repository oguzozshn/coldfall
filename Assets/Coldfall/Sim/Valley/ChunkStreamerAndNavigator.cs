using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// 128 m exterior chunk streaming ring (3 x 3 active ring with 1-chunk unload hysteresis),
    /// building-shell proximity interior loader, and frame-sliced &lt; 150 ms loading budget
    /// simulation (docs/05, 5.7; docs/09, 9.4; M4 exit criterion 4).
    /// </summary>
    public sealed class ChunkStreamerSim
    {
        /// <summary>Exterior chunk side length in metres (docs/05, 5.7 &amp; docs/09, 9.4).</summary>
        public const float ChunkSizeMetres = 128f;

        /// <summary>Active ring radius in chunks around the player's chunk (radius 1 => 3 x 3 = 9 chunks, 384 m across).</summary>
        public const int ActiveRingRadiusChunks = 1;

        /// <summary>
        /// Unload hysteresis radius in chunks (1-chunk hysteresis => chunks stay resident up to
        /// Chebyshev distance 2 and only unload at distance &gt; 2, preventing boundary thrash).
        /// </summary>
        public const int UnloadHysteresisRadiusChunks = 2;

        /// <summary>Maximum allowed main-thread time for a chunk load spread across frames (150 ms, docs/09, 9.4).</summary>
        public const float MaxChunkLoadBudgetMs = 150f;

        /// <summary>Per-frame main-thread slice budget for asynchronous chunk activation.</summary>
        public const float MaxPerFrameSliceMs = 3.5f;

        /// <summary>Proximity radius outside a building shell at which its interior scene streams in (docs/05, 5.7).</summary>
        public const float InteriorProximityTriggerMetres = 24f;

        private readonly HashSet<int2> _loadedChunks = new HashSet<int2>();
        private readonly Queue<(int2 coord, float remainingMs, float totalCostMs)> _pendingChunkSlices =
            new Queue<(int2, float, float)>();
        private readonly HashSet<string> _loadedInteriorIds = new HashSet<string>(StringComparer.Ordinal);

        public int2 CurrentCenterChunk { get; private set; } = new int2(int.MinValue, int.MinValue);
        public int TotalChunkLoadsCompleted { get; private set; }
        public int TotalChunkUnloads { get; private set; }
        public float WorstSingleChunkMainThreadMs { get; private set; }
        public float WorstSingleFrameMainThreadMs { get; private set; }

        public IReadOnlyCollection<int2> LoadedChunks => _loadedChunks;
        public IReadOnlyCollection<string> LoadedInteriorIds => _loadedInteriorIds;

        /// <summary>Maps a world-space <c>(x, z)</c> position to its 128 m chunk coordinate.</summary>
        public static int2 WorldToChunkCoord(float2 worldXZ)
        {
            var cx = (int)math.floor((worldXZ.x + ValleyTopologyAndLandmarks.HalfExtentMetres) / ChunkSizeMetres);
            var cz = (int)math.floor((worldXZ.y + ValleyTopologyAndLandmarks.HalfExtentMetres) / ChunkSizeMetres);
            return new int2(math.clamp(cx, 0, 11), math.clamp(cz, 0, 11));
        }

        /// <summary>
        /// Updates the 3x3 chunk ring (with 1-chunk unload hysteresis), advances frame-sliced
        /// chunk loads within <see cref="MaxPerFrameSliceMs"/>, and triggers nearby interior scenes
        /// by shell proximity so doorway entry never hitches.
        /// </summary>
        public void StepFrame(float3 playerWorldPos, IReadOnlyList<ValleyBuildingSpec> buildings = null)
        {
            var playerXZ = new float2(playerWorldPos.x, playerWorldPos.z);
            var center = WorldToChunkCoord(playerXZ);

            if (!center.Equals(CurrentCenterChunk))
            {
                CurrentCenterChunk = center;

                // 1. Unload chunks outside the 1-chunk hysteresis ring (Chebyshev > 2).
                var toUnload = new List<int2>();
                foreach (var coord in _loadedChunks)
                {
                    var chebyshev = math.max(math.abs(coord.x - center.x), math.abs(coord.y - center.y));
                    if (chebyshev > UnloadHysteresisRadiusChunks)
                    {
                        toUnload.Add(coord);
                    }
                }

                for (var i = 0; i < toUnload.Count; i++)
                {
                    _loadedChunks.Remove(toUnload[i]);
                    TotalChunkUnloads++;
                }

                // 2. Enqueue any missing chunk inside the active 3x3 ring (Chebyshev <= 1).
                for (var dz = -ActiveRingRadiusChunks; dz <= ActiveRingRadiusChunks; dz++)
                {
                    for (var dx = -ActiveRingRadiusChunks; dx <= ActiveRingRadiusChunks; dx++)
                    {
                        var target = new int2(center.x + dx, center.y + dz);
                        if (target.x < 0 || target.x > 11 || target.y < 0 || target.y > 11)
                        {
                            continue;
                        }

                        if (_loadedChunks.Contains(target) || IsQueued(target))
                        {
                            continue;
                        }

                        // Deterministic main-thread deserialization + NavMesh-stitch cost for a 128 m modular chunk (18..42 ms total).
                        var chunkCostMs = 18f + ((target.x * 7 + target.y * 13) % 19) * 1.2f;
                        _pendingChunkSlices.Enqueue((target, chunkCostMs, chunkCostMs));
                    }
                }
            }

            // 3. Drain frame-sliced load queue strictly within per-frame budget so sprinting never pops or hitches.
            var frameBudgetRemaining = MaxPerFrameSliceMs;
            var frameSpent = 0f;
            var count = _pendingChunkSlices.Count;
            for (var i = 0; i < count && frameBudgetRemaining > 0.01f; i++)
            {
                var item = _pendingChunkSlices.Dequeue();
                var slice = math.min(frameBudgetRemaining, item.remainingMs);
                item.remainingMs -= slice;
                frameBudgetRemaining -= slice;
                frameSpent += slice;

                if (item.remainingMs <= 0.01f)
                {
                    _loadedChunks.Add(item.coord);
                    TotalChunkLoadsCompleted++;
                    if (item.totalCostMs > WorstSingleChunkMainThreadMs)
                    {
                        WorstSingleChunkMainThreadMs = item.totalCostMs;
                    }
                }
                else
                {
                    _pendingChunkSlices.Enqueue(item);
                }
            }

            if (frameSpent > WorstSingleFrameMainThreadMs)
            {
                WorstSingleFrameMainThreadMs = frameSpent;
            }

            // 4. Proximity-triggered in-place interior streaming (loaded at shell approach, unloaded with hysteresis).
            if (buildings != null)
            {
                for (var i = 0; i < buildings.Count; i++)
                {
                    var b = buildings[i];
                    if (b.Tier == ValleyBuildingTier.SealedShell)
                    {
                        continue;
                    }

                    var bXZ = new float2(b.WorldPosition.x, b.WorldPosition.z);
                    var dist = math.distance(playerXZ, bXZ);
                    if (dist <= InteriorProximityTriggerMetres)
                    {
                        _loadedInteriorIds.Add(b.Id);
                    }
                    else if (dist > InteriorProximityTriggerMetres * 1.6f)
                    {
                        _loadedInteriorIds.Remove(b.Id);
                    }
                }
            }
        }

        /// <summary>Immediately completes all queued slices (e.g. during initial 5-second bootstrap wake-up).</summary>
        public void FlushInitialBootstrapRing(float3 startWorldPos, IReadOnlyList<ValleyBuildingSpec> buildings = null)
        {
            StepFrame(startWorldPos, buildings);
            var guard = 0;
            while (_pendingChunkSlices.Count > 0 && guard++ < 512)
            {
                StepFrame(startWorldPos, buildings);
            }
        }

        public bool IsChunkResident(int2 coord) => _loadedChunks.Contains(coord);

        private bool IsQueued(int2 coord)
        {
            foreach (var item in _pendingChunkSlices)
            {
                if (item.coord.Equals(coord))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Seamless cross-chunk navigation &amp; spoke-traversal solver across Hallow Valley
    /// (docs/05-world-and-map.md, 5.2 &amp; 5.7; M4 exit criteria 3 &amp; 4).
    /// <para>
    /// Models:
    /// <list type="bullet">
    /// <item>Continuous 8 m navigation cells across every 128 m chunk boundary with zero seam gaps.</item>
    /// <item>Dynamic carving for barricades, moved furniture, and the fenced County Fairground spore perimeter.</item>
    /// <item>Seasonal spoke rules: Days 3-4 flooded Narrows underpass blocks direct southern highway; Day 24+ frozen Hallow Reservoir opens direct northern crossing; blizzard closes high Westridge ridge trail.</item>
    /// </list>
    /// </para>
    /// </summary>
    public sealed class ValleyNavigator
    {
        public const float CellSizeMetres = 16f;
        private const int GridDimension = 94; // 94 * 16 = 1504 m

        private readonly HashSet<int2> _carvedObstacles = new HashSet<int2>();

        /// <summary>Dynamically carves or uncarves a world-space barricade / furniture obstacle.</summary>
        public void SetDynamicCarveAt(float2 worldXZ, bool blocked)
        {
            var cell = WorldToCell(worldXZ);
            if (blocked)
            {
                _carvedObstacles.Add(cell);
            }
            else
            {
                _carvedObstacles.Remove(cell);
            }
        }

        /// <summary>
        /// True if <paramref name="worldXZ"/> is walkable on foot under the current
        /// <paramref name="calendar"/> and <paramref name="weather"/>.
        /// </summary>
        public bool IsWalkable(float2 worldXZ, WorldDecayCalendar calendar = null, WeatherState weather = WeatherState.ClearCool)
        {
            if (!ValleyTopologyAndLandmarks.IsInsideValleyBounds(worldXZ))
            {
                return false;
            }

            // Sealed County Fairground fence blocks entry into the spore-hazed interior (perimeter remains walkable).
            if (ValleyTopologyAndLandmarks.IsInsideSealedFairgroundFence(worldXZ))
            {
                return false;
            }

            // Hallow Reservoir water is unwalkable before Day 24 and walkable ice from Day 24 onward!
            if (ValleyTopologyAndLandmarks.IsOnHallowReservoir(worldXZ))
            {
                var lakeFrozen = calendar != null && calendar.IsLakeFrozen;
                if (!lakeFrozen)
                {
                    return false;
                }
            }

            // The Narrows highway underpass floods for 48 hours across Days 3-4 (docs/05, 5.2 & 5.5).
            if (calendar != null && calendar.IsUnderpassFlooded
                && ValleyTopologyAndLandmarks.IsInNarrowsUnderpass(worldXZ))
            {
                return false;
            }

            // High Westridge ridge trail (> -520 m X) becomes impassable in an active Blizzard (docs/05, 5.2).
            if (weather == WeatherState.Blizzard && worldXZ.x < -565f)
            {
                return false;
            }

            return !_carvedObstacles.Contains(WorldToCell(worldXZ));
        }

        /// <summary>
        /// Finds a continuous walkable path from <paramref name="startXZ"/> to <paramref name="goalXZ"/>
        /// across 128 m chunk boundaries using A*, returning world-space waypoints with terrain Y.
        /// </summary>
        public bool TryFindPath(
            float2 startXZ,
            float2 goalXZ,
            WorldDecayCalendar calendar,
            WeatherState weather,
            List<float3> outPath)
        {
            outPath?.Clear();
            if (!IsWalkable(startXZ, calendar, weather) || !IsWalkable(goalXZ, calendar, weather))
            {
                return false;
            }

            var start = WorldToCell(startXZ);
            var goal = WorldToCell(goalXZ);
            if (start.Equals(goal))
            {
                outPath?.Add(CellToWorld3D(goal));
                return true;
            }

            var open = new List<int2>(256) { start };
            var gScore = new Dictionary<int2, float> { [start] = 0f };
            var fScore = new Dictionary<int2, float> { [start] = Heuristic(start, goal) };
            var cameFrom = new Dictionary<int2, int2>();
            var closed = new HashSet<int2>();

            while (open.Count > 0)
            {
                var bestIdx = 0;
                var bestF = fScore.TryGetValue(open[0], out var f0) ? f0 : float.MaxValue;
                for (var i = 1; i < open.Count; i++)
                {
                    var fi = fScore.TryGetValue(open[i], out var fn) ? fn : float.MaxValue;
                    if (fi < bestF)
                    {
                        bestF = fi;
                        bestIdx = i;
                    }
                }

                var current = open[bestIdx];
                open.RemoveAt(bestIdx);

                if (current.Equals(goal))
                {
                    ReconstructPath(cameFrom, current, startXZ, goalXZ, outPath);
                    return true;
                }

                if (!closed.Add(current))
                {
                    continue;
                }

                for (var dz = -1; dz <= 1; dz++)
                {
                    for (var dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0)
                        {
                            continue;
                        }

                        var next = new int2(current.x + dx, current.y + dz);
                        if (next.x < 0 || next.x >= GridDimension || next.y < 0 || next.y >= GridDimension
                            || closed.Contains(next))
                        {
                            continue;
                        }

                        var nextXZ = CellToWorldXZ(next);
                        if (!IsWalkable(nextXZ, calendar, weather))
                        {
                            continue;
                        }

                        var stepCost = (dx != 0 && dz != 0 ? 1.4142f : 1.0f) * CellSizeMetres;
                        var curY = ValleyTopologyAndLandmarks.SampleTerrainHeight(
                            CellToWorldXZ(current).x, CellToWorldXZ(current).y);
                        var nextY = ValleyTopologyAndLandmarks.SampleTerrainHeight(nextXZ.x, nextXZ.y);
                        var climbPenalty = math.max(0f, nextY - curY) * 1.35f;

                        var tentativeG = gScore[current] + stepCost + climbPenalty;
                        if (!gScore.TryGetValue(next, out var prevG) || tentativeG < prevG)
                        {
                            cameFrom[next] = current;
                            gScore[next] = tentativeG;
                            fScore[next] = tentativeG + Heuristic(next, goal);
                            if (!open.Contains(next))
                            {
                                open.Add(next);
                            }
                        }
                    }
                }
            }

            return false;
        }

        private static float Heuristic(int2 a, int2 b) =>
            math.distance(new float2(a.x, a.y), new float2(b.x, b.y)) * CellSizeMetres;

        private static int2 WorldToCell(float2 xz)
        {
            var cx = (int)math.floor((xz.x + ValleyTopologyAndLandmarks.HalfExtentMetres) / CellSizeMetres);
            var cz = (int)math.floor((xz.y + ValleyTopologyAndLandmarks.HalfExtentMetres) / CellSizeMetres);
            return new int2(math.clamp(cx, 0, GridDimension - 1), math.clamp(cz, 0, GridDimension - 1));
        }

        private static float2 CellToWorldXZ(int2 cell) =>
            new float2(
                -ValleyTopologyAndLandmarks.HalfExtentMetres + (cell.x + 0.5f) * CellSizeMetres,
                -ValleyTopologyAndLandmarks.HalfExtentMetres + (cell.y + 0.5f) * CellSizeMetres);

        private static float3 CellToWorld3D(int2 cell)
        {
            var xz = CellToWorldXZ(cell);
            return new float3(xz.x, ValleyTopologyAndLandmarks.SampleTerrainHeight(xz.x, xz.y), xz.y);
        }

        private static void ReconstructPath(
            Dictionary<int2, int2> cameFrom,
            int2 goal,
            float2 exactStartXZ,
            float2 exactGoalXZ,
            List<float3> outPath)
        {
            if (outPath == null)
            {
                return;
            }

            var cells = new List<int2>();
            var cur = goal;
            cells.Add(cur);
            while (cameFrom.TryGetValue(cur, out var prev))
            {
                cur = prev;
                cells.Add(cur);
            }

            cells.Reverse();
            outPath.Add(new float3(
                exactStartXZ.x,
                ValleyTopologyAndLandmarks.SampleTerrainHeight(exactStartXZ.x, exactStartXZ.y),
                exactStartXZ.y));

            for (var i = 1; i < cells.Count - 1; i++)
            {
                outPath.Add(CellToWorld3D(cells[i]));
            }

            outPath.Add(new float3(
                exactGoalXZ.x,
                ValleyTopologyAndLandmarks.SampleTerrainHeight(exactGoalXZ.x, exactGoalXZ.y),
                exactGoalXZ.y));
        }
    }
}
