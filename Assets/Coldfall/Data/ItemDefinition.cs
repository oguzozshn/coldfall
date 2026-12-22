using System;
using UnityEngine;

namespace Coldfall.Data
{
    /// <summary>
    /// Item categories authored on <see cref="ItemDefinition"/> assets (docs/06-items-crafting-progression.md, 6.1).
    /// </summary>
    public enum ItemDefinitionCategory
    {
        Food = 0,
        Drink = 1,
        Medical = 2,
        Tool = 3,
        Weapon = 4,
        Clothing = 5,
        Material = 6,
        Fuel = 7,
        Light = 8,
        Container = 9,
        Misc = 10,
    }

    /// <summary>
    /// Layer slot authored on clothing and pack <see cref="ItemDefinition"/> assets (docs/03, 3.7).
    /// </summary>
    public enum ClothingSlotData
    {
        Head = 0,
        Face = 1,
        TorsoBase = 2,
        TorsoMid = 3,
        TorsoOuter = 4,
        Hands = 5,
        Legs = 6,
        Feet = 7,
        Back = 8,
    }

    /// <summary>
    /// Body-zone coverage bitmask authored on clothing <see cref="ItemDefinition"/> assets (docs/03, 3.3 and 3.7).
    /// </summary>
    [Flags]
    public enum BodyCoverageFlags
    {
        None = 0,
        Head = 1 << 0,
        Torso = 1 << 1,
        Arms = 1 << 2,
        Hands = 1 << 3,
        Legs = 1 << 4,
        Feet = 1 << 5,
    }

    /// <summary>
    /// Immutable authored data for one item type (docs/06-items-crafting-progression.md, 6.1 and
    /// docs/09-technical-architecture.md, 9.6). Pure data, zero simulation logic.
    /// </summary>
    [CreateAssetMenu(menuName = "Coldfall/Data/Item Definition", fileName = "Item_")]
    public sealed class ItemDefinition : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Stable string identifier referenced by recipes and save validation; never reused.")]
        public string id = string.Empty;

        [Tooltip("Deterministic compact numeric identifier (1..N) used by the binary save format.")]
        public ushort numericId;

        [Tooltip("Localized display name shown in inventory and the examine panel.")]
        public string displayName = string.Empty;

        public ItemDefinitionCategory category = ItemDefinitionCategory.Misc;

        [Header("Physical & Capacity (docs/06, 6.1-6.2)")]
        [Range(0.01f, 25f)]
        [Tooltip("Mass in kilograms. Weight is the sole inventory capacity currency.")]
        public float weightKg = 0.25f;

        [Range(0f, 1f)]
        [Tooltip("Movement and swing penalty when worn (0.0-1.0).")]
        public float bulk;

        public bool stackable;

        [Min(1)]
        public int maxStack = 1;

        [Min(0f)]
        [Tooltip("Maximum condition (0 for items with no condition such as canned beans).")]
        public float maxCondition;

        [Min(0)]
        [Tooltip("Discrete uses when new (0 if single-use stack or condition-driven).")]
        public int maxUses;

        [Tooltip("Occupies both hands when equipped or carried (e.g. fire axe, duffel bag, tourist map).")]
        public bool twoHanded;

        [Tooltip("Interaction and crafting tags: sharp, blunt, heatSource, waterproof, tinder, sewing, prying, hammer, wrench, pot, antifungal.")]
        public string[] tags = Array.Empty<string>();

        [Min(0f)]
        [Tooltip("Carry capacity bonus in kilograms when equipped as a pack or bag (0 if not a container).")]
        public float containerCapacityKg;

        [Header("Nutrition & Spoilage (docs/03, 3.9)")]
        [Min(0f)]
        [Tooltip("Hours to spoil at 20 degC; 0 for shelf-stable items.")]
        public float spoilHours;

        [Min(0f)]
        public float calories;

        [Range(0f, 100f)]
        public float hydration;

        [Header("Clothing Layer Properties (docs/03, 3.7)")]
        public bool isClothing;

        public ClothingSlotData clothingSlot = ClothingSlotData.TorsoOuter;

        public BodyCoverageFlags coverage = BodyCoverageFlags.None;

        [Range(0f, 0.35f)]
        public float insulation;

        [Range(0f, 1f)]
        public float windproof;

        [Range(0f, 1f)]
        public float waterproof;

        [Range(0f, 0.8f)]
        public float biteResistance;
    }
}
