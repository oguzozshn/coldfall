using System;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The thirteen seasonal footstep surface materials of docs/08-audio-and-ui.md, 8.3.
    /// <para>
    /// Both the player and live zombies resolve footsteps through this table. Standing water and
    /// dry leaves are deliberately loud hazards that teach route selection by ear.
    /// </para>
    /// </summary>
    public enum SurfaceMaterialKind
    {
        /// <summary>Crisp autumn leaf litter. Very loud crunch; rewards routing around it.</summary>
        DryLeaves = 0,

        /// <summary>Rain-soaked leaf mat. Softer than dry litter, slick underfoot.</summary>
        WetLeaves = 1,

        /// <summary>Soft saturated earth. Freezes solid on a ColdSnap or in winter.</summary>
        Mud = 2,

        /// <summary>Puddles, flooded ruts, shallow creek margins. Loud slosh; freezes to ice after day 24.</summary>
        StandingWater = 3,

        /// <summary>Loose road shoulder, rail ballast, quarry aggregate.</summary>
        Gravel = 4,

        /// <summary>Paved valley road and car parks. The neutral baseline surface (1.0x).</summary>
        Asphalt = 5,

        /// <summary>Interior timber boards and stair treads. Carries creaks upstairs and downstairs.</summary>
        Floorboards = 6,

        /// <summary>Bathroom, kitchen, pharmacy, and clinic hard ceramic/linoleum flooring.</summary>
        Tile = 7,

        /// <summary>Interior rugs and carpeted bedrooms. Quietest route inside a house.</summary>
        Carpet = 8,

        /// <summary>Industrial catwalks, shed roofs, quarry chutes, dam walkways. Loud metallic ring.</summary>
        CorrugatedSteel = 9,

        /// <summary>Newly fallen powder snow. Muffles high frequencies and dampens footstep carry.</summary>
        FreshSnow = 10,

        /// <summary>Trampled or wind-crusted winter snowpack. Firmer squeak-crunch than powder.</summary>
        PackedSnow = 11,

        /// <summary>Frozen lake, glazed puddles, and frozen mud ruts. Brittle high-frequency snap.</summary>
        Ice = 12,
    }

    /// <summary>
    /// Acoustic and stealth profile for one <see cref="SurfaceMaterialKind"/>.
    /// </summary>
    public readonly struct SurfaceFootstepProfile
    {
        /// <summary>Which surface this row describes.</summary>
        public SurfaceMaterialKind Surface { get; }

        /// <summary>Short lowercase display name.</summary>
        public string DisplayName { get; }

        /// <summary>Diegetic sound phrase used by accessibility subtitles (docs/08, 8.7).</summary>
        public string DiegeticDescriptor { get; }

        /// <summary>
        /// Multiplier applied to base stance footstep radius (<see cref="NoiseRadius.CrouchWalk"/>,
        /// <see cref="NoiseRadius.Walk"/>, <see cref="NoiseRadius.Run"/>, <see cref="NoiseRadius.Sprint"/>).
        /// </summary>
        public float NoiseRadiusMultiplier { get; }

        /// <summary>Relative audible gain trim in decibels compared to dry asphalt.</summary>
        public float GainOffsetDb { get; }

        /// <summary>Primary spectral centre in Hz for procedural synthesis and EQ shaping.</summary>
        public float DominantFrequencyHz { get; }

        /// <summary>Transient brightness / high-frequency energy, 0 (dull thud) to 1 (crisp crackle).</summary>
        public float HighFrequencySharpness { get; }

        /// <summary>Per-step pitch variation fraction preventing repetitive machine-gunning.</summary>
        public float PitchVariance { get; }

        /// <summary>True for interior architectural surfaces sheltered from snowfall remapping.</summary>
        public bool IsIndoorArchitectural { get; }

        /// <summary>True when the surface carries at least 50% further than baseline asphalt.</summary>
        public bool IsLoudRouteHazard => NoiseRadiusMultiplier >= 1.50f;

        /// <summary>Creates an authored surface profile row.</summary>
        public SurfaceFootstepProfile(
            SurfaceMaterialKind surface,
            string displayName,
            string diegeticDescriptor,
            float noiseRadiusMultiplier,
            float gainOffsetDb,
            float dominantFrequencyHz,
            float highFrequencySharpness,
            float pitchVariance,
            bool isIndoorArchitectural)
        {
            Surface = surface;
            DisplayName = displayName ?? string.Empty;
            DiegeticDescriptor = diegeticDescriptor ?? string.Empty;
            NoiseRadiusMultiplier = noiseRadiusMultiplier;
            GainOffsetDb = gainOffsetDb;
            DominantFrequencyHz = dominantFrequencyHz;
            HighFrequencySharpness = highFrequencySharpness;
            PitchVariance = pitchVariance;
            IsIndoorArchitectural = isIndoorArchitectural;
        }
    }

    /// <summary>
    /// Lookup table, noise-radius scaling, and seasonal autumn-to-winter surface remapping for all
    /// thirteen surfaces of docs/08-audio-and-ui.md, 8.3.
    /// </summary>
    public static class SurfaceFootstepTable
    {
        /// <summary>Total number of authored seasonal surface materials.</summary>
        public const int SurfaceCount = 13;

        /// <summary>
        /// Day on which open water, flooded ruts, and the lake freeze solid (docs/10, M4 exit criterion 5).
        /// </summary>
        public const int WaterFreezeDay = 24;

        /// <summary>Ambient temperature below which standing water freezes even before day 24.</summary>
        public const float WaterHardFreezeCelsius = -8f;

        /// <summary>Ambient temperature at or below which mud freezes into hard crusted ice.</summary>
        public const float MudFreezeCelsius = -1.5f;

        private static readonly SurfaceFootstepProfile[] Profiles =
        {
            //                                                                                   noiseMult   dB     domHz  sharp  pitch  indoor
            new SurfaceFootstepProfile(SurfaceMaterialKind.DryLeaves,       "dry leaves",       "crunching dry leaves",     1.65f,  4.0f, 3250f, 0.92f, 0.11f, false),
            new SurfaceFootstepProfile(SurfaceMaterialKind.WetLeaves,       "wet leaves",       "Damp leaf scuff",          0.88f, -1.2f, 1350f, 0.38f, 0.08f, false),
            new SurfaceFootstepProfile(SurfaceMaterialKind.Mud,             "mud",              "squelching mud",           1.18f,  1.2f,  620f, 0.28f, 0.09f, false),
            new SurfaceFootstepProfile(SurfaceMaterialKind.StandingWater,   "standing water",   "sloshing water",           1.75f,  4.8f,  880f, 0.74f, 0.12f, false),
            new SurfaceFootstepProfile(SurfaceMaterialKind.Gravel,          "gravel",           "grinding gravel",          1.32f,  2.4f, 2150f, 0.80f, 0.10f, false),
            new SurfaceFootstepProfile(SurfaceMaterialKind.Asphalt,         "asphalt",          "hard road footsteps",      1.00f,  0.0f, 1450f, 0.52f, 0.05f, false),
            new SurfaceFootstepProfile(SurfaceMaterialKind.Floorboards,     "floorboards",      "creaking floorboards",     1.16f,  1.4f,  340f, 0.48f, 0.07f, true),
            new SurfaceFootstepProfile(SurfaceMaterialKind.Tile,            "tile",             "sharp tile footsteps",     1.08f,  0.8f, 2400f, 0.72f, 0.04f, true),
            new SurfaceFootstepProfile(SurfaceMaterialKind.Carpet,          "carpet",           "muffled carpet footsteps", 0.55f, -5.2f,  260f, 0.14f, 0.05f, true),
            new SurfaceFootstepProfile(SurfaceMaterialKind.CorrugatedSteel, "corrugated steel", "metallic sheet footsteps", 1.58f,  3.8f, 1180f, 0.86f, 0.06f, true),
            new SurfaceFootstepProfile(SurfaceMaterialKind.FreshSnow,       "fresh snow",       "soft snow footsteps",      0.72f, -2.8f,  980f, 0.30f, 0.08f, false),
            new SurfaceFootstepProfile(SurfaceMaterialKind.PackedSnow,      "packed snow",      "crisp packed snow",        1.12f,  0.9f, 1850f, 0.64f, 0.07f, false),
            new SurfaceFootstepProfile(SurfaceMaterialKind.Ice,             "ice",              "brittle ice footsteps",    1.28f,  2.1f, 3850f, 0.88f, 0.06f, false),
        };

        /// <summary>Every surface kind in table order.</summary>
        public static readonly SurfaceMaterialKind[] All =
        {
            SurfaceMaterialKind.DryLeaves,
            SurfaceMaterialKind.WetLeaves,
            SurfaceMaterialKind.Mud,
            SurfaceMaterialKind.StandingWater,
            SurfaceMaterialKind.Gravel,
            SurfaceMaterialKind.Asphalt,
            SurfaceMaterialKind.Floorboards,
            SurfaceMaterialKind.Tile,
            SurfaceMaterialKind.Carpet,
            SurfaceMaterialKind.CorrugatedSteel,
            SurfaceMaterialKind.FreshSnow,
            SurfaceMaterialKind.PackedSnow,
            SurfaceMaterialKind.Ice,
        };

        /// <summary>Returns the authored acoustic and noise profile for <paramref name="surface"/>.</summary>
        public static SurfaceFootstepProfile For(SurfaceMaterialKind surface)
        {
            var index = (int)surface;
            if (index < 0 || index >= Profiles.Length)
            {
                return Profiles[(int)SurfaceMaterialKind.Asphalt];
            }

            return Profiles[index];
        }

        /// <summary>
        /// Computes the effective noise radius emitted into <see cref="NoiseBuffer"/> for a single
        /// footstep on <paramref name="surface"/>.
        /// <para>
        /// Notice that walking (<see cref="NoiseRadius.Walk"/> = 8 m) through
        /// <see cref="SurfaceMaterialKind.StandingWater"/> (1.75x) produces 14 m, matching
        /// <see cref="NoiseRadius.Wading"/> verbatim.
        /// </para>
        /// </summary>
        public static float EffectiveNoiseRadius(
            float baseStanceRadiusMetres,
            SurfaceMaterialKind surface,
            float totalClothingBulk = 0f)
        {
            if (baseStanceRadiusMetres <= 0f)
            {
                return 0f;
            }

            var profile = For(surface);
            var bulkFactor = 1f + math.clamp(totalClothingBulk, 0f, 1.5f) * 0.08f;
            return baseStanceRadiusMetres * profile.NoiseRadiusMultiplier * bulkFactor;
        }

        /// <summary>
        /// Remaps an authored outdoor ground material across the valley's 40-day seasonal decay
        /// calendar (docs/03, 3.8; docs/05, 5.5; docs/08, 8.3).
        /// <para>
        /// Examples:
        /// <list type="bullet">
        /// <item>Autumn rain turns <see cref="SurfaceMaterialKind.DryLeaves"/> into <see cref="SurfaceMaterialKind.WetLeaves"/>.</item>
        /// <item>A <see cref="WeatherState.ColdSnap"/> or sub-freezing winter freezes <see cref="SurfaceMaterialKind.Mud"/> solid to <see cref="SurfaceMaterialKind.Ice"/>.</item>
        /// <item>Winter arrival (day 20+) buries <see cref="SurfaceMaterialKind.DryLeaves"/> and <see cref="SurfaceMaterialKind.WetLeaves"/> under <see cref="SurfaceMaterialKind.FreshSnow"/> or <see cref="SurfaceMaterialKind.PackedSnow"/>.</item>
        /// <item>From day 24 onward (or deep freeze &lt;= -8 C), <see cref="SurfaceMaterialKind.StandingWater"/> freezes to <see cref="SurfaceMaterialKind.Ice"/>.</item>
        /// </list>
        /// </para>
        /// </summary>
        public static SurfaceMaterialKind RemapForSeason(
            SurfaceMaterialKind authoredSurface,
            int day,
            float ambientCelsius,
            WeatherState weather,
            bool isIndoors = false)
        {
            if (isIndoors || For(authoredSurface).IsIndoorArchitectural)
            {
                return authoredSurface;
            }

            var weatherDef = WeatherTable.For(weather);
            var isWinterSeason = day >= WeatherTable.FirstWinterDay || weatherDef.IsWinter;
            var activeSnowfall = weatherDef.Precipitation == PrecipitationKind.DrySnow
                                 || weatherDef.Precipitation == PrecipitationKind.WetSnow;
            var heavySnowCover = weather == WeatherState.HeavySnow || weather == WeatherState.Blizzard;

            switch (authoredSurface)
            {
                case SurfaceMaterialKind.StandingWater:
                    if (day >= WaterFreezeDay || ambientCelsius <= WaterHardFreezeCelsius)
                    {
                        return SurfaceMaterialKind.Ice;
                    }

                    return SurfaceMaterialKind.StandingWater;

                case SurfaceMaterialKind.Mud:
                    if (weather == WeatherState.ColdSnap
                        || ambientCelsius <= MudFreezeCelsius
                        || isWinterSeason)
                    {
                        return heavySnowCover ? SurfaceMaterialKind.FreshSnow : SurfaceMaterialKind.Ice;
                    }

                    return SurfaceMaterialKind.Mud;

                case SurfaceMaterialKind.DryLeaves:
                    if (isWinterSeason || activeSnowfall)
                    {
                        return activeSnowfall ? SurfaceMaterialKind.FreshSnow : SurfaceMaterialKind.PackedSnow;
                    }

                    if (weatherDef.Precipitation == PrecipitationKind.Rain && weatherDef.PrecipitationIntensity >= 0.3f)
                    {
                        return SurfaceMaterialKind.WetLeaves;
                    }

                    return SurfaceMaterialKind.DryLeaves;

                case SurfaceMaterialKind.WetLeaves:
                    if (isWinterSeason || activeSnowfall)
                    {
                        return activeSnowfall ? SurfaceMaterialKind.FreshSnow : SurfaceMaterialKind.PackedSnow;
                    }

                    return SurfaceMaterialKind.WetLeaves;

                case SurfaceMaterialKind.Gravel:
                case SurfaceMaterialKind.Asphalt:
                    if (heavySnowCover)
                    {
                        return SurfaceMaterialKind.FreshSnow;
                    }

                    if (isWinterSeason && activeSnowfall)
                    {
                        return SurfaceMaterialKind.FreshSnow;
                    }

                    if (day >= WaterFreezeDay && weather == WeatherState.FreezingFog && ambientCelsius <= -5f)
                    {
                        return SurfaceMaterialKind.Ice;
                    }

                    return authoredSurface;

                case SurfaceMaterialKind.FreshSnow:
                    if (!activeSnowfall && isWinterSeason && weather == WeatherState.ClearCold)
                    {
                        return SurfaceMaterialKind.PackedSnow;
                    }

                    return SurfaceMaterialKind.FreshSnow;

                default:
                    return authoredSurface;
            }
        }
    }
}
