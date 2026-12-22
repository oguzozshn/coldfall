using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The untreated stages of a fungal zombie bite from docs/03-survival-systems.md, 3.6.
    /// </summary>
    public enum FungalBiteStage
    {
        /// <summary>Not bitten, or cured by completing the 72-hour antifungal course.</summary>
        None,

        /// <summary>0-8 h: no symptoms yet; the cheapest window in which to find shelter and begin treatment.</summary>
        Incubation,

        /// <summary>8-24 h: +1.5 degC core fever, -20% stamina, light nausea.</summary>
        Fever,

        /// <summary>24-60 h: -45% stamina cap, aim sway doubled, intermittent vision blur.</summary>
        Weakness,

        /// <summary>60-84 h: cannot run, frequent blackouts, cannot defend meaningfully.</summary>
        Collapse,

        /// <summary>84-96 h: terminal.</summary>
        Death,
    }

    /// <summary>State of the three-dose, 72-hour systemic antifungal course.</summary>
    public enum AntifungalCourseState
    {
        /// <summary>No course started.</summary>
        NotStarted,

        /// <summary>In progress; all eight requirements must hold until hour 72 with 3 valid doses.</summary>
        Active,

        /// <summary>Completed 72 hours with all three doses and every requirement satisfied.</summary>
        Succeeded,

        /// <summary>Violated one of the eight requirements; cannot be salvaged.</summary>
        Failed,
    }

    /// <summary>Why an antifungal course failed permanently. Docs/03, 3.6 and M2 exit criterion 7.</summary>
    public enum AntifungalFailureReason
    {
        /// <summary>No failure.</summary>
        None,

        /// <summary>The dose vial was ruined by freezing below -5 degC or already used.</summary>
        InvalidOrFrozenDose,

        /// <summary>Requirement 2: first dose was not administered within 24 h of the bite.</summary>
        FirstDoseTooLate,

        /// <summary>Requirement 1: follow-up dose administered before 18 h or missed past 30 h (24 h +/- 6 h).</summary>
        MissedDoseWindow,

        /// <summary>Requirement 3: player sprinted, fought or chopped wood during the 72 hours.</summary>
        ExcessExertion,

        /// <summary>Requirement 4: player went outdoors or moved to a different building.</summary>
        LeftShelter,

        /// <summary>Requirement 5: hydration fell to or below 60%.</summary>
        HydrationTooLow,

        /// <summary>Requirement 6: calories fell below 1,800 kcal.</summary>
        CaloriesTooLow,

        /// <summary>Requirement 7: core temperature left the 36.0-39.0 degC band.</summary>
        CoreTemperatureOutOfRange,

        /// <summary>Requirement 8: slept fewer than 8 game hours in one of the three 24-hour days.</summary>
        InsufficientSleep,
    }

    /// <summary>
    /// The four fixed, non-randomised locations of every antifungal vial in Hallow Valley
    /// (docs/03-survival-systems.md, 3.6). Knowing where they are is Pillar 4 progression.
    /// </summary>
    public enum AntifungalDoseLocation
    {
        /// <summary>1. Cross Street pharmacy, locked steel controlled-substances cabinet.</summary>
        CrossStreetPharmacyCabinet = 0,

        /// <summary>2. Hallow Dam control building first-aid locker.</summary>
        HallowDamFirstAidLocker = 1,

        /// <summary>3. Veterinary clinic cold store on Mill Row.</summary>
        MillRowVetClinicColdStore = 2,

        /// <summary>4. EMS truck parked at the sealed fairground gate.</summary>
        FairgroundGateEmsTruck = 3,
    }

    /// <summary>
    /// One injectable antifungal dose vial.
    /// <para>
    /// Caching vials carelessly in an unheated room below -5 degC ruins them permanently,
    /// destroying the only cure in the valley (docs/03, 3.6 and M2 exit criterion 7).
    /// </para>
    /// </summary>
    public sealed class AntifungalDose
    {
        /// <summary>Temperature in Celsius below which an unconsumed vial freezes and spoils.</summary>
        public const float FreezeRuinCelsius = -5f;

        /// <summary>Mass of one injectable antifungal vial in kilograms (docs/06, 6.5).</summary>
        public const float WeightKg = 0.15f;

        /// <summary>Which of the four valley locations this vial came from.</summary>
        public AntifungalDoseLocation Origin { get; }

        /// <summary>True once injected.</summary>
        public bool IsConsumed { get; private set; }

        /// <summary>True once exposed to storage temperatures below -5 degC.</summary>
        public bool IsRuined { get; private set; }

        /// <summary>True if the vial can still be injected.</summary>
        public bool IsUsable => !IsConsumed && !IsRuined;

        /// <summary>Creates an unconsumed vial from one of the four fixed sites.</summary>
        public AntifungalDose(AntifungalDoseLocation origin)
        {
            Origin = origin;
        }

        /// <summary>
        /// Checks storage temperature on a world tick; exposure below -5 degC ruins the vial.
        /// </summary>
        public void StepStorage(float ambientCelsius)
        {
            if (!IsConsumed && ambientCelsius < FreezeRuinCelsius)
            {
                IsRuined = true;
            }
        }

        internal bool TryConsume()
        {
            if (!IsUsable)
            {
                return false;
            }

            IsConsumed = true;
            return true;
        }
    }

    /// <summary>
    /// Enforces the load-bearing four-dose valley economy of docs/03, 3.6 and docs/09, 9.6.
    /// </summary>
    public static class AntifungalEconomy
    {
        /// <summary>Total doses in the entire region: one 3-dose cure and one spare vial.</summary>
        public const int RegionDoseCount = 4;

        /// <summary>Doses required for one complete cure.</summary>
        public const int DosesPerCure = 3;

        /// <summary>Creates the canonical four vials for a new run.</summary>
        public static AntifungalDose[] CreateRegionSupply()
        {
            return new[]
            {
                new AntifungalDose(AntifungalDoseLocation.CrossStreetPharmacyCabinet),
                new AntifungalDose(AntifungalDoseLocation.HallowDamFirstAidLocker),
                new AntifungalDose(AntifungalDoseLocation.MillRowVetClinicColdStore),
                new AntifungalDose(AntifungalDoseLocation.FairgroundGateEmsTruck),
            };
        }

        /// <summary>
        /// Build-time authoring check required by docs/09, 9.6: any region dose count other than
        /// four fails loudly.
        /// </summary>
        public static bool ValidateSupply(IReadOnlyCollection<AntifungalDose> supply) =>
            supply != null && supply.Count == RegionDoseCount;
    }

    /// <summary>
    /// Player state sampled on each body/needs tick while an antifungal course is running.
    /// </summary>
    public struct AntifungalMonitorContext
    {
        /// <summary>True while inside an enclosed building.</summary>
        public bool IsIndoors;

        /// <summary>Stable identifier of the building the character is standing inside.</summary>
        public int BuildingId;

        /// <summary>True if the character sprinted on this step.</summary>
        public bool IsSprinting;

        /// <summary>True if the character swung a weapon, shoved, or was grappled on this step.</summary>
        public bool IsFighting;

        /// <summary>True if the character performed heavy work such as chopping wood.</summary>
        public bool IsChopping;

        /// <summary>True while the character is asleep, accumulating towards the 8 h/day requirement.</summary>
        public bool IsAsleep;

        /// <summary>Current hydration percentage, 0 to 100.</summary>
        public float HydrationPercent;

        /// <summary>Current calories in kcal.</summary>
        public float Calories;

        /// <summary>Current core body temperature in Celsius.</summary>
        public float CoreCelsius;
    }

    /// <summary>
    /// The fungal bite clock and the eight-requirement, 72-hour systemic antifungal course of
    /// docs/03-survival-systems.md, 3.6 and M2 exit criterion 7.
    /// <para>
    /// The cure does not cost an item; it costs three days of a stockpile you had to build before
    /// you were bitten.
    /// </para>
    /// </summary>
    public sealed class BiteInfection
    {
        /// <summary>Deadline after a bite within which Dose 1 must be injected, in game hours.</summary>
        public const float FirstDoseDeadlineHours = 24f;

        /// <summary>Earliest allowed gap between consecutive doses (24 - 6 = 18 h).</summary>
        public const float MinDoseIntervalHours = 18f;

        /// <summary>Latest allowed gap between consecutive doses (24 + 6 = 30 h).</summary>
        public const float MaxDoseIntervalHours = 30f;

        /// <summary>Total duration of the course from Dose 1, in game hours.</summary>
        public const float CourseDurationHours = 72f;

        /// <summary>Minimum hydration percentage required throughout (> 60%).</summary>
        public const float MinHydrationPercent = 60f;

        /// <summary>Minimum calories required throughout (>= 1,800 kcal).</summary>
        public const float MinCalories = 1800f;

        /// <summary>Calorie burn multiplier from the course's fever surcharge (+20%).</summary>
        public const float FeverCalorieSurchargeMultiplier = 1.20f;

        /// <summary>Minimum core temperature allowed during treatment, in Celsius.</summary>
        public const float MinCoreCelsius = 36.0f;

        /// <summary>Maximum core temperature allowed during treatment, in Celsius.</summary>
        public const float MaxCoreCelsius = 39.0f;

        /// <summary>Minimum sleep hours required in each 24-hour treatment day.</summary>
        public const float MinSleepHoursPerDay = 8f;

        /// <summary>Untreated hours to death (inside the 84-96 h terminal band of docs/03, 3.6).</summary>
        public const float TerminalHours = 88f;

        private float _hoursSinceLastDose;
        private float _sleepHoursInCurrentDay;
        private int _completedTreatmentDays;
        private int _boundBuildingId;

        /// <summary>Raised immediately when a bite breaks the skin, until acknowledged by UI/audio.</summary>
        public bool HasUnacknowledgedBiteNotification { get; private set; }

        /// <summary>Total bites suffered in this run. A second bite is always fatal for lack of doses.</summary>
        public int TotalBitesThisRun { get; private set; }

        /// <summary>True while the character carries an active fungal bite infection.</summary>
        public bool IsInfected { get; private set; }

        /// <summary>True once a previous bite in this run was cured by completing the course.</summary>
        public bool WasCuredOnce { get; private set; }

        /// <summary>Game hours elapsed since the active bite broke skin.</summary>
        public float ElapsedSinceBiteHours { get; private set; }

        /// <summary>Game hours elapsed since Dose 1 started the course.</summary>
        public float CourseElapsedHours { get; private set; }

        /// <summary>How many valid doses (0 to 3) have been injected on this course.</summary>
        public int DosesAdministered { get; private set; }

        /// <summary>Current state of the antifungal course.</summary>
        public AntifungalCourseState CourseState { get; private set; } = AntifungalCourseState.NotStarted;

        /// <summary>Reason the course failed, if <see cref="CourseState"/> is <see cref="AntifungalCourseState.Failed"/>.</summary>
        public AntifungalFailureReason FailureReason { get; private set; } = AntifungalFailureReason.None;

        /// <summary>True once the untreated or failed fungal infection reaches the terminal stage.</summary>
        public bool IsDead => Stage == FungalBiteStage.Death;

        /// <summary>Current clinical stage of the infection.</summary>
        public FungalBiteStage Stage
        {
            get
            {
                if (!IsInfected)
                {
                    return FungalBiteStage.None;
                }

                // An active, compliant course arrests progression beyond the fever stage while the
                // body fights it off; failing the course lets the clock run to completion.
                if (CourseState == AntifungalCourseState.Active)
                {
                    return ElapsedSinceBiteHours < 8f ? FungalBiteStage.Incubation : FungalBiteStage.Fever;
                }

                if (ElapsedSinceBiteHours < 8f)
                {
                    return FungalBiteStage.Incubation;
                }

                if (ElapsedSinceBiteHours < 24f)
                {
                    return FungalBiteStage.Fever;
                }

                if (ElapsedSinceBiteHours < 60f)
                {
                    return FungalBiteStage.Weakness;
                }

                return ElapsedSinceBiteHours < TerminalHours
                    ? FungalBiteStage.Collapse
                    : FungalBiteStage.Death;
            }
        }

        /// <summary>Core temperature fever offset in Celsius (+1.5 degC during Fever and beyond).</summary>
        public float FeverCelsiusOffset =>
            Stage >= FungalBiteStage.Fever && Stage < FungalBiteStage.Death ? 1.5f : 0f;

        /// <summary>Stamina cap multiplier imposed by the current bite stage.</summary>
        public float StaminaCapMultiplier => Stage switch
        {
            FungalBiteStage.Fever => 0.80f,
            FungalBiteStage.Weakness => 0.55f,
            FungalBiteStage.Collapse => 0.30f,
            FungalBiteStage.Death => 0f,
            _ => 1f,
        };

        /// <summary>Aim steadiness multiplier (0.5 in Weakness = aim sway doubled). Docs/03, 3.6.</summary>
        public float AimSteadinessMultiplier =>
            Stage >= FungalBiteStage.Weakness ? 0.5f : 1f;

        /// <summary>False once Collapse forbids running.</summary>
        public bool CanRun => Stage < FungalBiteStage.Collapse;

        /// <summary>Calorie burn multiplier (+20% fever surcharge during active treatment or fever).</summary>
        public float CalorieBurnMultiplier =>
            CourseState == AntifungalCourseState.Active || Stage >= FungalBiteStage.Fever
                ? FeverCalorieSurchargeMultiplier
                : 1f;

        /// <summary>Restores the fungal bite and course state from a binary save.</summary>
        public void RestoreSavedState(
            bool isInfected,
            bool wasCuredOnce,
            int totalBitesThisRun,
            float elapsedSinceBiteHours,
            float courseElapsedHours,
            int dosesAdministered,
            AntifungalCourseState courseState,
            AntifungalFailureReason failureReason,
            float hoursSinceLastDose,
            float sleepHoursInCurrentDay,
            int completedTreatmentDays,
            int boundBuildingId,
            bool hasUnacknowledgedNotification)
        {
            IsInfected = isInfected;
            WasCuredOnce = wasCuredOnce;
            TotalBitesThisRun = totalBitesThisRun;
            ElapsedSinceBiteHours = elapsedSinceBiteHours;
            CourseElapsedHours = courseElapsedHours;
            DosesAdministered = dosesAdministered;
            CourseState = courseState;
            FailureReason = failureReason;
            _hoursSinceLastDose = hoursSinceLastDose;
            _sleepHoursInCurrentDay = sleepHoursInCurrentDay;
            _completedTreatmentDays = completedTreatmentDays;
            _boundBuildingId = boundBuildingId;
            HasUnacknowledgedBiteNotification = hasUnacknowledgedNotification;
        }

        /// <summary>Exports internal course timers for binary serialization.</summary>
        public void GetInternalTimers(
            out float hoursSinceLastDose,
            out float sleepHoursInCurrentDay,
            out int completedTreatmentDays,
            out int boundBuildingId)
        {
            hoursSinceLastDose = _hoursSinceLastDose;
            sleepHoursInCurrentDay = _sleepHoursInCurrentDay;
            completedTreatmentDays = _completedTreatmentDays;
            boundBuildingId = _boundBuildingId;
        }

        /// <summary>
        /// Inflicts a skin-breaking bite: raises the immediate unmissable notification and starts
        /// the 84-96 h countdown.
        /// </summary>
        public void ContractBite()
        {
            TotalBitesThisRun++;
            HasUnacknowledgedBiteNotification = true;

            if (IsInfected)
            {
                return;
            }

            IsInfected = true;
            ElapsedSinceBiteHours = 0f;
            CourseElapsedHours = 0f;
            DosesAdministered = 0;
            _hoursSinceLastDose = 0f;
            _sleepHoursInCurrentDay = 0f;
            _completedTreatmentDays = 0;
            CourseState = AntifungalCourseState.NotStarted;
            FailureReason = AntifungalFailureReason.None;
        }

        /// <summary>Marks the immediate bite notification as displayed to the player.</summary>
        public void AcknowledgeBiteNotification()
        {
            HasUnacknowledgedBiteNotification = false;
        }

        /// <summary>
        /// Injects an antifungal dose to start or continue the 72-hour course.
        /// </summary>
        public bool TryAdministerDose(AntifungalDose dose, AntifungalMonitorContext context)
        {
            if (!IsInfected || CourseState == AntifungalCourseState.Failed || CourseState == AntifungalCourseState.Succeeded)
            {
                return false;
            }

            if (dose == null || !dose.IsUsable)
            {
                return false;
            }

            if (CourseState == AntifungalCourseState.NotStarted)
            {
                if (ElapsedSinceBiteHours > FirstDoseDeadlineHours)
                {
                    Fail(AntifungalFailureReason.FirstDoseTooLate);
                    return false;
                }

                var precheck = CheckInstantRequirements(context, bindBuilding: true);
                if (precheck != AntifungalFailureReason.None)
                {
                    // Do not waste the vial if the player has not even stepped inside a shelter,
                    // unless they actually injected and violated conditions mid-course.
                    if (!dose.TryConsume())
                    {
                        return false;
                    }

                    CourseState = AntifungalCourseState.Active;
                    DosesAdministered = 1;
                    Fail(precheck);
                    return false;
                }

                if (!dose.TryConsume())
                {
                    return false;
                }

                _boundBuildingId = context.BuildingId;
                CourseState = AntifungalCourseState.Active;
                CourseElapsedHours = 0f;
                DosesAdministered = 1;
                _hoursSinceLastDose = 0f;
                _sleepHoursInCurrentDay = 0f;
                _completedTreatmentDays = 0;
                return true;
            }

            // Subsequent doses (2 and 3): must land inside 24 h +/- 6 h (18-30 h) of the previous dose.
            if (DosesAdministered >= AntifungalEconomy.DosesPerCure)
            {
                return false;
            }

            if (!dose.TryConsume())
            {
                return false;
            }

            if (_hoursSinceLastDose < MinDoseIntervalHours || _hoursSinceLastDose > MaxDoseIntervalHours)
            {
                Fail(AntifungalFailureReason.MissedDoseWindow);
                return false;
            }

            DosesAdministered++;
            _hoursSinceLastDose = 0f;
            return true;
        }

        /// <summary>
        /// Advances the bite clock and validates every requirement of an active antifungal course.
        /// </summary>
        public void Step(double gameSeconds, AntifungalMonitorContext context, Illnesses illnesses = null)
        {
            if (!IsInfected || gameSeconds <= 0d)
            {
                return;
            }

            var hours = (float)(gameSeconds / 3600d);
            ElapsedSinceBiteHours += hours;

            if (CourseState != AntifungalCourseState.Active)
            {
                return;
            }

            var violation = CheckInstantRequirements(context, bindBuilding: false);
            if (violation != AntifungalFailureReason.None)
            {
                Fail(violation);
                return;
            }

            // Advance the active course in sub-steps bounded to one hour so 24-hour day boundaries
            // and 30-hour dose deadlines are credited accurately even during fast-forwarded sleep.
            var remaining = hours;
            while (remaining > 0f && CourseState == AntifungalCourseState.Active)
            {
                var step = math.min(remaining, 0.5f);
                remaining -= step;

                CourseElapsedHours += step;
                _hoursSinceLastDose += step;

                if (context.IsAsleep)
                {
                    _sleepHoursInCurrentDay += step;
                }

                if (DosesAdministered < AntifungalEconomy.DosesPerCure
                    && _hoursSinceLastDose > MaxDoseIntervalHours)
                {
                    Fail(AntifungalFailureReason.MissedDoseWindow);
                    return;
                }

                var targetBoundaryHours = (_completedTreatmentDays + 1) * 24f;
                if (CourseElapsedHours >= targetBoundaryHours - 1e-4f)
                {
                    if (_sleepHoursInCurrentDay + 1e-3f < MinSleepHoursPerDay)
                    {
                        Fail(AntifungalFailureReason.InsufficientSleep);
                        return;
                    }

                    _completedTreatmentDays++;
                    _sleepHoursInCurrentDay = 0f;
                }

                if (_completedTreatmentDays >= 3 && CourseElapsedHours >= CourseDurationHours - 1e-4f)
                {
                    if (DosesAdministered < AntifungalEconomy.DosesPerCure)
                    {
                        Fail(AntifungalFailureReason.MissedDoseWindow);
                        return;
                    }

                    CourseState = AntifungalCourseState.Succeeded;
                    IsInfected = false;
                    WasCuredOnce = true;
                    illnesses?.Cure(IllnessKind.FungalInfection);
                    return;
                }
            }
        }

        private AntifungalFailureReason CheckInstantRequirements(AntifungalMonitorContext context, bool bindBuilding)
        {
            if (context.IsSprinting || context.IsFighting || context.IsChopping)
            {
                return AntifungalFailureReason.ExcessExertion;
            }

            if (!context.IsIndoors || (!bindBuilding && context.BuildingId != _boundBuildingId))
            {
                return AntifungalFailureReason.LeftShelter;
            }

            if (context.HydrationPercent <= MinHydrationPercent)
            {
                return AntifungalFailureReason.HydrationTooLow;
            }

            if (context.Calories < MinCalories)
            {
                return AntifungalFailureReason.CaloriesTooLow;
            }

            if (context.CoreCelsius < MinCoreCelsius || context.CoreCelsius > MaxCoreCelsius)
            {
                return AntifungalFailureReason.CoreTemperatureOutOfRange;
            }

            return AntifungalFailureReason.None;
        }

        private void Fail(AntifungalFailureReason reason)
        {
            CourseState = AntifungalCourseState.Failed;
            FailureReason = reason;
        }
    }
}
