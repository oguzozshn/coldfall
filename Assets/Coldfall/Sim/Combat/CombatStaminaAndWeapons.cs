using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Short-horizon combat and sprint stamina (0 to 100) from docs/04-zombies-and-combat.md, 4.7.
    /// <para>
    /// Distinct from <see cref="SurvivalNeeds.FatiguePercent"/>, which builds over a day and is
    /// cleared by sleep: stamina is what four heavy swings empty in ten seconds, leaving the
    /// character gasping loudly enough to draw the next room.
    /// </para>
    /// </summary>
    public sealed class CombatStamina
    {
        /// <summary>Unpenalised stamina ceiling.</summary>
        public const float BaseMax = 100f;

        /// <summary>Stamina cost of a defensive shove. Docs/04, 4.7.</summary>
        public const float ShoveCost = 6f;

        /// <summary>Stamina below which the character gasps audibly.</summary>
        public const float GaspingThreshold = 22f;

        /// <summary>Base stamina recovered per real/physics second while resting or walking.</summary>
        public const float BaseRegenPerSecond = 11f;

        /// <summary>Base stamina burned per second while sprinting before clothing bulk.</summary>
        public const float BaseSprintDrainPerSecond = 14f;

        /// <summary>Current stamina points, 0 to <see cref="EffectiveMax"/>.</summary>
        public float Current { get; private set; } = BaseMax;

        /// <summary>Current stamina ceiling after wounds, fatigue, hypothermia and illness.</summary>
        public float EffectiveMax { get; private set; } = BaseMax;

        /// <summary>Normalised stamina fraction, 0 to 1.</summary>
        public float Normalized => EffectiveMax <= 0.01f ? 0f : math.clamp(Current / EffectiveMax, 0f, 1f);

        /// <summary>True while low enough on wind to gasp loudly. Docs/04, 4.7.</summary>
        public bool IsGasping => Current < GaspingThreshold;

        /// <summary>True if the character has enough wind for a shove.</summary>
        public bool CanShove => Current >= ShoveCost;

        /// <summary>Tries to spend stamina for a shove.</summary>
        public bool TrySpendShove()
        {
            if (Current < ShoveCost)
            {
                return false;
            }

            Current -= ShoveCost;
            return true;
        }

        /// <summary>
        /// Spends stamina for a melee swing scaled by charge and clothing bulk. Returns the
        /// effectiveness multiplier (reduced if the character swung while nearly spent).
        /// </summary>
        public float SpendSwing(float fullChargeCost, float charge01, float clothingBulk)
        {
            var clampedCharge = math.clamp(charge01, 0.15f, 1f);
            var bulkPenalty = 1f + math.clamp(clothingBulk, 0f, 1.5f) * 0.25f;
            var cost = math.max(2f, fullChargeCost * math.lerp(0.45f, 1f, clampedCharge) * bulkPenalty);

            if (Current >= cost)
            {
                Current -= cost;
                return 1f;
            }

            var ratio = math.clamp(Current / cost, 0.25f, 1f);
            Current = 0f;
            return ratio;
        }

        /// <summary>
        /// Integrates sprint drain or recovery over <paramref name="seconds"/>.
        /// </summary>
        public void Step(
            float seconds,
            bool isSprinting,
            float ceilingMultiplier = 1f,
            bool isDehydrated = false,
            float clothingBulk = 0f)
        {
            EffectiveMax = math.clamp(BaseMax * math.clamp(ceilingMultiplier, 0.15f, 1f), 15f, BaseMax);
            if (Current > EffectiveMax)
            {
                Current = EffectiveMax;
            }

            if (seconds <= 0f)
            {
                return;
            }

            if (isSprinting)
            {
                var drain = BaseSprintDrainPerSecond * (1f + math.clamp(clothingBulk, 0f, 1.5f) * 0.45f);
                Current = math.max(0f, Current - drain * seconds);
                return;
            }

            var regen = BaseRegenPerSecond * (isDehydrated ? 0.5f : 1f);
            Current = math.min(EffectiveMax, Current + regen * seconds);
        }

        /// <summary>Sets current stamina directly, for tests and save loading.</summary>
        public void Set(float value)
        {
            Current = math.clamp(value, 0f, EffectiveMax);
        }
    }

    /// <summary>The nine melee weapons of docs/04-zombies-and-combat.md, 4.7.</summary>
    public enum MeleeWeaponKind
    {
        /// <summary>Unarmed: trivial damage, risks hand injury.</summary>
        Fists,

        /// <summary>Fast, low durability, quiet instant kill on a Dormant zombie.</summary>
        KitchenKnife,

        /// <summary>Reliable medium default with very high durability; doubles as a prying tool.</summary>
        Crowbar,

        /// <summary>High damage, dual-use for firewood and skulls.</summary>
        Hatchet,

        /// <summary>Very high damage, slow, heavy two-handed swing.</summary>
        FireAxe,

        /// <summary>Medium-high damage with strong knockback.</summary>
        BaseballBat,

        /// <summary>Extreme damage, very slow and exhausting; breaks barricades and walls.</summary>
        Sledgehammer,

        /// <summary>Long reach: strikes from outside grapple range through a window or fence.</summary>
        Pitchfork,

        /// <summary>Crafted long reach with very low durability.</summary>
        Spear,
    }

    /// <summary>Authored melee weapon numbers from docs/04, 4.7.</summary>
    public readonly struct MeleeWeaponProfile
    {
        /// <summary>Base raw damage at full charge before hit-zone scaling.</summary>
        public float FullChargeDamage { get; }

        /// <summary>Seconds of wind-up to reach full charge (0.35-0.8 s, slower for sledgehammer).</summary>
        public float ChargeSeconds { get; }

        /// <summary>Stamina cost of a full-charge swing (12-22 for standard weapons).</summary>
        public float FullChargeStamina { get; }

        /// <summary>Reach in metres. Above 1.5 m strikes from outside grapple range.</summary>
        public float ReachMetres { get; }

        /// <summary>Approximate clean hits from pristine condition before breaking (0 = indestructible).</summary>
        public float MaxDurabilityHits { get; }

        /// <summary>True if a head blow on a Dormant zombie executes quietly in one strike.</summary>
        public bool CanQuietlyExecuteDormant { get; }

        /// <summary>Creates a weapon row.</summary>
        public MeleeWeaponProfile(
            float fullChargeDamage,
            float chargeSeconds,
            float fullChargeStamina,
            float reachMetres,
            float maxDurabilityHits,
            bool canQuietlyExecuteDormant = false)
        {
            FullChargeDamage = fullChargeDamage;
            ChargeSeconds = chargeSeconds;
            FullChargeStamina = fullChargeStamina;
            ReachMetres = reachMetres;
            MaxDurabilityHits = maxDurabilityHits;
            CanQuietlyExecuteDormant = canQuietlyExecuteDormant;
        }
    }

    /// <summary>Authored weapon table and durability model of docs/04, 4.7.</summary>
    public static class MeleeWeaponTable
    {
        private static readonly MeleeWeaponProfile[] Profiles =
        {
            //                        dmg   charge  stam  reach  hits  stealthExec
            new MeleeWeaponProfile(   7f,   0.30f,   8f,  0.85f,   0f, false), // Fists
            new MeleeWeaponProfile(  18f,   0.35f,  12f,  0.95f,  18f, true),  // KitchenKnife
            new MeleeWeaponProfile(  28f,   0.52f,  15f,  1.20f, 140f, false), // Crowbar
            new MeleeWeaponProfile(  34f,   0.50f,  15f,  1.15f,  65f, false), // Hatchet
            new MeleeWeaponProfile(  44f,   0.72f,  20f,  1.35f,  90f, false), // FireAxe
            new MeleeWeaponProfile(  31f,   0.50f,  15f,  1.25f,  60f, false), // BaseballBat
            new MeleeWeaponProfile(  56f,   0.85f,  22f,  1.35f,  95f, false), // Sledgehammer
            new MeleeWeaponProfile(  27f,   0.65f,  16f,  1.90f,  28f, false), // Pitchfork
            new MeleeWeaponProfile(  26f,   0.62f,  15f,  1.95f,  14f, false), // Spear
        };

        /// <summary>The authored row for <paramref name="kind"/>.</summary>
        public static MeleeWeaponProfile For(MeleeWeaponKind kind) => Profiles[(int)kind];

        /// <summary>
        /// Effective charge duration after clothing bulk. Docs/04, 4.7: winter travel kit slows
        /// swings noticeably, making it a bad fight loadout.
        /// </summary>
        public static float ChargeDurationWithBulk(MeleeWeaponKind kind, float totalBulk)
        {
            return For(kind).ChargeSeconds * (1f + math.clamp(totalBulk, 0f, 1.5f) * 0.25f);
        }
    }

    /// <summary>
    /// One carried weapon with condition degradation and partial repair that permanently lowers
    /// its condition ceiling (docs/04, 4.7 and docs/06).
    /// </summary>
    public sealed class MeleeWeaponInstance
    {
        /// <summary>Ceiling lost permanently each time the weapon is repaired.</summary>
        public const float CeilingLossPerRepair = 0.12f;

        /// <summary>Weapon archetype.</summary>
        public MeleeWeaponKind Kind { get; }

        /// <summary>Current condition, 0 (broken) to <see cref="ConditionCeiling"/>.</summary>
        public float Condition { get; private set; } = 1f;

        /// <summary>Highest condition reachable after past repairs, 0.2 to 1.</summary>
        public float ConditionCeiling { get; private set; } = 1f;

        /// <summary>True once durability is exhausted.</summary>
        public bool IsBroken => MeleeWeaponTable.For(Kind).MaxDurabilityHits > 0f && Condition <= 0f;

        /// <summary>Authored weapon stats.</summary>
        public MeleeWeaponProfile Profile => MeleeWeaponTable.For(Kind);

        /// <summary>Creates a weapon instance.</summary>
        public MeleeWeaponInstance(MeleeWeaponKind kind, float initialCondition = 1f)
        {
            Kind = kind;
            Condition = math.clamp(initialCondition, 0f, 1f);
        }

        /// <summary>
        /// Computes strike damage and degrades durability. Clipping a hard wall wears a blade
        /// twice as fast as landing on flesh.
        /// </summary>
        public float RegisterStrike(float charge01, float playerMeleeMultiplier = 1f, bool clippedEnvironment = false)
        {
            if (IsBroken)
            {
                return MeleeWeaponTable.For(MeleeWeaponKind.Fists).FullChargeDamage * 0.5f;
            }

            var clampedCharge = math.clamp(charge01, 0.15f, 1f);
            // Early release is a weak flick; a full charge is required for a reliable kill.
            var chargeCurve = clampedCharge * clampedCharge;
            var conditionScale = math.lerp(0.65f, 1f, Condition);
            var damage = Profile.FullChargeDamage * chargeCurve * conditionScale * math.max(0.1f, playerMeleeMultiplier);

            if (Profile.MaxDurabilityHits > 0f)
            {
                var wear = (clippedEnvironment ? 2f : 1f) / Profile.MaxDurabilityHits;
                Condition = math.max(0f, Condition - wear);
            }

            return clippedEnvironment ? 0f : damage;
        }

        /// <summary>
        /// Repairs the weapon by <paramref name="amount"/>, permanently lowering
        /// <see cref="ConditionCeiling"/> so nothing lasts forever.
        /// </summary>
        public void Repair(float amount)
        {
            if (amount <= 0f || Profile.MaxDurabilityHits <= 0f)
            {
                return;
            }

            ConditionCeiling = math.max(0.25f, ConditionCeiling - CeilingLossPerRepair);
            Condition = math.min(ConditionCeiling, Condition + amount);
        }
    }
}
