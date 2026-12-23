using System.Collections.Generic;
using Coldfall.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace Coldfall.World
{
    /// <summary>
    /// Physical 3D searchable and cache-capable container in the Hallow Valley scene
    /// (docs/06-items-crafting-progression.md, 6.2).
    /// </summary>
    public sealed class WorldContainerComponent : MonoBehaviour
    {
        public static readonly List<WorldContainerComponent> Active = new List<WorldContainerComponent>();

        [SerializeField] private string containerId = "mill_row_container_000";
        [SerializeField] private string displayName = "Kitchen Cabinet";
        [SerializeField] private string districtId = "mill_row";
        [SerializeField] private float searchSeconds = 2.5f;
        [SerializeField] private float capacityKg = 35f;
        [SerializeField] private bool isIndoors = true;
        [SerializeField] private bool isRefrigerator;
        [SerializeField] private bool isChestFreezer;
        [SerializeField] private string[] initialItemIds = { "canned_beans", "cloth_rag" };

        public WorldContainer Container { get; private set; }

        public string ContainerId => containerId;

        public void Configure(
            string id,
            string title,
            string district,
            float searchDuration,
            bool indoors,
            bool fridge,
            bool freezer,
            string[] seededItemIds)
        {
            containerId = id;
            displayName = title;
            districtId = district;
            searchSeconds = searchDuration;
            isIndoors = indoors;
            isRefrigerator = fridge;
            isChestFreezer = freezer;
            initialItemIds = seededItemIds ?? System.Array.Empty<string>();
            EnsureInitialised();
        }

        public void BindRuntimeContainer(WorldContainer runtime)
        {
            if (runtime == null)
            {
                return;
            }

            Container = runtime;
            var p = transform.position;
            Container.WorldPosition = new float3(p.x, p.y, p.z);
        }

        private void Awake()
        {
            EnsureInitialised();
        }

        private void OnEnable()
        {
            EnsureInitialised();
            if (!Active.Contains(this))
            {
                Active.Add(this);
            }
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        private void EnsureInitialised()
        {
            if (Container != null)
            {
                return;
            }

            var p = transform.position;
            Container = new WorldContainer(
                containerId,
                displayName,
                districtId,
                searchSeconds,
                capacityKg,
                isIndoors,
                isRefrigerator,
                isChestFreezer,
                isPlayerDroppedCache: false,
                worldPosition: new float3(p.x, p.y, p.z));

            if (initialItemIds != null && initialItemIds.Length > 0)
            {
                var seeded = new List<ItemInstance>(initialItemIds.Length);
                for (var i = 0; i < initialItemIds.Length; i++)
                {
                    if (ItemCatalog.TryGet(initialItemIds[i], out var spec))
                    {
                        seeded.Add(new ItemInstance(spec, 1));
                    }
                }

                Container.GenerateBaselineOnce(seeded);
            }
            else
            {
                Container.GenerateBaselineOnce(System.Array.Empty<ItemInstance>());
            }
        }
    }
}
