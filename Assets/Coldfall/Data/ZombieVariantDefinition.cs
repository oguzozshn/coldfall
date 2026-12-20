using UnityEngine;

namespace Coldfall.Data
{
    /// <summary>
    /// Authored data definition for one of the four zombie variants (docs/09-technical-architecture.md,
    /// 9.6 and docs/04-zombies-and-combat.md, 4.6). Pure data, zero logic.
    /// </summary>
    [CreateAssetMenu(menuName = "Coldfall/Data/Zombie Variant Definition", fileName = "ZombieVariant_")]
    public sealed class ZombieVariantDefinition : ScriptableObject
    {
        [Tooltip("Unique identifier: walker, crawler, fresh or bloated.")]
        public string variantId = "walker";

        [Range(0f, 1f)]
        [Tooltip("Share of a district's population. All four variants must sum to 1.0.")]
        public float populationShare = 0.80f;

        [Min(0.1f)]
        public float speedMultiplier = 1.0f;

        [Min(0.1f)]
        public float perceptionMultiplier = 1.0f;

        [Min(0.1f)]
        public float reactionDelayMultiplier = 1.0f;

        [Tooltip("True for Crawler: prone locomotion set, leg-grabbing attacks.")]
        public bool isProne;

        [Tooltip("True for Fresh: ignores the -15 degC / blizzard stiffening threshold for its first days.")]
        public bool ignoresFreezingInitially;

        [Min(0f)]
        public float freshFreezeImmunityDays = 3f;

        [Tooltip("True for Bloated: ruptures on heavy melee damage into a spore and noise cloud.")]
        public bool burstsIntoSporeCloud;

        [Min(0f)]
        public float burstDamageThreshold = 24f;

        [Min(0f)]
        public float burstNoiseRadiusMetres = 35f;
    }
}
