using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The four swappable clothing sets on the shared zombie rig (docs/07-art-direction.md, 7.9
    /// and docs/10-roadmap.md, M2).
    /// </summary>
    public enum ZombieClothingSet : byte
    {
        /// <summary>Canvas work jacket, denim trousers, heavy cuffs.</summary>
        Work = 0,

        /// <summary>Everyday flannel/hoodie and worn trousers.</summary>
        Casual = 1,

        /// <summary>Heavy outdoor parka and hood.</summary>
        Outdoor = 2,

        /// <summary>Structured utility/service uniform with belt and collar.</summary>
        Uniform = 3,
    }

    /// <summary>
    /// The three authored locomotion sets on the shared zombie rig (docs/07-art-direction.md, 7.9).
    /// </summary>
    public enum ZombieLocomotionSet : byte
    {
        /// <summary>Standard upright walk and pursuit.</summary>
        Upright = 0,

        /// <summary>Prone arm-dragging crawl for the Crawler variant and crippled walkers.</summary>
        Prone = 1,

        /// <summary>Heavy, swaying lumbering gait for Bloated or deeply Stiffened agents.</summary>
        Slow = 2,
    }

    /// <summary>
    /// Pure visual parameters derived from a <see cref="ZombieBrain"/> so the fungal readability
    /// system, blendshapes, proportion jitter and locomotion selection are unit-testable without
    /// a scene (docs/07, 7.9 and docs/04, 4.6/4.10).
    /// </summary>
    public readonly struct ZombieVisualParameters
    {
        /// <summary>_FungalGrowth shader parameter, 0 (Fresh) to 1 (heavily sporing).</summary>
        public float FungalGrowth { get; }

        /// <summary>_FrostStiffness shader parameter, 0 to 1.</summary>
        public float FrostStiffness { get; }

        /// <summary>Weight of blendshape 0 (<c>BloatedSwelling</c>), 0 to 100.</summary>
        public float SwellingBlendWeight { get; }

        /// <summary>Weight of blendshape 1 (<c>CorpseSlump</c>), 0 to 100.</summary>
        public float CorpseSlumpBlendWeight { get; }

        /// <summary>Deterministic height/proportion scale in [0.94, 1.06]. Docs/07, 7.9.</summary>
        public float ProportionScale { get; }

        /// <summary>Deterministic clothing set assigned from the agent seed.</summary>
        public ZombieClothingSet Clothing { get; }

        /// <summary>Active locomotion animation set.</summary>
        public ZombieLocomotionSet Locomotion { get; }

        /// <summary>Animator playback speed multiplier.</summary>
        public float PlaybackSpeed { get; }

        /// <summary>Creates a snapshot of visual parameters.</summary>
        public ZombieVisualParameters(
            float fungalGrowth,
            float frostStiffness,
            float swellingBlendWeight,
            float corpseSlumpBlendWeight,
            float proportionScale,
            ZombieClothingSet clothing,
            ZombieLocomotionSet locomotion,
            float playbackSpeed)
        {
            FungalGrowth = fungalGrowth;
            FrostStiffness = frostStiffness;
            SwellingBlendWeight = swellingBlendWeight;
            CorpseSlumpBlendWeight = corpseSlumpBlendWeight;
            ProportionScale = proportionScale;
            Clothing = clothing;
            Locomotion = locomotion;
            PlaybackSpeed = playbackSpeed;
        }

        /// <summary>
        /// Evaluates visual parameters for <paramref name="brain"/> and any hours elapsed since it
        /// became a corpse.
        /// </summary>
        public static ZombieVisualParameters Evaluate(ZombieBrain brain, float corpseAgeDays = 0f)
        {
            if (brain == null)
            {
                return new ZombieVisualParameters(
                    0.45f, 0f, 0f, 0f, 1f, ZombieClothingSet.Work, ZombieLocomotionSet.Upright, 1f);
            }

            // Deterministic per-instance jitter from seed without consuming the brain's runtime RNG.
            var hash = brain.Seed * 747796405u + 2891336453u;
            var jitter01 = (hash & 0xFFFFu) / 65535f;
            var proportion = math.lerp(0.94f, 1.06f, jitter01);
            var clothing = (ZombieClothingSet)((hash >> 16) & 3u);

            // Docs/07, 7.9: low growth means Fresh (recently turned and dangerous); corpses keep
            // growing fungal crust over days (docs/04, 4.10).
            float growth;
            if (brain.Variant == ZombieVariantKind.Fresh && brain.DaysSinceTurned < ZombieVariantTable.FreshFreezeImmunityDays)
            {
                growth = math.clamp(0.05f + brain.DaysSinceTurned * 0.04f, 0.04f, 0.18f);
            }
            else if (brain.Variant == ZombieVariantKind.Bloated)
            {
                growth = 0.88f;
            }
            else
            {
                growth = math.clamp(0.32f + brain.DaysSinceTurned * 0.025f, 0.30f, 0.82f);
            }

            if (brain.IsDead)
            {
                growth = math.clamp(growth + math.max(0f, corpseAgeDays) * 0.12f, growth, 1.0f);
            }

            var swelling = brain.Variant == ZombieVariantKind.Bloated && !brain.IsDead ? 100f : 0f;
            var slump = brain.IsDead ? 100f : 0f;

            var locomotion = brain.IsProne
                ? ZombieLocomotionSet.Prone
                : brain.Variant == ZombieVariantKind.Bloated || brain.Freezing.IsStiffened
                    ? ZombieLocomotionSet.Slow
                    : ZombieLocomotionSet.Upright;

            var playback = math.lerp(1.0f, 0.58f, brain.Freezing.Stiffness)
                           * (brain.Variant == ZombieVariantKind.Fresh ? 1.15f : 1f);

            return new ZombieVisualParameters(
                growth,
                brain.Freezing.Stiffness,
                swelling,
                slump,
                proportion,
                clothing,
                locomotion,
                playback);
        }
    }
}
