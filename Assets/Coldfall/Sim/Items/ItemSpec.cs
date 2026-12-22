using System;
using System.Collections.Generic;
using Coldfall.Data;

namespace Coldfall.Sim
{
    /// <summary>
    /// The eleven authored item categories of docs/06-items-crafting-progression.md, 6.1.
    /// </summary>
    public enum ItemCategory
    {
        /// <summary>Canned, dried, fresh, cooked, or foraged food.</summary>
        Food = 0,

        /// <summary>Bottled water, pots of water, tea, coffee, juice, soda.</summary>
        Drink = 1,

        /// <summary>Bandages, antiseptics, sutures, splints, pills, and the four antifungal vials.</summary>
        Medical = 2,

        /// <summary>Pots, saws, wrenches, sewing kits, augers, maps, compasses.</summary>
        Tool = 3,

        /// <summary>Melee weapons and firearms.</summary>
        Weapon = 4,

        /// <summary>Layered garments across the nine <see cref="GarmentSlot"/> positions.</summary>
        Clothing = 5,

        /// <summary>Planks, nails, rags, tape, wire, hides, mechanical parts.</summary>
        Material = 6,

        /// <summary>Firewood, kindling, tinder, propane, kerosene, diesel.</summary>
        Fuel = 7,

        /// <summary>Lighters, matches, flashlights, lanterns, torches, flares.</summary>
        Light = 8,

        /// <summary>Backpacks, duffel bags, garbage bags, toolboxes, pouches.</summary>
        Container = 9,

        /// <summary>Ammunition, manuals, printed recipe cards, batteries, keys, personal effects.</summary>
        Misc = 10,
    }

    /// <summary>
    /// Canonical interaction and crafting tag names from docs/06-items-crafting-progression.md, 6.1 and 6.4.
    /// </summary>
    public static class ItemTags
    {
        public const string Sharp = "sharp";
        public const string Blunt = "blunt";
        public const string HeatSource = "heatSource";
        public const string Waterproof = "waterproof";
        public const string Tinder = "tinder";
        public const string Sewing = "sewing";
        public const string Prying = "prying";
        public const string Antifungal = "antifungal";
        public const string Hammer = "hammer";
        public const string Wrench = "wrench";
        public const string Pot = "pot";
        public const string Chopping = "chopping";
        public const string CanOpener = "canOpener";
        public const string Firearm = "firearm";
        public const string Manual = "manual";
        public const string RecipePrint = "recipePrint";
        public const string FabricBag = "fabricBag";
        public const string Tweezers = "tweezers";
    }

    /// <summary>
    /// Immutable authored specification of one item type in <see cref="Coldfall.Sim"/>
    /// (docs/06-items-crafting-progression.md, 6.1).
    /// <para>
    /// Holds both a stable string <see cref="Id"/> and a deterministic 1-based <see cref="NumericId"/>
    /// so runtime saves can encode 40,000 world items in 6-8 bytes each without string tables.
    /// </para>
    /// </summary>
    public sealed class ItemSpec
    {
        private readonly HashSet<string> _tagSet;
        private readonly string[] _tags;

        /// <summary>Stable string identifier; never reused across versions.</summary>
        public string Id { get; }

        /// <summary>Deterministic 1-based numeric identifier (1..N) used in compact binary saves.</summary>
        public ushort NumericId { get; }

        /// <summary>Display name shown in inventory and the examine readout.</summary>
        public string DisplayName { get; }

        /// <summary>High-level item category.</summary>
        public ItemCategory Category { get; }

        /// <summary>Unit weight in kilograms. The sole capacity currency (docs/06, 6.1).</summary>
        public float WeightKg { get; }

        /// <summary>Movement and swing penalty when worn (0.0 to 1.0).</summary>
        public float Bulk { get; }

        /// <summary>True if identical instances stack in one slot (nails, pills, matches, ammo).</summary>
        public bool Stackable { get; }

        /// <summary>Maximum units per stack (1 for non-stackable items).</summary>
        public int MaxStack { get; }

        /// <summary>Maximum condition (1.0 for degradable gear, 0.0 for items without condition).</summary>
        public float MaxCondition { get; }

