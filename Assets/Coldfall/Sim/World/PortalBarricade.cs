using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Plank barricading on a door or window portal (docs/04-zombies-and-combat.md, 4.9 and
    /// docs/03-survival-systems.md, 3.8).
    /// <para>
    /// One verb, two systems: boarding a broken window moves its <see cref="PortalState"/> to
    /// <see cref="PortalState.Boarded"/>, which immediately slows heat loss in
    /// <see cref="ThermalDiffusionJob"/> while forcing pursuing zombies to hammer through the
    /// planks — costing them time and emitting loud impacts that warn the player indoors.
    /// </para>
    /// </summary>
    public sealed class PortalBarricade
    {
        /// <summary>Maximum planks that fit across one opening.</summary>
        public const int MaxPlanks = 4;

        /// <summary>Structural integrity contributed by each plank.</summary>
        public const float HealthPerPlank = 35f;

        /// <summary>Noise radius emitted while hammering a plank into place, in metres.</summary>
        public const float BoardingNoiseRadius = NoiseRadius.ChopWood;

        /// <summary>Noise radius emitted each time a zombie batters a boarded opening, in metres.</summary>
        public const float ZombiePoundNoiseRadius = 18f;

        /// <summary>Number of intact planks currently across the opening, 0 to <see cref="MaxPlanks"/>.</summary>
        public int PlankCount { get; private set; }

        /// <summary>Remaining structural health across all planks.</summary>
        public float Health { get; private set; }

        /// <summary>True while at least one plank holds.</summary>
        public bool IsBarricaded => PlankCount > 0 && Health > 0f;

        /// <summary>
        /// Nails one plank across the portal, transitioning <paramref name="portalState"/> to
        /// <see cref="PortalState.Boarded"/> and emitting hammering work noise.
        /// </summary>
        public bool TryAddPlank(
            ref PortalState portalState,
            float3 position = default,
            double gameTime = 0d,
            NoiseBuffer noiseOut = null)
        {
            if (PlankCount >= MaxPlanks)
            {
                return false;
            }

            PlankCount++;
            Health = math.min(MaxPlanks * HealthPerPlank, Health + HealthPerPlank);
            portalState = PortalState.Boarded;

            noiseOut?.Emit(position, BoardingNoiseRadius, NoiseType.Work, gameTime);
            return true;
        }

        /// <summary>
        /// Applies zombie battering damage to the barricade. Returns true on the blow that
        /// finally tears the last plank down and breaks the opening open to the cold.
        /// </summary>
        public bool ApplyZombieAttack(
            float damage,
            ref PortalState portalState,
            float3 position = default,
            double gameTime = 0d,
            NoiseBuffer noiseOut = null)
        {
            if (!IsBarricaded || damage <= 0f)
            {
                return false;
            }

            Health = math.max(0f, Health - damage);
            PlankCount = (int)math.ceil(Health / HealthPerPlank);

            if (Health > 0f)
            {
                noiseOut?.Emit(position, ZombiePoundNoiseRadius, NoiseType.Impact, gameTime);
                return false;
            }

            PlankCount = 0;
            portalState = PortalState.Broken;
            noiseOut?.Emit(position, NoiseRadius.BreakWindow, NoiseType.Breaking, gameTime);
            return true;
        }
    }
}
