using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Discrete world-decay milestones fired by <see cref="WorldDecayCalendar"/> across a run.
    /// Docs/05-world-and-map.md, 5.5 and docs/10-roadmap.md, M4 exit criterion 5.
    /// </summary>
    public enum WorldDecayEventKind
    {
        /// <summary>Day 3: First sustained downpour floods The Narrows underpass for 48 hours.</summary>
        UnderpassFloodStarted,

        /// <summary>Day 5: The 48-hour flood in The Narrows underpass drains and reopens the highway.</summary>
        UnderpassFloodReceded,

        /// <summary>Day 6-8 (default 7): Regional electrical grid fails permanently.</summary>
        GridFailed,

        /// <summary>Day 10: Municipal water mains lose pressure; taps stop working.</summary>
        WaterMainsFailed,

        /// <summary>Day 12: Siphoned vehicle fuel degrades, raising generator burn rates by 35%.</summary>
        VehicleFuelDegraded,

        /// <summary>Day 15: Five-day autumn-to-winter transition begins (sleet, snow blend 0..0.45).</summary>
        SeasonTransitionStarted,

        /// <summary>Day 20: Hard switch to winter season, _SnowAmount = 1, rain barrels freeze, winter dressing active.</summary>
        WinterArrived,

        /// <summary>Day 24: Hallow Reservoir freezes solid and the first guaranteed blizzard hits.</summary>
        LakeFrozenAndFirstBlizzard,

        /// <summary>Day 28: Horde meta-simulation begins winter consolidation into town and highway sinks.</summary>
        HordeConsolidationStarted,

        /// <summary>Day 30: Deep winter sets in; foraging drops to zero and nights plunge to -20 degC.</summary>
        DeepWinterStarted,
    }

    /// <summary>
    /// Immutable record of a fired decay calendar milestone for soak auditing and save state.
    /// </summary>
    public readonly struct WorldDecayEventRecord
    {
        /// <summary>Which calendar event occurred.</summary>
        public WorldDecayEventKind Kind { get; }

        /// <summary>1-based calendar day on which the event fired.</summary>
        public int Day { get; }

        /// <summary>Hour of the day (0..24) at which the transition was observed.</summary>
        public float HourOfDay { get; }

        /// <summary>Creates an event record.</summary>
        public WorldDecayEventRecord(WorldDecayEventKind kind, int day, float hourOfDay)
        {
            Kind = kind;
            Day = day;
            HourOfDay = hourOfDay;
        }
    }

    /// <summary>
    /// The authoritative fixed world-decay and seasonal calendar of docs/05-world-and-map.md, 5.5,
    /// docs/07-art-direction.md, 7.4, and docs/10-roadmap.md, M4 exit criteria 5 and 6.
    /// <para>
    /// Pillar 3 requires a world that degrades on a fixed schedule identical across runs so the
    /// player can learn it and plan days ahead: stockpile water before day 10, move refrigerated
    /// food before day 6-8, cache meat outdoors from day 20, and cross the northern reservoir on
    /// foot from day 24.
    /// </para>
    /// </summary>
    public sealed class WorldDecayCalendar
    {
        /// <summary>Global shader property driving world-space snow accumulation (docs/07, 7.4).</summary>
        public const string SnowAmountShaderProperty = "_SnowAmount";

        /// <summary>Day 1: Run start, grid on, water mains active.</summary>
        public const int StartDay = 1;

        /// <summary>Day 3: First sustained downpour floods The Narrows underpass.</summary>
        public const int UnderpassFloodStartDay = 3;

        /// <summary>Exact duration of The Narrows underpass flood, in game hours (days 3 and 4).</summary>
        public const float UnderpassFloodDurationHours = 48f;

        /// <summary>Day 5: First day on which The Narrows underpass is passable again.</summary>
        public const int UnderpassFloodClearDay = 5;

        /// <summary>Earliest day inside the documented day 6-8 grid failure window.</summary>
        public const int MinGridFailureDay = 6;

        /// <summary>Default authoritative day for grid failure inside the day 6-8 window.</summary>
        public const int DefaultGridFailureDay = 7;

        /// <summary>Latest day inside the documented day 6-8 grid failure window.</summary>
        public const int MaxGridFailureDay = 8;

        /// <summary>Day 10: Municipal water mains fail.</summary>
        public const int WaterMainsFailureDay = 10;

        /// <summary>Day 12: Vehicle fuel degrades.</summary>
        public const int VehicleFuelDegradationDay = 12;

        /// <summary>Generator fuel consumption multiplier once fuel degrades on day 12.</summary>
        public const float DegradedGeneratorFuelMultiplier = 1.35f;

        /// <summary>Day 15: Five-day autumn-to-winter transition begins.</summary>
        public const int TransitionStartDay = 15;

        /// <summary>Day 19: Final day of the autumn-to-winter transition.</summary>
        public const int TransitionEndDay = 19;

        /// <summary>
        /// Maximum global <c>_SnowAmount</c> reached during days 15-19 ("first snow that does not
        /// settle", docs/03, 3.8) before the day 20 hard switch to full winter snowpack (1.0).
        /// </summary>
        public const float MaxTransitionSnowBlend = 0.08f;

        /// <summary>Day 20: Winter arrives; hard switch to winter weather table and winter dressing.</summary>
        public const int WinterArrivalDay = 20;

        /// <summary>Hard cap on shared winter dressing meshes (docs/07, 7.4 and M4 exit criterion 6).</summary>
        public const int MaxWinterDressingMeshBudget = 25;

        /// <summary>Day 24: Hallow Reservoir freezes solid and the first guaranteed blizzard arrives.</summary>
        public const int LakeFreezeAndBlizzardDay = 24;

        /// <summary>Duration of the guaranteed first blizzard front on day 24, in game hours.</summary>
        public const float GuaranteedFirstBlizzardHours = 8f;

        /// <summary>Day 28: Horde consolidation begins across the valley district graph.</summary>
        public const int ConsolidationStartDay = HordeMetaSimJob.ConsolidationStartDay;

        /// <summary>Day 30: Deep winter threshold (foraging at zero, nights at -20 degC).</summary>
        public const int DeepWinterStartDay = 30;

        private readonly List<WorldDecayEventRecord> _firedEvents = new List<WorldDecayEventRecord>(12);
        private readonly HashSet<WorldDecayEventKind> _firedSet = new HashSet<WorldDecayEventKind>();

        private float _guaranteedBlizzardRemainingHours;
        private bool _guaranteedBlizzardTriggered;

        /// <summary>Raised once whenever a decay milestone triggers for the first time.</summary>
        public event Action<WorldDecayEventRecord> EventFired;

        /// <summary>
        /// Creates a world decay calendar with a configurable grid-failure day clamped to the
        /// documented day 6-8 window (default day 7).
        /// </summary>
        public WorldDecayCalendar(int gridFailureDay = DefaultGridFailureDay)
        {
            if (gridFailureDay < MinGridFailureDay || gridFailureDay > MaxGridFailureDay)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(gridFailureDay),
                    gridFailureDay,
                    "Grid failure day must lie inside the day 6..8 window (docs/05, 5.5).");
            }

            GridFailureDay = gridFailureDay;
            EvaluateAt(StartDay, SimClock.StartHourOfDay, outdoorCelsius: 9f, baseWeather: WeatherState.Overcast);
        }

        /// <summary>Configured day (6..8) on which mains electricity fails.</summary>
        public int GridFailureDay { get; }

        /// <summary>Current 1-based in-game calendar day.</summary>
        public int CurrentDay { get; private set; } = StartDay;

        /// <summary>Current hour of day in [0, 24).</summary>
        public float CurrentHourOfDay { get; private set; } = SimClock.StartHourOfDay;

        /// <summary>Outdoor air temperature most recently supplied to the calendar, in Celsius.</summary>
        public float CurrentOutdoorCelsius { get; private set; } = 9f;

        /// <summary>True while The Narrows highway underpass is flooded (48 game hours across days 3-4).</summary>
        public bool IsUnderpassFlooded { get; private set; }

        /// <summary>Cumulative game hours for which the underpass has been flooded in this run.</summary>
        public float UnderpassFloodedHours { get; private set; }

        /// <summary>True while the regional electrical grid still supplies power (false from <see cref="GridFailureDay"/> onward).</summary>
        public bool IsGridPowered { get; private set; } = true;

        /// <summary>True once mains power has died and unpowered refrigerators begin spoiling food.</summary>
        public bool IsRefrigeratedFoodSpoiling => !IsGridPowered;

        /// <summary>True while municipal water taps still run (false from day 10 onward).</summary>
        public bool IsWaterMainsActive { get; private set; } = true;

        /// <summary>True from day 12 onward, when siphoned vehicle fuel loses potency.</summary>
        public bool IsVehicleFuelDegraded { get; private set; }

        /// <summary>Fuel burn multiplier applied to diesel/petrol generators (1.0 before day 12, 1.35 on day 12+).</summary>
        public float GeneratorFuelConsumptionMultiplier { get; private set; } = 1f;

        /// <summary>True during the five-day season transition window (days 15-19 inclusive).</summary>
        public bool IsTransitionPeriod { get; private set; }

        /// <summary>True from day 20 onward after the hard switch to the winter table and winter dressing.</summary>
        public bool IsWinterSeason { get; private set; }

        /// <summary>Global <c>_SnowAmount</c> shader value in [0, 1]: 0 on days 1-14, 0..0.45 on days 15-19, 1 on day 20+.</summary>
        public float SnowAmount { get; private set; }

        /// <summary>Alias for <see cref="SnowAmount"/> during and after the seasonal snow blend.</summary>
        public float SnowBlend => SnowAmount;

        /// <summary>Cross-fade factor (0 = autumn LUT/fog/sun, 1 = winter LUT/fog/sun) per docs/07, 7.4.</summary>
        public float SeasonAtmosphereBlend { get; private set; }

        /// <summary>True from day 20 onward, when outdoor rain barrels freeze shut and stop collecting water.</summary>
        public bool AreRainBarrelsFrozen => IsWinterSeason;

        /// <summary>True while rain barrels can collect and dispense liquid water (days 1-19).</summary>
        public bool AreRainBarrelsOperational => !IsWinterSeason;

        /// <summary>True in winter whenever outdoor air temperature is below 0 degC, enabling outdoor food caching.</summary>
        public bool IsOutdoorFoodFreezingActive => IsWinterSeason && CurrentOutdoorCelsius < 0f;

        /// <summary>True from day 20 onward when shared winter prop swaps are enabled across chunks.</summary>
        public bool IsWinterDressingActive => IsWinterSeason;

        /// <summary>Number of shared winter meshes active right now (0 before day 20, &lt;= 25 on day 20+).</summary>
        public int ActiveWinterMeshCount =>
            IsWinterDressingActive ? ValleyBuildingsCatalog.WinterDressingManifest.Count : 0;

        /// <summary>True from day 24 onward, opening the direct northern foot crossing over Hallow Reservoir.</summary>
        public bool IsLakeFrozen { get; private set; }

        /// <summary>True once the day 24 guaranteed first blizzard has been triggered.</summary>
        public bool HasFirstBlizzardTriggered => _guaranteedBlizzardTriggered;

        /// <summary>True while a forced day-24 blizzard front override is actively blowing.</summary>
        public bool IsGuaranteedBlizzardOverrideActive => _guaranteedBlizzardRemainingHours > 0f;

        /// <summary>Effective weather state after applying day 3 downpour or day 24 guaranteed first blizzard overrides.</summary>
        public WeatherState EffectiveWeather { get; private set; } = WeatherState.Overcast;

        /// <summary>True from day 28 onward, when scattered zombie populations consolidate toward town and highway sinks.</summary>
        public bool IsConsolidationActive { get; private set; }

        /// <summary>True from day 30 onward (deep winter: zero foraging yield).</summary>
        public bool IsDeepWinter { get; private set; }

        /// <summary>Foraging yield multiplier: 1.0 in autumn, 0.35 in early winter, 0.0 in deep winter (day 30+).</summary>
        public float ForagingYieldMultiplier =>
            IsDeepWinter ? 0f : IsWinterSeason ? 0.35f : 1f;

        /// <summary>Chronological audit log of every decay milestone fired so far.</summary>
        public IReadOnlyList<WorldDecayEventRecord> FiredEvents => _firedEvents;

        /// <summary>True if outdoor food caching freezes meat/perishables at the given temperature on the current day.</summary>
        public bool CanFreezeFoodOutdoors(float outdoorCelsius) => IsWinterSeason && outdoorCelsius < 0f;

        /// <summary>
        /// Advances the calendar by one simulation step (typically one 60-second world tick from
        /// <see cref="SimClock"/>), tracking exact flooded hours, guaranteed day-24 blizzard duration,
        /// and firing milestone events strictly once on their authoritative day.
        /// </summary>
        public void Step(
            double gameSeconds,
            int day,
            float hourOfDay,
            float outdoorCelsius,
            WeatherState baseWeather)
        {
            var clampedDay = day < StartDay ? StartDay : day;
            var clampedHour = math.clamp(hourOfDay, 0f, 23.999f);
            var deltaHours = gameSeconds > 0d ? (float)(gameSeconds / 3600d) : 0f;

            if (clampedDay >= UnderpassFloodStartDay && clampedDay < UnderpassFloodClearDay && deltaHours > 0f)
            {
                UnderpassFloodedHours = math.min(UnderpassFloodDurationHours, UnderpassFloodedHours + deltaHours);
            }

            if (_guaranteedBlizzardRemainingHours > 0f && deltaHours > 0f)
            {
                _guaranteedBlizzardRemainingHours = math.max(0f, _guaranteedBlizzardRemainingHours - deltaHours);
            }

            EvaluateAt(clampedDay, clampedHour, outdoorCelsius, baseWeather);
        }

        /// <summary>
        /// Convenience overload reading day and hour directly from <see cref="SimClock"/> and
        /// weather/temperature from <see cref="WeatherSystem"/>.
        /// </summary>
        public void Step(double gameSeconds, SimClock clock, WeatherSystem weather)
        {
            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            var hour = clock.HourOfDay + clock.MinuteOfHour / 60f;
            var baseWeather = weather != null ? weather.Current : WeatherState.ClearCool;
            var ambient = weather != null ? weather.AmbientCelsius : (clock.Day >= WinterArrivalDay ? -8f : 8f);

            Step(gameSeconds, clock.Day, hour, ambient, baseWeather);
        }

        /// <summary>
        /// Evaluates all calendar flags deterministically at <paramref name="day"/> and
        /// <paramref name="hourOfDay"/>.
        /// </summary>
        public void EvaluateAt(
            int day,
            float hourOfDay = 12f,
            float outdoorCelsius = -5f,
            WeatherState baseWeather = WeatherState.ClearCool)
        {
            var d = day < StartDay ? StartDay : day;
            var h = math.clamp(hourOfDay, 0f, 23.999f);

            CurrentDay = d;
            CurrentHourOfDay = h;
            CurrentOutdoorCelsius = outdoorCelsius;

            // Day 3-4: 48 game hours of flooded Narrows underpass (00:00 Day 3 through 24:00 Day 4).
            IsUnderpassFlooded = d >= UnderpassFloodStartDay && d < UnderpassFloodClearDay;
            if (d >= UnderpassFloodStartDay)
            {
                RecordEventIfNew(WorldDecayEventKind.UnderpassFloodStarted, UnderpassFloodStartDay, h, d);
            }

            if (d >= UnderpassFloodClearDay)
            {
                UnderpassFloodedHours = UnderpassFloodDurationHours;
                RecordEventIfNew(WorldDecayEventKind.UnderpassFloodReceded, UnderpassFloodClearDay, h, d);
            }

            // Day 6-8 (configured GridFailureDay): Electric grid fails.
            IsGridPowered = d < GridFailureDay;
            if (!IsGridPowered)
            {
                RecordEventIfNew(WorldDecayEventKind.GridFailed, GridFailureDay, h, d);
            }

            // Day 10: Water mains fail.
            IsWaterMainsActive = d < WaterMainsFailureDay;
            if (!IsWaterMainsActive)
            {
                RecordEventIfNew(WorldDecayEventKind.WaterMainsFailed, WaterMainsFailureDay, h, d);
            }

            // Day 12: Siphoned vehicle fuel degrades.
            IsVehicleFuelDegraded = d >= VehicleFuelDegradationDay;
            GeneratorFuelConsumptionMultiplier = IsVehicleFuelDegraded
                ? DegradedGeneratorFuelMultiplier
                : 1f;
            if (IsVehicleFuelDegraded)
            {
                RecordEventIfNew(WorldDecayEventKind.VehicleFuelDegraded, VehicleFuelDegradationDay, h, d);
            }

            // Days 15-19: Five-day season transition; Day 20+: Winter arrives.
            IsTransitionPeriod = d >= TransitionStartDay && d <= TransitionEndDay;
            IsWinterSeason = d >= WinterArrivalDay;

            if (d >= TransitionStartDay)
            {
                RecordEventIfNew(WorldDecayEventKind.SeasonTransitionStarted, TransitionStartDay, h, d);
            }

            if (IsWinterSeason)
            {
                SnowAmount = 1f;
                SeasonAtmosphereBlend = 1f;
                RecordEventIfNew(WorldDecayEventKind.WinterArrived, WinterArrivalDay, h, d);
            }
            else if (IsTransitionPeriod)
            {
                // Smooth 5-day ramp across days 15..19 (120 game hours) from >0 to 0.45.
                var transitionHours = (d - TransitionStartDay) * 24f + h;
                var progress = math.clamp((transitionHours + 1f) / 121f, 0f, 1f);
                SnowAmount = progress * MaxTransitionSnowBlend;
                SeasonAtmosphereBlend = progress;
            }
            else
            {
                SnowAmount = 0f;
                SeasonAtmosphereBlend = 0f;
            }

            // Day 24: Lake freezes and first blizzard is guaranteed if not already active.
            IsLakeFrozen = d >= LakeFreezeAndBlizzardDay;
            if (IsLakeFrozen)
            {
                if (!_guaranteedBlizzardTriggered)
                {
                    _guaranteedBlizzardTriggered = true;
                    if (baseWeather != WeatherState.Blizzard && d == LakeFreezeAndBlizzardDay)
                    {
                        _guaranteedBlizzardRemainingHours = GuaranteedFirstBlizzardHours;
                    }
                }

                RecordEventIfNew(WorldDecayEventKind.LakeFrozenAndFirstBlizzard, LakeFreezeAndBlizzardDay, h, d);
            }

            if (d == UnderpassFloodStartDay && h < 12f && baseWeather != WeatherState.Downpour)
            {
                // First sustained downpour on day 3 morning drives the underpass flood.
                EffectiveWeather = WeatherState.Downpour;
            }
            else if (d == LakeFreezeAndBlizzardDay
                && (baseWeather == WeatherState.Blizzard || _guaranteedBlizzardRemainingHours > 0f))
            {
                EffectiveWeather = WeatherState.Blizzard;
            }
            else
            {
                EffectiveWeather = baseWeather;
            }

            if (EffectiveWeather == WeatherState.Blizzard)
            {
                // Adjust effective outdoor temperature if base weather was milder than a blizzard.
                var blizzardDef = WeatherTable.For(WeatherState.Blizzard);
                var warmth = WeatherSystem.DayWarmth(h);
                var blizzardTemp = blizzardDef.NightCelsius + (blizzardDef.DayCelsius - blizzardDef.NightCelsius) * warmth;
                if (CurrentOutdoorCelsius > blizzardTemp)
                {
                    CurrentOutdoorCelsius = blizzardTemp;
                }
            }

            // Day 28: Horde consolidation begins.
            IsConsolidationActive = d >= ConsolidationStartDay;
            if (IsConsolidationActive)
            {
                RecordEventIfNew(WorldDecayEventKind.HordeConsolidationStarted, ConsolidationStartDay, h, d);
            }

            // Day 30+: Deep winter.
            IsDeepWinter = d >= DeepWinterStartDay;
            if (IsDeepWinter)
            {
                RecordEventIfNew(WorldDecayEventKind.DeepWinterStarted, DeepWinterStartDay, h, d);
            }
        }

        private void RecordEventIfNew(WorldDecayEventKind kind, int canonicalDay, float hourOfDay, int observedDay)
        {
            if (!_firedSet.Add(kind))
            {
                return;
            }

            var eventDay = observedDay == canonicalDay ? observedDay : canonicalDay;
            var record = new WorldDecayEventRecord(kind, eventDay, hourOfDay);
            _firedEvents.Add(record);
            EventFired?.Invoke(record);
        }
    }
}