        /// <summary>Initial discrete charges or uses (0 when unused).</summary>
        public int MaxUses { get; }

        /// <summary>True if holding or carrying this item occupies both hands.</summary>
        public bool TwoHanded { get; }

        /// <summary>Authored interaction and recipe tags.</summary>
        public IReadOnlyList<string> Tags => _tags;

        /// <summary>Carry capacity bonus in kilograms when equipped as a pack or carried container.</summary>
        public float ContainerCapacityKg { get; }

        /// <summary>Hours to spoil from Fresh to Rotten at 20 degC (0 for shelf-stable food).</summary>
        public float SpoilHours { get; }

        /// <summary>Base kilocalories provided when consumed Fresh.</summary>
        public float Calories { get; }

        /// <summary>Hydration percentage points restored when consumed.</summary>
        public float Hydration { get; }

        /// <summary>Default water quality for drink containers.</summary>
        public WaterQuality DefaultWaterQuality { get; }

        /// <summary>True if this item can be worn in a <see cref="GarmentSlot"/>.</summary>
        public bool IsClothing { get; }

        /// <summary>Clothing or pack layer slot.</summary>
        public GarmentSlot ClothingSlot { get; }

        /// <summary>Body zones covered for the thermal model.</summary>
        public BodyZone Coverage { get; }

        /// <summary>Dry undamaged insulation (0.0 to 0.35 per garment).</summary>
        public float Insulation { get; }

        /// <summary>Wind-chill reduction factor (0.0 to 1.0).</summary>
        public float Windproof { get; }

        /// <summary>Wetness ingress resistance (0.0 to 1.0).</summary>
        public float Waterproof { get; }

        /// <summary>Chance a zombie bite is converted into a scratch (0.0 to 0.8).</summary>
        public float BiteResistance { get; }

        /// <summary>Optional link to the combat melee profile, if this item is a melee weapon.</summary>
        public MeleeWeaponKind? MeleeKind { get; }

        /// <summary>Optional proficiency boosted (2x for 40 actions) when read as a manual.</summary>
        public ProficiencyKind? ManualProficiency { get; }

        /// <summary>Game minutes required to read this printed manual or recipe card (4-20 min).</summary>
        public float ReadGameMinutes { get; }

        /// <summary>True if this item acts as a container or wearable pack.</summary>
        public bool IsContainer => ContainerCapacityKg > 0f;

        /// <summary>True if this item tracks durability condition.</summary>
        public bool HasCondition => MaxCondition > 0f;

        /// <summary>True if this food item spoils over time at room temperature.</summary>
        public bool IsPerishable => SpoilHours > 0f;

        /// <summary>Creates an immutable item specification.</summary>
        public ItemSpec(
            ushort numericId,
            string id,
            string displayName,
            ItemCategory category,
            float weightKg,
            float bulk = 0f,
            bool stackable = false,
            int maxStack = 1,
            float maxCondition = 0f,
            int maxUses = 0,
            bool twoHanded = false,
            string[] tags = null,
            float containerCapacityKg = 0f,
            float spoilHours = 0f,
            float calories = 0f,
            float hydration = 0f,
            WaterQuality defaultWaterQuality = WaterQuality.Treated,
            bool isClothing = false,
            GarmentSlot clothingSlot = GarmentSlot.TorsoOuter,
            BodyZone coverage = BodyZone.None,
            float insulation = 0f,
            float windproof = 0f,
            float waterproof = 0f,
            float biteResistance = 0f,
            MeleeWeaponKind? meleeKind = null,
            ProficiencyKind? manualProficiency = null,
            float readGameMinutes = 0f)
        {
            if (numericId == 0)
            {
                throw new ArgumentOutOfRangeException(nameof(numericId), "NumericId must be >= 1.");
            }

            if (string.IsNullOrWhiteSpace(id))
            {
                throw new ArgumentException("Item id must not be empty.", nameof(id));
            }

            NumericId = numericId;
            Id = id;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? id : displayName;
            Category = category;
            WeightKg = weightKg < 0.005f ? 0.005f : weightKg;
            Bulk = Clamp(bulk, 0f, 1f);
            Stackable = stackable && maxStack > 1;
            MaxStack = Stackable ? maxStack : 1;
            MaxCondition = maxCondition < 0f ? 0f : maxCondition;
            MaxUses = maxUses < 0 ? 0 : maxUses;
            TwoHanded = twoHanded;

            _tags = tags ?? Array.Empty<string>();
            _tagSet = new HashSet<string>(_tags, StringComparer.Ordinal);

            ContainerCapacityKg = containerCapacityKg < 0f ? 0f : containerCapacityKg;
            SpoilHours = spoilHours < 0f ? 0f : spoilHours;
            Calories = calories < 0f ? 0f : calories;
            Hydration = Clamp(hydration, 0f, 100f);
            DefaultWaterQuality = defaultWaterQuality;

            IsClothing = isClothing;
            ClothingSlot = clothingSlot;
            Coverage = coverage;
            Insulation = Clamp(insulation, 0f, 0.35f);
            Windproof = Clamp(windproof, 0f, 1f);
            Waterproof = Clamp(waterproof, 0f, 1f);
            BiteResistance = Clamp(biteResistance, 0f, 0.8f);

            MeleeKind = meleeKind;
            ManualProficiency = manualProficiency;
            ReadGameMinutes = readGameMinutes < 0f ? 0f : readGameMinutes;
        }

