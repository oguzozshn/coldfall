using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Two-pass separable blur and decay over the 4 m scent grid, run every ten game-minutes as
    /// docs/09-technical-architecture.md, 9.2 specifies.
    /// <para>
    /// Separable horizontal-then-vertical passes keep every cell update strictly order-independent
    /// and cache-friendly across ~140,000 <see cref="half"/> cells without reading a neighbour that
    /// was already written in the same pass.
    /// </para>
    /// </summary>
    [BurstCompile]
    public struct ScentDiffusionJob : IJob
    {
        /// <summary>Current scent grid, row-major (<c>z * Width + x</c>), updated in place.</summary>
        public NativeArray<half> Cells;

        /// <summary>Scratch buffer of the same length as <see cref="Cells"/>.</summary>
        public NativeArray<half> Scratch;

        /// <summary>Grid width in cells.</summary>
        public int Width;

        /// <summary>Grid height (Z extent) in cells.</summary>
        public int Height;

        /// <summary>Fraction of scent retained after this 10-minute step, 0 to 1.</summary>
        public float Retention;

        /// <summary>Weight given to each cardinal neighbour per 1D pass (0 to 0.25).</summary>
        public float Spread;

        /// <summary>Runs horizontal blur into <see cref="Scratch"/>, then vertical blur + decay back into <see cref="Cells"/>.</summary>
        public void Execute()
        {
            if (Width <= 0 || Height <= 0 || Cells.Length < Width * Height || Scratch.Length < Width * Height)
            {
                return;
            }

            var spread = math.clamp(Spread, 0f, 0.30f);
            var centre = 1f - 2f * spread;
            var retention = math.clamp(Retention, 0f, 1f);

            // Pass 1: horizontal (along X). Clamped borders keep interior mass bounded; decay is
            // applied explicitly via Retention so weather controls total loss.
            for (var z = 0; z < Height; z++)
            {
                var row = z * Width;
                for (var x = 0; x < Width; x++)
                {
                    var left = (float)Cells[row + (x > 0 ? x - 1 : 0)];
                    var mid = (float)Cells[row + x];
                    var right = (float)Cells[row + (x + 1 < Width ? x + 1 : Width - 1)];

                    Scratch[row + x] = (half)(left * spread + mid * centre + right * spread);
                }
            }

            // Pass 2: vertical (along Z) and decay.
            for (var z = 0; z < Height; z++)
            {
                var row = z * Width;
                var downRow = (z > 0 ? z - 1 : 0) * Width;
                var upRow = (z + 1 < Height ? z + 1 : Height - 1) * Width;

                for (var x = 0; x < Width; x++)
                {
                    var down = (float)Scratch[downRow + x];
                    var mid = (float)Scratch[row + x];
                    var up = (float)Scratch[upRow + x];

                    var value = (down * spread + mid * centre + up * spread) * retention;
                    if (value < 1e-4f)
                    {
                        value = 0f;
                    }

                    Cells[row + x] = (half)value;
                }
            }
        }
    }

    /// <summary>
    /// The coarse 4 m scent grid of docs/04-zombies-and-combat.md, 4.3 and docs/09, 9.2.
    /// <para>
    /// Smell is tertiary and slow: it never produces a direct lock on the player, only a gradient
    /// that a zombie in <c>Search</c> state can follow so hiding in a closet while bleeding is not
    /// a free escape and cooking meat has a price. Rain washes it out quickly; frozen ground holds
    /// it longer.
    /// </para>
    /// </summary>
    public sealed class ScentGrid : IDisposable
    {
        /// <summary>Authored cell size in metres. Docs/04, 4.3 and docs/09, 9.2.</summary>
        public const float DefaultCellSizeMetres = 4f;

        /// <summary>Default valley width in cells (375 * 4 m = 1,500 m).</summary>
        public const int DefaultGridResolution = 375;

        /// <summary>Game minutes between diffusion and decay steps. Docs/09, 9.2.</summary>
        public const float StepIntervalMinutes = 10f;

        /// <summary>Minimum gradient magnitude a searching zombie can distinguish from air.</summary>
        public const float DetectableGradient = 0.005f;

        private NativeArray<half> _cells;
        private NativeArray<half> _scratch;
        private float _accumulatedMinutes;
        private bool _disposed;

        /// <summary>Number of cells along X.</summary>
        public int Width { get; }

        /// <summary>Number of cells along Z.</summary>
        public int Height { get; }

        /// <summary>Side length of one square cell in metres.</summary>
        public float CellSizeMetres { get; }

        /// <summary>World-space minimum XZ corner of the grid.</summary>
        public float2 OriginXZ { get; }

        /// <summary>Creates a scent grid centred on <paramref name="centreXZ"/>.</summary>
        public ScentGrid(
            int width = DefaultGridResolution,
            int height = DefaultGridResolution,
            float cellSizeMetres = DefaultCellSizeMetres,
            float2 centreXZ = default)
        {
            if (width < 3)
            {
                throw new ArgumentOutOfRangeException(nameof(width), "Width must be at least 3 cells.");
            }

            if (height < 3)
            {
                throw new ArgumentOutOfRangeException(nameof(height), "Height must be at least 3 cells.");
            }

            if (cellSizeMetres <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(cellSizeMetres));
            }

            Width = width;
            Height = height;
            CellSizeMetres = cellSizeMetres;
            OriginXZ = centreXZ - new float2(width * cellSizeMetres * 0.5f, height * cellSizeMetres * 0.5f);

            _cells = new NativeArray<half>(width * height, Allocator.Persistent);
            _scratch = new NativeArray<half>(width * height, Allocator.Persistent);
        }

        /// <summary>
        /// Deposits scent at <paramref name="worldPosition"/>, amplified by bleeding wounds and
        /// cooking as docs/04, 4.3 specifies.
        /// </summary>
        public void Deposit(
            float3 worldPosition, float baseAmount = 0.25f, float bleedPerHour = 0f, bool isCooking = false)
        {
            if (_disposed || baseAmount <= 0f && bleedPerHour <= 0f && !isCooking)
            {
                return;
            }

            if (!TryCell(worldPosition, out var x, out var z))
            {
                return;
            }

            var amount = math.max(0f, baseAmount);

            // Bleeding amplifies a trail sharply: a laceration at 45/h more than triples it,
            // which is why hiding in a closet unbandaged fails.
            if (bleedPerHour > 0f)
            {
                amount += baseAmount * math.clamp(bleedPerHour / 20f, 0.25f, 4f) + 0.35f;
            }

            if (isCooking)
            {
                amount += 1.25f;
            }

            var index = z * Width + x;
            var next = math.min(10f, (float)_cells[index] + amount);
            _cells[index] = (half)next;
        }

        /// <summary>Scent strength at <paramref name="worldPosition"/>, or 0 outside the grid.</summary>
        public float Sample(float3 worldPosition)
        {
            if (_disposed || !TryCell(worldPosition, out var x, out var z))
            {
                return 0f;
            }

            return (float)_cells[z * Width + x];
        }

        /// <summary>
        /// Sum of every cell in the grid. Used by tests to verify conservation and weather decay.
        /// </summary>
        public float TotalMass()
        {
            if (_disposed)
            {
                return 0f;
            }

            var sum = 0f;
            for (var i = 0; i < _cells.Length; i++)
            {
                sum += (float)_cells[i];
            }

            return sum;
        }

        /// <summary>
        /// Samples the uphill scent direction on the ground plane around
        /// <paramref name="worldPosition"/>. Returns <see cref="float3.zero"/> when no gradient is
        /// strong enough to follow: smell gives a direction, never a coordinate lock.
        /// </summary>
        public float3 SampleGradient(float3 worldPosition)
        {
            if (_disposed || !TryCell(worldPosition, out var x, out var z))
            {
                return float3.zero;
            }

            var xMinus = math.max(0, x - 1);
            var xPlus = math.min(Width - 1, x + 1);
            var zMinus = math.max(0, z - 1);
            var zPlus = math.min(Height - 1, z + 1);

            var dx = (float)_cells[z * Width + xPlus] - (float)_cells[z * Width + xMinus];
            var dz = (float)_cells[zPlus * Width + x] - (float)_cells[zMinus * Width + x];

            var gradient = new float2(dx, dz);
            var magnitude = math.length(gradient);

            if (magnitude < DetectableGradient)
            {
                return float3.zero;
            }

            var unit = gradient / magnitude;
            return new float3(unit.x, 0f, unit.y);
        }

        /// <summary>
        /// Accumulates world-tick time and runs the Burst diffusion every ten game-minutes.
        /// </summary>
        public void AdvanceMinutes(float gameMinutes, WeatherState weather, float ambientCelsius)
        {
            if (_disposed || gameMinutes <= 0f)
            {
                return;
            }

            _accumulatedMinutes += gameMinutes;
            while (_accumulatedMinutes >= StepIntervalMinutes)
            {
                _accumulatedMinutes -= StepIntervalMinutes;
                StepOnce(RetentionFor(weather, ambientCelsius));
            }
        }

        /// <summary>Runs one immediate 10-minute diffusion and decay pass.</summary>
        public void StepOnce(float retention, float spread = 0.15f)
        {
            if (_disposed)
            {
                return;
            }

            new ScentDiffusionJob
            {
                Cells = _cells,
                Scratch = _scratch,
                Width = Width,
                Height = Height,
                Retention = retention,
                Spread = spread,
            }.Run();
        }

        /// <summary>
        /// Retention per 10-minute pass for the current weather and ground temperature.
        /// <para>
        /// Docs/04, 4.3: rain washes the scent grid quickly; frozen ground holds it longer.
        /// </para>
        /// </summary>
        public static float RetentionFor(WeatherState weather, float ambientCelsius)
        {
            var definition = WeatherTable.For(weather);

            switch (definition.Precipitation)
            {
                case PrecipitationKind.Rain:
                    // Drizzle washes moderately, downpour strips a trail fast.
                    return math.lerp(0.62f, 0.30f, math.clamp(definition.PrecipitationIntensity, 0f, 1f));

                case PrecipitationKind.WetSnow:
                    return 0.50f;
            }

            // Below zero without liquid rain, frozen ground preserves scent noticeably longer.
            return ambientCelsius <= 0f ? 0.90f : 0.78f;
        }

        /// <summary>Clears all scent.</summary>
        public void Clear()
        {
            if (_disposed)
            {
                return;
            }

            for (var i = 0; i < _cells.Length; i++)
            {
                _cells[i] = (half)0f;
            }

            _accumulatedMinutes = 0f;
        }

        /// <summary>Releases persistent native buffers.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_cells.IsCreated)
            {
                _cells.Dispose();
            }

            if (_scratch.IsCreated)
            {
                _scratch.Dispose();
            }
        }

        private bool TryCell(float3 worldPosition, out int x, out int z)
        {
            x = (int)math.floor((worldPosition.x - OriginXZ.x) / CellSizeMetres);
            z = (int)math.floor((worldPosition.z - OriginXZ.y) / CellSizeMetres);

            return x >= 0 && x < Width && z >= 0 && z < Height;
        }
    }
}
