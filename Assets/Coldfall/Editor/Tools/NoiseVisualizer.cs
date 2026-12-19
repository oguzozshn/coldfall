using Coldfall.Agents;
using Coldfall.Sim;
using Coldfall.World;
using UnityEditor;
using UnityEngine;

namespace Coldfall.Editor.Tools
{
    /// <summary>
    /// Draws every active noise event in the scene view as an expanding wavefront with its
    /// weather-modified radius and through-wall attenuation to nearby listeners.
    /// <para>
    /// Listed second in docs/09-technical-architecture.md, 9.11 and required by M2 exit criterion
    /// 1: because there is no aggro flag and every cascade happens through sound, seeing the
    /// spheres and wall cuts in the scene view is how stealth and horror are tuned rather than
    /// guessed.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    public static class NoiseVisualizer
    {
        private const string EnabledKey = "Coldfall.NoiseVisualizer.Enabled";
        private const string MenuPath = "Coldfall/Tools/Noise visualiser";

        static NoiseVisualizer()
        {
            EditorApplication.delayCall += () =>
            {
                Menu.SetChecked(MenuPath, IsEnabled);
                Apply();
            };
        }

        /// <summary>True while the visualiser is drawing in the scene view.</summary>
        public static bool IsEnabled
        {
            get => EditorPrefs.GetBool(EnabledKey, true);
            private set => EditorPrefs.SetBool(EnabledKey, value);
        }

        [MenuItem(MenuPath)]
        private static void Toggle()
        {
            IsEnabled = !IsEnabled;
            Menu.SetChecked(MenuPath, IsEnabled);
            Apply();
            SceneView.RepaintAll();
        }

        private static void Apply()
        {
            SceneView.duringSceneGui -= OnSceneGui;
            if (IsEnabled)
            {
                SceneView.duringSceneGui += OnSceneGui;
            }
        }

        private static void OnSceneGui(SceneView view)
        {
            var world = NoiseWorld.Current;
            var weatherMod = WeatherHost.Current != null
                ? WeatherTable.HearingModifier(WeatherHost.Current.Current)
                : 1f;

            var activeDrawn = 0;

            if (Application.isPlaying && world != null)
            {
                var now = SimClockHost.Current?.ElapsedGameSeconds ?? Time.timeAsDouble;
                var buffer = world.Buffer;

                for (var i = 0; i < buffer.Count; i++)
                {
                    var ev = buffer[i];
                    var age = now - ev.GameTime;
                    if (age < 0d || age > NoiseBuffer.RetentionSeconds)
                    {
                        continue;
                    }

                    activeDrawn++;
                    DrawNoiseEvent(world, ev, (float)age, weatherMod);
                }
            }

            DrawLegend(view, weatherMod, activeDrawn);
        }

        private static void DrawNoiseEvent(NoiseWorld world, NoiseEvent ev, float ageSeconds, float weatherMod)
        {
            var pos = new Vector3(ev.Position.x, ev.Position.y + 0.08f, ev.Position.z);
            var t = Mathf.Clamp01(ageSeconds / (float)NoiseBuffer.RetentionSeconds);
            var baseColour = ColourFor(ev.Type);
            var fade = 1f - t * 0.75f;

            var openAirRadius = NoiseBuffer.EffectiveRadius(ev.Radius, 0, weatherMod, 1f);
            var waveRadius = Mathf.Lerp(0.35f, openAirRadius, Mathf.Sqrt(t));

            // Full weather-adjusted reach on the ground plane.
            Handles.color = new Color(baseColour.r, baseColour.g, baseColour.b, 0.45f * fade);
            Handles.DrawWireDisc(pos, Vector3.up, openAirRadius);

            // Expanding wavefront sphere so the moment an event fired is legible at a glance.
            Handles.color = new Color(baseColour.r, baseColour.g, baseColour.b, 0.80f * fade);
            Handles.DrawWireDisc(pos, Vector3.up, waveRadius);
            Handles.DrawWireArc(pos, Vector3.right, Vector3.forward, 180f, Mathf.Min(waveRadius, 8f));

            Handles.Label(
                pos + Vector3.up * 0.6f,
                $"{ev.Type}  {openAirRadius:F1} m",
                LabelStyle(new Color(baseColour.r, baseColour.g, baseColour.b, fade)));

            // Through-wall attenuation lines to nearby zombie agents.
            var agents = ZombieAgent.Active;
            for (var a = 0; a < agents.Count; a++)
            {
                var agent = agents[a];
                if (agent == null || agent.Brain == null || agent.Brain.IsDead)
                {
                    continue;
                }

                var listenerPos = agent.transform.position + Vector3.up * 1.2f;
                var distance = Vector3.Distance(pos, listenerPos);
                if (distance > openAirRadius * 1.35f)
                {
                    continue;
                }

                var walls = world.WallsBetween(listenerPos, pos);
                var attenuated = NoiseBuffer.EffectiveRadius(
                    ev.Radius, walls, weatherMod, agent.Brain.EffectiveHearingMultiplier);

                var reached = distance <= attenuated;
                Handles.color = reached
                    ? new Color(0.92f, 0.36f, 0.24f, 0.85f * fade)
                    : new Color(0.55f, 0.60f, 0.65f, 0.45f * fade);

                Handles.DrawDottedLine(pos, listenerPos, 3f);

                if (walls > 0)
                {
                    var mid = Vector3.Lerp(pos, listenerPos, 0.5f);
                    Handles.Label(
                        mid + Vector3.up * 0.35f,
                        $"{walls} wall(s) -> {attenuated:F1} m",
                        LabelStyle(Handles.color));
                }
            }
        }

        private static void DrawLegend(SceneView view, float weatherModifier, int activeEvents)
        {
            Handles.BeginGUI();

            var rect = new Rect(270f, view.position.height - 86f, 255f, 62f);
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;

            var style = new GUIStyle(EditorStyles.label)
            {
                normal = { textColor = Color.white },
                fontSize = 11,
            };

            var text = Application.isPlaying
                ? $"Noise visualiser\nActive events: {activeEvents}\nWeather carry: {weatherModifier:F2}x"
                : "Noise visualiser\nSpheres and wall cuts appear in play mode";

            GUI.Label(new Rect(rect.x + 8f, rect.y + 6f, rect.width - 16f, rect.height - 12f), text, style);
            Handles.EndGUI();
        }

        private static Color ColourFor(NoiseType type)
        {
            return type switch
            {
                NoiseType.Footstep => new Color(0.42f, 0.64f, 0.82f),
                NoiseType.Interaction => new Color(0.52f, 0.74f, 0.58f),
                NoiseType.Body => new Color(0.76f, 0.68f, 0.36f),
                NoiseType.Work => new Color(0.86f, 0.58f, 0.24f),
                NoiseType.Impact => new Color(0.88f, 0.46f, 0.22f),
                NoiseType.Vocalisation => new Color(0.92f, 0.34f, 0.28f),
                NoiseType.Breaking => new Color(0.95f, 0.26f, 0.22f),
                NoiseType.Gunshot => new Color(1.00f, 0.20f, 0.20f),
                _ => new Color(0.78f, 0.48f, 0.82f),
            };
        }

        private static GUIStyle LabelStyle(Color colour)
        {
            return new GUIStyle(EditorStyles.boldLabel)
            {
                normal = { textColor = colour },
                fontSize = 11,
            };
        }
    }
}