        /// <summary>True if this item carries the given interaction or recipe tag.</summary>
        public bool HasTag(string tag) => !string.IsNullOrEmpty(tag) && _tagSet.Contains(tag);

        /// <summary>Copies this specification onto a <see cref="Coldfall.Data.ItemDefinition"/> asset.</summary>
        public void PopulateDefinitionAsset(ItemDefinition target)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }

            target.id = Id;
            target.numericId = NumericId;
            target.displayName = DisplayName;
            target.category = (ItemDefinitionCategory)Category;
            target.weightKg = WeightKg;
            target.bulk = Bulk;
            target.stackable = Stackable;
            target.maxStack = MaxStack;
            target.maxCondition = MaxCondition;
            target.maxUses = MaxUses;
            target.twoHanded = TwoHanded;
            target.tags = (string[])_tags.Clone();
            target.containerCapacityKg = ContainerCapacityKg;
            target.spoilHours = SpoilHours;
            target.calories = Calories;
            target.hydration = Hydration;
            target.isClothing = IsClothing;
            target.clothingSlot = (ClothingSlotData)ClothingSlot;
            target.coverage = (BodyCoverageFlags)Coverage;
            target.insulation = Insulation;
            target.windproof = Windproof;
            target.waterproof = Waterproof;
            target.biteResistance = BiteResistance;
        }

        /// <summary>Creates a simulation <see cref="ItemSpec"/> from an authored <see cref="ItemDefinition"/> asset.</summary>
        public static ItemSpec FromDefinitionAsset(ItemDefinition asset)
        {
            if (asset == null)
            {
                throw new ArgumentNullException(nameof(asset));
            }

            return new ItemSpec(
                numericId: asset.numericId == 0 ? (ushort)1 : asset.numericId,
                id: asset.id,
                displayName: asset.displayName,
                category: (ItemCategory)asset.category,
                weightKg: asset.weightKg,
                bulk: asset.bulk,
                stackable: asset.stackable,
                maxStack: asset.maxStack,
                maxCondition: asset.maxCondition,
                maxUses: asset.maxUses,
                twoHanded: asset.twoHanded,
                tags: asset.tags,
                containerCapacityKg: asset.containerCapacityKg,
                spoilHours: asset.spoilHours,
                calories: asset.calories,
                hydration: asset.hydration,
                isClothing: asset.isClothing,
                clothingSlot: (GarmentSlot)asset.clothingSlot,
                coverage: (BodyZone)asset.coverage,
                insulation: asset.insulation,
                windproof: asset.windproof,
                waterproof: asset.waterproof,
                biteResistance: asset.biteResistance);
        }

        private static float Clamp(float value, float min, float max)
        {
            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }
    }
}
