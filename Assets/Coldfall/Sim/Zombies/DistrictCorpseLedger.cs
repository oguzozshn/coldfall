using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// One persistent zombie corpse in a district (docs/04-zombies-and-combat.md, 4.10).
    /// </summary>
    public struct CorpseRecord
    {
        /// <summary>Where the body fell.</summary>
        public float3 Position;

        /// <summary>True if the corpse lies inside an enclosed building.</summary>
        public bool IsIndoors;

        /// <summary>Initial fungal growth when killed (near 0 for Fresh, high for older walkers).</summary>
        public float InitialFungalGrowth;

        /// <summary>Game days elapsed since death.</summary>
        public float AgeDays;

        /// <summary>True once collapsed to a cheap static mesh past the 40-corpse district cap.</summary>
        public bool CollapsedToStaticMesh;

        /// <summary>Current <c>_FungalGrowth</c> (0 to 1), advancing over days as spores mature.</summary>
        public float CurrentFungalGrowth =>
            math.clamp(InitialFungalGrowth + AgeDays * 0.14f, InitialFungalGrowth, 1f);
    }

    /// <summary>
    /// Tracks persistent corpses per district node (docs/04-zombies-and-combat.md, 4.10):
    /// advances fungal growth over days, emits scent from indoor corpse piles, reserves corpse
    /// density for spore haze, and collapses the oldest bodies beyond 40 to static meshes.
    /// </summary>
    public sealed class DistrictCorpseLedger
    {
        /// <summary>Beyond 40 corpses in a district, the oldest collapse to static meshes. Docs/04, 4.10.</summary>
        public const int DynamicCap = HordeMetaSim.DynamicCorpseCapPerNode;

        /// <summary>Burn smoke plume attraction added when a player burns a corpse pile.</summary>
        public const float BurnPileAttraction = 28f;

        private readonly List<CorpseRecord> _corpses = new List<CorpseRecord>();

        /// <summary>Every persistent corpse currently lying in this district.</summary>
        public IReadOnlyList<CorpseRecord> Corpses => _corpses;

        /// <summary>Number of corpses that still carry full dynamic components.</summary>
        public int DynamicCount
        {
            get
            {
                var count = 0;
                for (var i = 0; i < _corpses.Count; i++)
                {
                    if (!_corpses[i].CollapsedToStaticMesh)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>True once corpse density is high enough to spawn ambient spore haze (4.10 hook).</summary>
        public bool EmitsSporeHaze => _corpses.Count >= 8;

        /// <summary>Records a newly killed zombie and enforces the 40-dynamic-corpse budget.</summary>
        public void RecordDeath(float3 position, bool isIndoors, float initialFungalGrowth)
        {
            _corpses.Add(new CorpseRecord
            {
                Position = position,
                IsIndoors = isIndoors,
                InitialFungalGrowth = math.clamp(initialFungalGrowth, 0f, 1f),
                AgeDays = 0f,
                CollapsedToStaticMesh = false,
            });

            EnforceDynamicBudget();
        }

        /// <summary>Advances fungal growth on all corpses and deposits scent into <paramref name="scentGrid"/>.</summary>
        public void StepHours(float gameHours, ScentGrid scentGrid = null)
        {
            if (gameHours <= 0f)
            {
                return;
            }

            var days = gameHours / 24f;
            for (var i = 0; i < _corpses.Count; i++)
            {
                var c = _corpses[i];
                c.AgeDays += days;
                _corpses[i] = c;

                if (scentGrid != null && c.CurrentFungalGrowth >= 0.45f)
                {
                    scentGrid.Deposit(c.Position, baseAmount: (c.IsIndoors ? 0.30f : 0.12f) * gameHours);
                }
            }
        }

        /// <summary>
        /// Burns corpses within <paramref name="radiusMetres"/> of a fire, clearing the sickness
        /// and scent source at the price of a visible smoke plume raising district attraction.
        /// </summary>
        public int BurnPileAt(float3 firePosition, float radiusMetres, ref DistrictNode district)
        {
            var removed = 0;
            for (var i = _corpses.Count - 1; i >= 0; i--)
            {
                if (math.distance(_corpses[i].Position, firePosition) <= radiusMetres)
                {
                    _corpses.RemoveAt(i);
                    removed++;
                }
            }

            if (removed > 0)
            {
                district.CorpseCount = _corpses.Count;
                district.Attraction += BurnPileAttraction;
            }

            return removed;
        }

        private void EnforceDynamicBudget()
        {
            var dynamicSeen = 0;
            // Walk newest to oldest so the oldest bodies beyond 40 collapse first.
            for (var i = _corpses.Count - 1; i >= 0; i--)
            {
                var c = _corpses[i];
                if (!c.CollapsedToStaticMesh)
                {
                    dynamicSeen++;
                    if (dynamicSeen > DynamicCap)
                    {
                        c.CollapsedToStaticMesh = true;
                        _corpses[i] = c;
                    }
                }
            }
        }
    }
}
