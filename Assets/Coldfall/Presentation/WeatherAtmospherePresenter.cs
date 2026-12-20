using Coldfall.Sim;
using Coldfall.World;
using UnityEngine;

namespace Coldfall.Presentation
{
    /// <summary>
    /// Presentation bridge driving atmospheric fog, directional sun mood, and the global
    /// <c>_SnowAmount</c> and <c>_Wetness</c> shader properties from <see cref="WeatherHost"/>
    /// (docs/07-art-direction.md, 7.4 and 7.6).
    /// <para>
    /// Never modifies simulation state: reads <see cref="WeatherHost.Current"/> per frame and
    /// smooths the visual atmosphere so front transitions and the day-20 season switch read as
    /// physical weather rather than hard pops.
    /// </para>
    /// </summary>
    public sealed class WeatherAtmospherePresenter : MonoBehaviour
    {
        private static readonly int SnowAmountId = Shader.PropertyToID("_SnowAmount");
        private static readonly int WetnessId = Shader.PropertyToID("_Wetness");

        [SerializeField] private Light sunLight;
        [SerializeField] private float blendSpeed = 1.5f;

        private float _currentSnow;
        private float _currentWetness;
        private float _currentFogDensity = 0.010f;
        private Color _currentFogColour = new Color(0.549f, 0.573f, 0.596f);

        private void Awake()
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            ApplyNow();
        }

        private void Update()
        {
            var weather = WeatherHost.Current;
            if (weather == null)
            {
                return;
            }

            var state = weather.Current;
            var def = WeatherTable.For(state);

            // Five-day transition (days 15-19) ramps snow gradually before the day 20 winter switch.
            var targetSnow = weather.IsWinter
                ? 1f
                : weather.Day >= WeatherTable.TransitionStartDay
                    ? Mathf.Clamp01((weather.Day - WeatherTable.TransitionStartDay + 1) / 6f) * 0.35f
                    : 0f;

            if (def.Precipitation == PrecipitationKind.DrySnow || def.Precipitation == PrecipitationKind.WetSnow)
            {
                targetSnow = Mathf.Max(targetSnow, 0.45f + def.PrecipitationIntensity * 0.55f);
            }

            var targetWetness = def.Precipitation == PrecipitationKind.Rain || def.Precipitation == PrecipitationKind.WetSnow
                ? Mathf.Clamp01(0.25f + def.PrecipitationIntensity * 0.75f)
                : def.Precipitation == PrecipitationKind.Fog ? 0.25f : 0f;

            var targetFogDensity = ColdfallPalette.FogDensityFor(state);
            var fogRgb = ColdfallPalette.FogColourFor(state, weather.IsWinter);
            var targetFogColour = new Color(fogRgb.x, fogRgb.y, fogRgb.z, 1f);

            var t = Mathf.Clamp01(Time.deltaTime * blendSpeed);
            _currentSnow = Mathf.MoveTowards(_currentSnow, targetSnow, t * 0.25f);
            _currentWetness = Mathf.MoveTowards(_currentWetness, targetWetness, t * 0.35f);
            _currentFogDensity = Mathf.Lerp(_currentFogDensity, targetFogDensity, t);
            _currentFogColour = Color.Lerp(_currentFogColour, targetFogColour, t);

            PushToEngine(weather.IsWinter);
        }

        private void ApplyNow()
        {
            var weather = WeatherHost.Current;
            var state = weather != null ? weather.Current : WeatherState.Overcast;
            var winter = weather != null && weather.IsWinter;

            _currentSnow = winter ? 1f : 0f;
            _currentWetness = 0.15f;
            _currentFogDensity = ColdfallPalette.FogDensityFor(state);
            var rgb = ColdfallPalette.FogColourFor(state, winter);
            _currentFogColour = new Color(rgb.x, rgb.y, rgb.z, 1f);

            PushToEngine(winter);
        }

        private void PushToEngine(bool isWinter)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = _currentFogDensity;
            RenderSettings.fogColor = _currentFogColour;

            if (Camera.main != null)
            {
                Camera.main.clearFlags = CameraClearFlags.SolidColor;
                Camera.main.backgroundColor = _currentFogColour;
            }

            // Docs/07, 7.5: never pitch black; cool ambient floor keeps silhouettes readable.
            var ambientFloor = isWinter ? ColdfallPalette.WinterDeepShadow : ColdfallPalette.AutumnDeepShadow;
            RenderSettings.ambientLight = Color.Lerp(
                new Color(ambientFloor.x, ambientFloor.y, ambientFloor.z),
                _currentFogColour,
                0.42f);

            if (sunLight != null)
            {
                sunLight.color = isWinter
                    ? new Color(0.84f, 0.88f, 0.94f)
                    : new Color(0.86f, 0.87f, 0.89f);
                sunLight.transform.rotation = Quaternion.Euler(isWinter ? 24f : 38f, 150f, 0f);
            }

            Shader.SetGlobalFloat(SnowAmountId, _currentSnow);
            Shader.SetGlobalFloat(WetnessId, _currentWetness);
        }
    }
}
