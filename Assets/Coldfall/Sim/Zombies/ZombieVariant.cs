namespace Coldfall.Sim
{
    /// <summary>
    /// The four variants of docs/04-zombies-and-combat.md, 4.6 — all built on one rig with no
    /// video-game enemy escalation.
    /// </summary>
    public enum ZombieVariantKind
    {
        /// <summary>~80% share: the baseline unit of threat.</summary>
        Walker,

        /// <summary>~10% share: prone, slow, hard to spot in grass or drifts, grabs at the legs.</summary>
        Crawler,

        /// <summary>~7% share: recently turned, faster and sharper, ignores stiffening at first.</summary>
        Fresh,

        /// <summary>~3% share: bursts on a heavy blow into a spore and noise cloud.</summary>
        Bloated,
    }

    /// <summary>Where a melee blow landed on a zombie. Docs/04, 4.7.</summary>
    public enum ZombieHitZone
    {
        /// <summary>Lethal multiplier: a full-charge heavy blow here kills in one hit.</summary>
        Head,

        /// <summary>Staggers and pushes back, but kills only by attrition.</summary>
        Torso,

        /// <summary>Cripples speed or reach; a crippled leg turns a walker into a crawler.</summary>
        Limb,
    }

    /// <summary>
    /// Authored numbers for one <see cref="ZombieVariantKind"/>. Temporary code table until the
    /// <c>ZombieVariantDefinition</c> assets of docs/09, 9.6 are authored.
    /// </summary>
    public readonly struct ZombieVariantProfile
    {
        /// <summary>Population share across a district, summing to 1.</summary>
        public float PopulationShare { get; }

        /// <summary>Multiplier on movement speeds.</summary>
        public float SpeedMultiplier { get; }

        /// <summary>Multiplier on hearing and sight ranges.</summary>
        public float PerceptionMultiplier { get; }

        /// <summary>Multiplier on the Alert reaction delay.</summary>
        public float ReactionDelayMultiplier { get; }

        /// <summary>True if the variant crawls prone and attacks legs.</summary>
        public bool IsProne { get; }

        /// <summary>True if heavy damage ruptures a fungal spore cloud.</summary>
        public bool BurstsOnHeavyHit { get; }

        /// <summary>Creates a profile row.</summary>
        public ZombieVariantProfile(
            float populationShare,
            float speedMultiplier,
            float perceptionMultiplier,
            float reactionDelayMultiplier,
            bool isProne,
            bool burstsOnHeavyHit)
        {
            PopulationShare = populationShare;
            SpeedMultiplier = speedMultiplier;
            PerceptionMultiplier = perceptionMultiplier;
            ReactionDelayMultiplier = reactionDelayMultiplier;
            IsProne = isProne;
            BurstsOnHeavyHit = burstsOnHeavyHit;
        }
    }

    /// <summary>
    /// The authored variant table and combat damage rules of docs/04, 4.6 and 4.7.
    /// </summary>
    public static class ZombieVariantTable
    {
        /// <summary>Game days after turning during which a Fresh zombie ignores the freezing threshold.</summary>
        public const float FreshFreezeImmunityDays = 3f;

        /// <summary>Single-hit applied damage at or above which a Bloated zombie ruptures.</summary>
        public const float BloatedBurstDamageThreshold = 24f;

        /// <summary>Noise radius emitted when a Bloated zombie bursts, in metres.</summary>
        public const float BloatedBurstNoiseRadius = 35f;

        /// <summary>District attraction added when a Bloated zombie bursts.</summary>
        public const float BloatedBurstAttraction = 18f;

        /// <summary>Game minutes for which a Bloated spore cloud lingers locally. Docs/04, 4.6.</summary>
        public const float BloatedSporeDurationMinutes = 10f;

        /// <summary>Radius within which a Bloated burst triggers a coughing fit, in metres.</summary>
        public const float BloatedSporeRadiusMetres = 4.5f;

        private static readonly ZombieVariantProfile[] Profiles =
        {
            //                        share  speed  percept  delay  prone  bursts
            new ZombieVariantProfile(0.80f, 1.00f, 1.00f,   1.00f, false, false), // Walker
            new ZombieVariantProfile(0.10f, 0.38f, 0.90f,   1.05f, true,  false), // Crawler
            new ZombieVariantProfile(0.07f, 1.18f, 1.20f,   0.75f, false, false), // Fresh
            new ZombieVariantProfile(0.03f, 0.68f, 0.90f,   1.15f, false, true),  // Bloated
        };

        /// <summary>The authored profile for <paramref name="kind"/>.</summary>
        public static ZombieVariantProfile For(ZombieVariantKind kind) => Profiles[(int)kind];

        /// <summary>Picks a variant deterministically from a uniform roll in [0, 1).</summary>
        public static ZombieVariantKind PickFromRoll(float roll01)
        {
            if (roll01 < 0.80f)
            {
                return ZombieVariantKind.Walker;
            }

            if (roll01 < 0.90f)
            {
                return ZombieVariantKind.Crawler;
            }

            return roll01 < 0.97f ? ZombieVariantKind.Fresh : ZombieVariantKind.Bloated;
        }

        /// <summary>Damage multiplier for a melee hit zone. Docs/04, 4.7.</summary>
        public static float HitZoneMultiplier(ZombieHitZone zone)
        {
            return zone switch
            {
                ZombieHitZone.Head => 3.2f,
                ZombieHitZone.Torso => 0.85f,
                ZombieHitZone.Limb => 0.60f,
                _ => 1f,
            };
        }
    }
}
