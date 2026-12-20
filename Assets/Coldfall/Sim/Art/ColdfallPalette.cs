using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The authored Autumn and Winter palettes, fog densities, and 20-70% luminance clamping law
    /// of docs/07-art-direction.md, 7.1-7.6.
    /// <para>
    /// Kept in <c>Coldfall.Sim</c> as pure data and <see cref="float3"/> colour math so edit-mode
    /// tests can verify every generated trim sheet, material albedo, and weather fog row against
    /// the visual laws without loading a scene.
    /// </para>
    /// </summary>
    public static class ColdfallPalette
    {
        /// <summary>Minimum permitted albedo luminance (Law 1 of docs/07, 7.1).</summary>
        public const float MinAlbedoLuminance = 0.20f;

        /// <summary>Maximum permitted albedo luminance (Law 1 of docs/07, 7.1).</summary>
        public const float MaxAlbedoLuminance = 0.70f;

        // --- Autumn palette (days 1-19), sRGB 0-1 from docs/07, 7.2 -----------------------
        public static readonly float3 AutumnDeepShadow = Hex(0x16181A);
        public static readonly float3 WetAsphalt = Hex(0x2E3133);
        public static readonly float3 BarkAndMud = Hex(0x3B3228);
        public static readonly float3 DeadGrass = Hex(0x6B5F3C);
        public static readonly float3 OakLeaf = Hex(0x8A6A32);
        public static readonly float3 MapleRust = Hex(0x9A4F2B);
        public static readonly float3 FadedSiding = Hex(0x7D7F74);
        public static readonly float3 AutumnFogAndSky = Hex(0x8C9298);
        public static readonly float3 OvercastHighlight = Hex(0xB9BEC0);

        // --- Winter palette (days 20+), sRGB 0-1 from docs/07, 7.3 ------------------------
        public static readonly float3 WinterDeepShadow = Hex(0x14171C);
        public static readonly float3 ShadowedSnow = Hex(0x3E4A5A);
        public static readonly float3 GreyIce = Hex(0x5E6E78);
        public static readonly float3 SnowMidtone = Hex(0x8C98A6);
        public static readonly float3 SnowHighlight = Hex(0xD7DEE4);
        public static readonly float3 BareBranch = Hex(0x2A2724);
        public static readonly float3 WeatheredSiding = Hex(0x6E7276);
        public static readonly float3 WinterFogAndSky = Hex(0xA8B2BA);

        // --- Shared reserved accents across both seasons ----------------------------------
        /// <summary>#E08A2E: reserved exclusively for fire, lamps, and maintained human shelter.</summary>
        public static readonly float3 WarmHumanAccent = Hex(0xE08A2E);

        /// <summary>#7A2B22: autumn blood and hazard markings.</summary>
        public static readonly float3 AutumnDangerBlood = Hex(0x7A2B22);

        /// <summary>#6E2420: darker winter blood so it reads against snow.</summary>
        public static readonly float3 WinterDangerBlood = Hex(0x6E2420);

        /// <summary>#9FB08A: reserved for fungal spore growth and fairground haze.</summary>
        public static readonly float3 FungalSpore = Hex(0x9FB08A);

        /// <summary>Rec.709 perceptual luminance of an sRGB colour in [0, 1].</summary>
        public static float Luminance(float3 rgb) =>
            0.2126f * rgb.x + 0.7152f * rgb.y + 0.0722f * rgb.z;

        /// <summary>
        /// Clamps an albedo colour strictly inside the 20-70% luminance band of docs/07, 7.1 and
        /// 7.12 Rule 3 while preserving hue.
        /// </summary>
        public static float3 ClampAlbedoLuminance(float3 rgb)
        {
            rgb = math.clamp(rgb, 0.02f, 0.98f);
            var lum = Luminance(rgb);

            if (lum < 1e-4f)
            {
                return new float3(MinAlbedoLuminance);
            }

            if (lum < MinAlbedoLuminance)
            {
                // Lift towards mid-grey if channel scaling alone would clip above 1.
                var scale = MinAlbedoLuminance / lum;
                var scaled = rgb * scale;
                if (math.cmax(scaled) <= 1f)
                {
                    return scaled;
                }

                return math.lerp(rgb, new float3(MinAlbedoLuminance + 0.02f), 0.75f);
            }

            if (lum > MaxAlbedoLuminance)
            {
                return rgb * (MaxAlbedoLuminance / lum);
            }

            return rgb;
        }

        /// <summary>
        /// Exponential fog density for a weather state, verbatim from docs/07-art-direction.md, 7.6.
        /// </summary>
        public static float FogDensityFor(WeatherState state)
        {
            return state switch
            {
                WeatherState.ClearCool => 0.004f,
                WeatherState.ClearCold => 0.004f,
                WeatherState.ColdSnap => 0.006f,
                WeatherState.Overcast => 0.010f,
                WeatherState.OvercastCold => 0.010f,
                WeatherState.Drizzle => 0.016f,
                WeatherState.LightSnow => 0.016f,
                WeatherState.Rain => 0.025f,
                WeatherState.WetSnow => 0.025f,
                WeatherState.Downpour => 0.045f,
                WeatherState.HeavySnow => 0.045f,
                WeatherState.RiverFog => 0.080f,
                WeatherState.FreezingFog => 0.080f,
                WeatherState.Blizzard => 0.140f,
                _ => 0.010f,
            };
        }

        /// <summary>
        /// Fog colour for a weather state and season, following the value shifts of docs/07, 7.6.
        /// </summary>
        public static float3 FogColourFor(WeatherState state, bool isWinter)
        {
            if (state == WeatherState.Blizzard)
            {
                return SnowHighlight;
            }

            var baseFog = isWinter ? WinterFogAndSky : AutumnFogAndSky;
            var shift = state switch
            {
                WeatherState.Overcast => 1.04f,
                WeatherState.OvercastCold => 1.04f,
                WeatherState.Rain => 0.94f,
                WeatherState.WetSnow => 0.94f,
                WeatherState.Downpour => 0.90f,
                WeatherState.HeavySnow => 0.90f,
                WeatherState.RiverFog => 1.10f,
                WeatherState.FreezingFog => 1.10f,
                _ => 1.00f,
            };

            return math.clamp(baseFog * shift, 0.10f, 0.92f);
        }

        private static float3 Hex(int rgb)
        {
            var r = ((rgb >> 16) & 0xFF) / 255f;
            var g = ((rgb >> 8) & 0xFF) / 255f;
            var b = (rgb & 0xFF) / 255f;
            return new float3(r, g, b);
        }
    }
}
