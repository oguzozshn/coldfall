using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The fixed five-glyph pencil marker set of docs/05-world-and-map.md, 5.6 (no free text).
    /// </summary>
    public enum PaperMapGlyph : byte
    {
        Shelter = 0,
        Water = 1,
        Food = 2,
        Danger = 3,
        Cleared = 4,
    }

    /// <summary>One pencilled glyph placed on the physical county tourist map.</summary>
    public readonly struct PaperMapMarker
    {
        public PaperMapGlyph Glyph { get; }
        public float2 WorldXZ { get; }
        public bool PlacedFromLookoutTower { get; }

        public PaperMapMarker(PaperMapGlyph glyph, float2 worldXZ, bool placedFromLookoutTower)
        {
            Glyph = glyph;
            WorldXZ = worldXZ;
            PlacedFromLookoutTower = placedFromLookoutTower;
        }
    }

    /// <summary>
    /// Two-handed physical Hallow County tourist map and compass navigation model
    /// (docs/05-world-and-map.md, 5.6 and docs/08-audio-and-ui.md, 8.5).
    /// <para>
    /// Key design laws:
    /// <list type="bullet">
    /// <item><b>No player position dot</b> (<see cref="HasPlayerPositionDot"/> is permanently <c>false</c>).</item>
    /// <item>Holding the map open occupies both hands, costing the player their weapon and vision.</item>
    /// <item>Pencil markers can be placed <b>only</b> while standing at the location (&lt;= 18 m) or from the Westridge Fire Lookout Tower onto a visible landmark.</item>
    /// <item>Finding the <c>magnetic_compass</c> item supplies reliable cardinal heading even in a 15 m-visibility blizzard.</item>
    /// </list>
    /// </para>
    /// </summary>
    public sealed class PaperMapSim
    {
        /// <summary>Maximum distance in metres for local on-foot pencil marking.</summary>
        public const float MaxLocalPencilDistanceMetres = 18f;

        /// <summary>Radius around the Westridge Fire Lookout Tower cab within which distant landmarks can be pencilled.</summary>
        public const float LookoutTowerCabRadiusMetres = 12f;

        private readonly List<PaperMapMarker> _markers = new List<PaperMapMarker>();

        /// <summary>True while the player is holding the physical paper map open in both hands.</summary>
        public bool IsHeldOpen { get; private set; }

        /// <summary>Architectural constant: the tourist map NEVER draws a GPS / player dot (docs/05, 5.6).</summary>
        public bool HasPlayerPositionDot => false;

        /// <summary>True while holding the map blocks weapon use in both hands.</summary>
        public bool OccupiesBothHands => IsHeldOpen;

        public IReadOnlyList<PaperMapMarker> Markers => _markers;

        public void SetHeldOpen(bool open)
        {
            IsHeldOpen = open;
        }

        /// <summary>
        /// Places a pencil glyph on the tourist map if and only if the player is standing right at
        /// <paramref name="targetWorldXZ"/> (&lt;= 18 m) OR is standing atop the Fire Lookout Tower
        /// with clear line of sight to a distant landmark.
        /// </summary>
        public bool TryPlacePencilMarker(
            PaperMapGlyph glyph,
            float2 targetWorldXZ,
            float3 playerWorldPos,
            WeatherState currentWeather = WeatherState.ClearCool)
        {
            var playerXZ = new float2(playerWorldPos.x, playerWorldPos.z);

            // Moderate+ hypothermia makes map marking unreliable (docs/03, 3.3), but basic placement rule is spatial:
            if (math.distance(playerXZ, targetWorldXZ) <= MaxLocalPencilDistanceMetres)
            {
                _markers.Add(new PaperMapMarker(glyph, targetWorldXZ, placedFromLookoutTower: false));
                return true;
            }

            // Check if standing in the Fire Lookout Tower cab and sighting a visible landmark.
            var lookout = ValleyTopologyAndLandmarks.Landmarks[(int)ValleyLandmarkKind.FireLookoutTower];
            var lookoutXZ = new float2(lookout.BasePosition.x, lookout.BasePosition.z);
            if (math.distance(playerXZ, lookoutXZ) <= LookoutTowerCabRadiusMetres)
            {
                var visible = ValleyTopologyAndLandmarks.GetVisibleLandmarks(lookout.ApexPosition, currentWeather);
                for (var i = 0; i < visible.Count; i++)
                {
                    var lm = ValleyTopologyAndLandmarks.Landmarks[(int)visible[i]];
                    var lmXZ = new float2(lm.BasePosition.x, lm.BasePosition.z);
                    if (math.distance(lmXZ, targetWorldXZ) <= 35f)
                    {
                        _markers.Add(new PaperMapMarker(glyph, lmXZ, placedFromLookoutTower: true));
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// True when the player can determine an exact cardinal bearing right now: either landmarks
        /// are visible in clear air OR they carry a working <c>magnetic_compass</c> in a whiteout blizzard.
        /// </summary>
        public static bool HasReliableCardinalOrientation(
            float3 playerWorldPos,
            WeatherState weather,
            WeightInventory inventory,
            HypothermiaStage hypothermiaStage = HypothermiaStage.Normal)
        {
            if (hypothermiaStage >= HypothermiaStage.Moderate)
            {
                return false;
            }

            if (inventory != null && inventory.CountById("magnetic_compass") > 0)
            {
                return true;
            }

            return ValleyTopologyAndLandmarks.GetVisibleLandmarks(playerWorldPos, weather).Count >= 2;
        }

        public List<SavedMapMarkerRecord> ExportSaveRecords()
        {
            var list = new List<SavedMapMarkerRecord>(_markers.Count);
            for (var i = 0; i < _markers.Count; i++)
            {
                list.Add(new SavedMapMarkerRecord
                {
                    GlyphKind = (byte)_markers[i].Glyph,
                    WorldXZ = _markers[i].WorldXZ,
                    PlacedFromLookoutTower = _markers[i].PlacedFromLookoutTower,
                });
            }

            return list;
        }

        public void RestoreSaveRecords(IReadOnlyList<SavedMapMarkerRecord> saved)
        {
            _markers.Clear();
            if (saved == null)
            {
                return;
            }

            for (var i = 0; i < saved.Count; i++)
            {
                _markers.Add(new PaperMapMarker(
                    (PaperMapGlyph)saved[i].GlyphKind,
                    saved[i].WorldXZ,
                    saved[i].PlacedFromLookoutTower));
            }
        }
    }
}
