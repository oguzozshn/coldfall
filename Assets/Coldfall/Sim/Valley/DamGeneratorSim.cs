using System;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Outcome codes when attempting to restore or start the Hallow Dam auxiliary diesel generator.
    /// </summary>
    public enum DamGeneratorActionStatus
    {
        /// <summary>Operation succeeded.</summary>
        Success,

        /// <summary>Missing the replacement governor/machine part from the Eastcut Quarry site office.</summary>
        MissingQuarryGeneratorPart,

        /// <summary>Missing a working wrench to bolt and time the replacement part.</summary>
        MissingWrench,

        /// <summary>Generator has not been mechanically restored yet.</summary>
        NotRestored,

        /// <summary>Fuel tank is dry; diesel is required before the engine will turn over.</summary>
        NoDieselFuel,
    }

    /// <summary>
    /// Models restoring and running the Hallow Dam auxiliary diesel generator
    /// (docs/05-world-and-map.md, 5.5 and docs/10-roadmap.md, M4 exit criterion 8).
    /// <para>
    /// The generator is the mid-game's defining Warmth-versus-Noise trade: restoring it with the
    /// machine part from the Eastcut Quarry site office, a working wrench, and siphoned diesel
    /// gives the Dam Control Building switchable electric heat, light, and a working chest freezer
    /// even after the regional grid fails on day 6-8 — at the cost of diesel (35% worse after day
    /// 12 fuel degradation) and a continuous 40 m <see cref="NoiseType.Machine"/> event that
    /// steadily raises Hallow Dam's <see cref="DistrictNode.Attraction"/> on every world tick.
    /// </para>
    /// </summary>
    public sealed class DamGeneratorSim
    {
        /// <summary>Tank capacity of the auxiliary diesel generator, in litres.</summary>
        public const float MaxTankDieselLitres = 40f;

        /// <summary>Baseline diesel burned per game hour before day 12 fuel degradation.</summary>
        public const float BaseDieselLitresPerHour = 0.80f;

        /// <summary>Continuous noise radius emitted while running (40 m, verbatim from docs/04, 4.3 &amp; docs/05, 5.5).</summary>
        public const float RunningNoiseRadiusMetres = NoiseRadius.Generator;

        /// <summary>
        /// District attraction added per game minute at the generator epicentre while running.
        /// Sized so attraction rises on every world tick even against <see cref="HordeMetaSimJob.AttractionDecayPerHour"/>.
        /// </summary>
        public const float ContinuousAttractionPerGameMinute = 1.35f;

        /// <summary>Creates a generator simulation located at the Hallow Dam Control Building / Turbine Hall.</summary>
        public DamGeneratorSim(float3? worldPosition = null)
        {
            Position = worldPosition ?? ValleyTopologyAndLandmarks.DamGeneratorWorldPosition;
        }

        /// <summary>World-space position where the 40 m machine noise originates.</summary>
        public float3 Position { get; }

        /// <summary>True once the quarry machine part has been fitted with a working wrench.</summary>
        public bool IsRestored { get; private set; }

        /// <summary>True while the diesel engine is running and generating power.</summary>
        public bool IsRunning { get; private set; }

        /// <summary>Diesel remaining in the tank, in litres.</summary>
        public float DieselLitres { get; private set; }

        /// <summary>Cumulative diesel burned across the run, in litres.</summary>
        public float TotalDieselBurnedLitres { get; private set; }

        /// <summary>Total one-minute world ticks during which the generator has emitted 40 m noise.</summary>
        public int RunningWorldTicks { get; private set; }

        /// <summary>True while this generator is actively supplying electrical power to the Dam Control Building.</summary>
        public bool ProvidesPower => IsRunning && IsRestored && DieselLitres > 0f;

        /// <summary>True while the generator powers the Dam Control Building's electric heaters.</summary>
        public bool ProvidesElectricHeat => ProvidesPower;

        /// <summary>True while the generator powers the Dam Control Building's interior and flood lights.</summary>
        public bool ProvidesElectricLight => ProvidesPower;

        /// <summary>True while the generator powers the Dam Control Building's chest freezer (halting spoilage).</summary>
        public bool ProvidesChestFreezerPower => ProvidesPower;

        /// <summary>
        /// Room heating power delivered to the Dam Control Building when powered, matching
        /// <see cref="HeatSourceKind.ElectricHeater"/>.
        /// </summary>
        public float PoweredElectricRoomHeatInput =>
            ProvidesElectricHeat ? HeatSourceTable.For(HeatSourceKind.ElectricHeater).RoomPower : 0f;

        /// <summary>
        /// True when the Dam Control Building has electricity from either the intact regional grid
        /// or this restored generator after grid failure.
        /// </summary>
        public bool DoesDamControlBuildingHavePower(WorldDecayCalendar calendar) =>
            (calendar != null && calendar.IsGridPowered) || ProvidesPower;

        /// <summary>
        /// Attempts to mechanically restore the generator using the quarry site-office machine part
        /// and a working wrench.
        /// </summary>
        public DamGeneratorActionStatus TryRestore(
            bool hasQuarryGeneratorPart,
            bool hasWrench,
            NoiseBuffer noiseBuffer = null,
            double currentGameTimeSeconds = 0d)
        {
            if (!hasQuarryGeneratorPart)
            {
                return DamGeneratorActionStatus.MissingQuarryGeneratorPart;
            }

            if (!hasWrench)
            {
                return DamGeneratorActionStatus.MissingWrench;
            }

            if (!IsRestored)
            {
                IsRestored = true;
                noiseBuffer?.Emit(Position, NoiseRadius.ChopWood, NoiseType.Work, currentGameTimeSeconds);
            }

            return DamGeneratorActionStatus.Success;
        }

        /// <summary>Pours siphoned diesel into the generator tank, returning the litres accepted.</summary>
        public float AddDiesel(float litres)
        {
            if (litres <= 0f)
            {
                return 0f;
            }

            var space = math.max(0f, MaxTankDieselLitres - DieselLitres);
            var added = math.min(space, litres);
            DieselLitres += added;
            return added;
        }

        /// <summary>
        /// Restores the generator (if not yet restored), fuels it, and switches it on in one call.
        /// </summary>
        public DamGeneratorActionStatus TryRestoreFuelAndStart(
            bool hasQuarryGeneratorPart,
            bool hasWrench,
            float dieselLitresToAdd,
            NoiseBuffer noiseBuffer = null,
            double currentGameTimeSeconds = 0d)
        {
            var restoreStatus = TryRestore(hasQuarryGeneratorPart, hasWrench, noiseBuffer, currentGameTimeSeconds);
            if (restoreStatus != DamGeneratorActionStatus.Success)
            {
                return restoreStatus;
            }

            AddDiesel(dieselLitresToAdd);
            return TrySwitchOn(noiseBuffer, currentGameTimeSeconds);
        }

        /// <summary>Switches the restored generator on if there is diesel in the tank.</summary>
        public DamGeneratorActionStatus TrySwitchOn(NoiseBuffer noiseBuffer = null, double currentGameTimeSeconds = 0d)
        {
            if (!IsRestored)
            {
                return DamGeneratorActionStatus.NotRestored;
            }

            if (DieselLitres <= 0f)
            {
                IsRunning = false;
                return DamGeneratorActionStatus.NoDieselFuel;
            }

            IsRunning = true;
            noiseBuffer?.Emit(Position, RunningNoiseRadiusMetres, NoiseType.Machine, currentGameTimeSeconds);
            return DamGeneratorActionStatus.Success;
        }

        /// <summary>Switches the generator off, conserving whatever diesel remains in the tank.</summary>
        public void SwitchOff()
        {
            IsRunning = false;
        }

        /// <summary>Current diesel burn rate in litres per game hour for the given calendar state.</summary>
        public float EffectiveDieselLitresPerHour(WorldDecayCalendar calendar)
        {
            var multiplier = calendar != null ? calendar.GeneratorFuelConsumptionMultiplier : 1f;
            return BaseDieselLitresPerHour * math.max(1f, multiplier);
        }

        /// <summary>
        /// Advances the running generator by one world tick: burns diesel (scaled by day-12 fuel
        /// degradation), emits a continuous 40 m <see cref="NoiseType.Machine"/> event into
        /// <paramref name="noiseBuffer"/>, and raises Hallow Dam's <see cref="DistrictNode.Attraction"/>.
        /// </summary>
        public void StepWorldTick(
            double gameSeconds,
            double currentGameTimeSeconds,
            WorldDecayCalendar calendar,
            NoiseBuffer noiseBuffer,
            DistrictNode[] districtNodes)
        {
            if (!IsRunning || !IsRestored || gameSeconds <= 0d)
            {
                return;
            }

            if (DieselLitres <= 0f)
            {
                DieselLitres = 0f;
                IsRunning = false;
                return;
            }

            var gameMinutes = (float)(gameSeconds / 60d);
            var gameHours = (float)(gameSeconds / 3600d);
            var burnRatePerHour = EffectiveDieselLitresPerHour(calendar);
            var requiredLitres = burnRatePerHour * gameHours;

            // Proportion of this world tick during which fuel was actively burning.
            var activeFraction = requiredLitres > 1e-6f
                ? math.clamp(DieselLitres / requiredLitres, 0f, 1f)
                : 1f;

            var burned = math.min(DieselLitres, requiredLitres);
            DieselLitres -= burned;
            TotalDieselBurnedLitres += burned;
            RunningWorldTicks++;

            // Continuous 40 m machine noise event into the authoritative perception buffer.
            noiseBuffer?.Emit(Position, RunningNoiseRadiusMetres, NoiseType.Machine, currentGameTimeSeconds);

            // Continuous district attraction rise across Hallow Dam and any adjacent node within reach.
            ApplyContinuousGeneratorAttraction(districtNodes, gameMinutes * activeFraction);

            if (DieselLitres <= 1e-5f)
            {
                DieselLitres = 0f;
                IsRunning = false;
            }
        }

        /// <summary>
        /// Re-emits the 40 m continuous machine noise on intermediate needs ticks so the 10-second
        /// <see cref="NoiseBuffer"/> retention window stays continuously populated between 60-second world ticks.
        /// </summary>
        public void EmitContinuousMachineNoise(double currentGameTimeSeconds, NoiseBuffer noiseBuffer)
        {
            if (!ProvidesPower || noiseBuffer == null)
            {
                return;
            }

            noiseBuffer.Emit(Position, RunningNoiseRadiusMetres, NoiseType.Machine, currentGameTimeSeconds);
        }

        private void ApplyContinuousGeneratorAttraction(DistrictNode[] nodes, float activeGameMinutes)
        {
            if (nodes == null || activeGameMinutes <= 0f)
            {
                return;
            }

            var peakDelta = ContinuousAttractionPerGameMinute * activeGameMinutes;
            var reach = RunningNoiseRadiusMetres * 2.25f;

            for (var i = 0; i < nodes.Length; i++)
            {
                var distance = math.distance(nodes[i].Centre, Position);
                var effectiveDist = math.max(0f, distance - nodes[i].RadiusMetres);
                if (effectiveDist > reach)
                {
                    continue;
                }

                var falloff = 1f - effectiveDist / reach;
                nodes[i].Attraction += peakDelta * falloff * falloff;
            }
        }
    }
}
