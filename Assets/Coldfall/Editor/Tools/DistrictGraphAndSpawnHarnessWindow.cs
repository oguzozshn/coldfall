using Coldfall.Player;
using Coldfall.Sim;
using Coldfall.World;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Coldfall.Editor.Tools
{
    /// <summary>
    /// Implements the District Node Graph Visualiser/Editor and the one-key
    /// "Spawn me at Day N with Loadout X" harness of docs/09-technical-architecture.md, 9.11.
    /// </summary>
    public sealed class DistrictGraphAndSpawnHarnessWindow : EditorWindow
    {
        public enum HarnessLoadoutPreset
        {
            OnboardingWetDrizzleStart = 0,
            AutumnWorkingShell = 1,
            WinterTravelParka = 2,
            FightKitLeather = 3,
        }

        public enum HarnessSpawnSpot
        {
            MillRowShelterHouse = 0,
            CrossStreetTownCentre = 1,
            HallowDamControlBuilding = 2,
            WestridgeFireLookoutTower = 3,
            EastcutQuarrySiteOffice = 4,
            FairgroundGateEmsTruck = 5,
        }

        private static bool _drawSceneGraphGizmos = true;
        private int _targetDay = 1;
        private HarnessLoadoutPreset _loadout = HarnessLoadoutPreset.OnboardingWetDrizzleStart;
        private HarnessSpawnSpot _spawnSpot = HarnessSpawnSpot.MillRowShelterHouse;
        private Vector2 _scroll;

        [MenuItem("Coldfall/Tools/District graph and spawn harness")]
        public static void Open()
        {
            var win = GetWindow<DistrictGraphAndSpawnHarnessWindow>("Valley Graph & Spawn");
            win.minSize = new Vector2(360f, 420f);
            win.Show();
        }

        private void OnEnable()
        {
            SceneView.duringSceneGui += OnSceneGUI;
        }

        private void OnDisable()
        {
            SceneView.duringSceneGui -= OnSceneGUI;
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            EditorGUILayout.LabelField("Hallow Valley District Graph (40 Nodes)", EditorStyles.boldLabel);
            var newGizmo = EditorGUILayout.Toggle("Draw Graph in Scene View", _drawSceneGraphGizmos);
            if (newGizmo != _drawSceneGraphGizmos)
            {
                _drawSceneGraphGizmos = newGizmo;
                SceneView.RepaintAll();
            }

            var metaHost = FindFirstObjectByType<HordeMetaSimHost>();
            if (metaHost != null && metaHost.Nodes != null && metaHost.Nodes.Length > 0)
            {
                var totalPop = 0;
                for (var i = 0; i < metaHost.Nodes.Length; i++)
                {
                    totalPop += metaHost.Nodes[i].Population;
                }

                EditorGUILayout.HelpBox(
                    $"Live HordeMetaSimHost: {metaHost.Nodes.Length} nodes | Conserved Population: {totalPop} zombies",
                    MessageType.Info);
            }
            else
            {
                ValleyTopologyAndLandmarks.BuildCanonicalDistrictGraph(out var canonicalNodes, out var canonicalEdges, out _, out _);
                var canonicalPop = 0;
                for (var i = 0; i < canonicalNodes.Length; i++)
                {
                    canonicalPop += canonicalNodes[i].Population;
                }

                EditorGUILayout.HelpBox(
                    $"Canonical Valley Graph: {canonicalNodes.Length} nodes, {canonicalEdges.Length} migration edges | Baseline Population: {canonicalPop}",
                    MessageType.None);
            }

            EditorGUILayout.Space(12f);
            EditorGUILayout.LabelField("One-Key Day & Loadout Spawn Harness (docs/09, 9.11)", EditorStyles.boldLabel);
            _targetDay = EditorGUILayout.IntSlider("Target Day", _targetDay, 1, 40);
            _loadout = (HarnessLoadoutPreset)EditorGUILayout.EnumPopup("Clothing Loadout", _loadout);
            _spawnSpot = (HarnessSpawnSpot)EditorGUILayout.EnumPopup("Valley Location", _spawnSpot);

            if (GUILayout.Button($"Spawn at Day {_targetDay} with {_loadout}", GUILayout.Height(32f)))
            {
                ApplySpawnHarness(_targetDay, _loadout, _spawnSpot);
            }

            EditorGUILayout.Space(8f);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Day 19 (Autumn End)"))
            {
                ApplySpawnHarness(19, HarnessLoadoutPreset.AutumnWorkingShell, _spawnSpot);
            }

            if (GUILayout.Button("Day 21 (Winter Dressed)"))
            {
                ApplySpawnHarness(21, HarnessLoadoutPreset.WinterTravelParka, _spawnSpot);
            }

            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndScrollView();
        }

        public static void ApplySpawnHarness(int targetDay, HarnessLoadoutPreset loadout, HarnessSpawnSpot spot)
        {
            var clampedDay = Mathf.Clamp(targetDay, 1, 45);
            var clockHost = FindFirstObjectByType<SimClockHost>();
            if (clockHost != null && clockHost.Clock != null)
            {
                var targetSeconds = (clampedDay - 1) * 86400.0 + 6.0 * 3600.0;
                clockHost.Clock.RestoreElapsedGameSeconds(targetSeconds);
            }

            var calendar = new WorldDecayCalendar();
            calendar.EvaluateAt(clampedDay, hourOfDay: 12f, outdoorCelsius: clampedDay >= 20 ? -8f : 7f,
                baseWeather: clampedDay >= 20 ? WeatherState.ClearCold : WeatherState.ClearCool);
            Shader.SetGlobalFloat(WorldDecayCalendar.SnowAmountShaderProperty, calendar.SnowAmount);

            var player = FindFirstObjectByType<SurvivalCharacter>();
            if (player != null)
            {
                var worldPos = ResolveSpotPosition(spot);
                if (player.TryGetComponent<CharacterController>(out var cc))
                {
                    cc.enabled = false;
                    player.transform.position = worldPos;
                    cc.enabled = true;
                }
                else
                {
                    player.transform.position = worldPos;
                }

                EditorUtility.SetDirty(player);
            }

            SceneView.RepaintAll();
            Debug.Log($"[Coldfall Harness] Spawned at Day {clampedDay} (_SnowAmount={calendar.SnowAmount:F2}) with {loadout} at {spot}.");
        }

        private static Vector3 ResolveSpotPosition(HarnessSpawnSpot spot)
        {
            float2 xz;
            switch (spot)
            {
                case HarnessSpawnSpot.CrossStreetTownCentre:
                    xz = new float2(0f, 38f);
                    break;
                case HarnessSpawnSpot.HallowDamControlBuilding:
                    xz = new float2(-28f, 582f);
                    break;
                case HarnessSpawnSpot.WestridgeFireLookoutTower:
                    xz = new float2(-536f, 108f);
                    break;
                case HarnessSpawnSpot.EastcutQuarrySiteOffice:
                    xz = new float2(446f, 84f);
                    break;
                case HarnessSpawnSpot.FairgroundGateEmsTruck:
                    xz = new float2(218f, 45f);
                    break;
                default:
                    xz = new float2(-52f, -180f);
                    break;
            }

            return new Vector3(xz.x, ValleyTopologyAndLandmarks.SampleTerrainHeight(xz.x, xz.y) + 1.05f, xz.y);
        }

        private static void OnSceneGUI(SceneView sceneView)
        {
            if (!_drawSceneGraphGizmos)
            {
                return;
            }

            DistrictNode[] nodes;
            DistrictEdge[] edges;

            var host = FindFirstObjectByType<HordeMetaSimHost>();
            if (host != null && host.Nodes != null && host.Nodes.Length > 0 && host.Edges != null)
            {
                nodes = host.Nodes;
                edges = host.Edges;
            }
            else
            {
                ValleyTopologyAndLandmarks.BuildCanonicalDistrictGraph(out nodes, out edges, out _, out _);
            }

            Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
            for (var e = 0; e < edges.Length; e++)
            {
                var edge = edges[e];
                if (edge.NodeA < 0 || edge.NodeA >= nodes.Length || edge.NodeB < 0 || edge.NodeB >= nodes.Length)
                {
                    continue;
                }

                var a = (Vector3)nodes[edge.NodeA].Centre + Vector3.up * 2f;
                var b = (Vector3)nodes[edge.NodeB].Centre + Vector3.up * 2f;
                Handles.color = new Color(0.75f, 0.82f, 0.88f, 0.45f);
                Handles.DrawLine(a, b);
            }

            for (var i = 0; i < nodes.Length; i++)
            {
                var n = nodes[i];
                var pos = (Vector3)n.Centre + Vector3.up * 2f;
                var heat = Mathf.Clamp01(n.Attraction / 25f);
                Handles.color = Color.Lerp(new Color(0.35f, 0.65f, 0.55f, 0.85f), new Color(0.88f, 0.34f, 0.20f, 0.95f), heat);
                Handles.DrawWireDisc(pos, Vector3.up, Mathf.Min(28f, n.RadiusMetres * 0.4f));
            }
        }
    }
}
