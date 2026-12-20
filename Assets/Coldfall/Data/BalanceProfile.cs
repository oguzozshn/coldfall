using UnityEngine;

namespace Coldfall.Data
{
    /// <summary>
    /// Global tuning constants for Coldfall (docs/09-technical-architecture.md, 9.6).
    /// <para>
    /// Holds the load-bearing four-dose antifungal count, the -15 degC freezing threshold, the
    /// 0.9 s / 2.2 s grapple break-out windows, and the 120 live-agent cap. Pure data, zero logic.
    /// </para>
    /// </summary>
    [CreateAssetMenu(menuName = "Coldfall/Data/Balance Profile", fileName = "BalanceProfile")]
    public sealed class BalanceProfile : ScriptableObject
    {
        [Header("Freezing threshold (docs/04, 4.2)")]
        public float freezingThresholdCelsius = -15f;
        public float freezingTransitionSeconds = 60f;
        public float normalPursuitSpeed = 3.2f;
        public float stiffenedPursuitSpeed = 1.8f;
        public float normalHearingMultiplier = 1.0f;
        public float stiffenedHearingMultiplier = 0.5f;
        public float normalReactionDelaySeconds = 0.4f;
        public float stiffenedReactionDelaySeconds = 1.4f;

        [Header("Grapple and combat (docs/04, 4.7)")]
        public float normalBreakOutWindowSeconds = 0.9f;
        public float stiffenedBreakOutWindowSeconds = 2.2f;
        public float shoveStaminaCost = 6f;
        public float vocalisationNoiseRadiusMetres = 25f;

        [Header("Horde meta-simulation (docs/04, 4.5 & docs/09, 9.8)")]
        public int maxLiveZombieAgents = 120;
        public float minMaterializeDistanceMetres = 25f;
        public float preservedPursuitMinutes = 10f;
        public int winterConsolidationDay = 28;

        [Header("Antifungal economy (docs/03, 3.6 & docs/09, 9.6)")]
        [Tooltip("Load-bearing constant: must be 4 (one 3-dose cure + 1 spare). Validated on every build.")]
        public int regionAntifungalDoseCount = 4;
        public int dosesPerCure = 3;
        public float antifungalFreezeRuinCelsius = -5f;
        public float antifungalCourseHours = 72f;
    }
}
