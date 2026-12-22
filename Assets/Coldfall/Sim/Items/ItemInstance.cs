using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Coldfall.Sim
{
    /// <summary>
    /// Mutable runtime state of one item or stack in the world or inventory
    /// (docs/06-items-crafting-progression.md, 6.1).
    /// <para>
    /// Kept deliberately compact so 40,000 world instances live cheaply in memory and serialize
    /// in 6-8 bytes each when unchanged inner containers are absent (docs/09, 9.7).
    /// </para>
    /// </summary>
    public sealed class ItemInstance
    {
        private static readonly IReadOnlyList<ItemInstance> EmptyContents = Array.Empty<ItemInstance>();

        private List<ItemInstance> _contents;

        /// <summary>Immutable authored item specification.</summary>
        public ItemSpec Spec { get; }

        /// <summary>Stable string definition ID.</summary>
        public string DefinitionId => Spec.Id;

        /// <summary>Deterministic 1-based numeric definition ID.</summary>
        public ushort NumericId => Spec.NumericId;

        /// <summary>Units in this stack (1 to <see cref="ItemSpec.MaxStack"/>).</summary>
        public int StackCount { get; private set; }

        /// <summary>Current durability condition, 0 to <see cref="ConditionCeiling"/>.</summary>
        public float Condition { get; set; }

        /// <summary>
        /// Permanent condition ceiling, 0 to 1. Lowered by 8% each time a weapon or tool is
        /// repaired so nothing is maintained forever (docs/06, 6.3).
        /// </summary>
        public float ConditionCeiling { get; set; }

        /// <summary>
        /// Permanent multiplier on a garment's dry insulation, 0 to 1. Each cloth patch lowers
        /// max insulation by 10% permanently (docs/06, 6.3).
        /// </summary>
        public float InsulationCeilingMultiplier { get; set; } = 1f;

        /// <summary>How wet the item is, 0 to 1.</summary>
        public float Wetness { get; set; }

        /// <summary>Remaining discrete charges or uses.</summary>
        public int RemainingUses { get; set; }

        /// <summary>Normalised spoilage progression (0 = pristine fresh, 1 = rotten).</summary>
        public float SpoilProgress { get; set; }

        /// <summary>True while frozen solid below 0 degC; pauses spoilage and prevents cooking until thawed.</summary>
        public bool IsFrozen { get; set; }

        /// <summary>Current food state for edible items (docs/03, 3.9).</summary>
        public FoodState FoodState { get; set; }

        /// <summary>Current water purity state for drinkable water items (docs/03, 3.9).</summary>
        public WaterQuality WaterQuality { get; set; }

        /// <summary>
        /// True once permanently ruined: an antifungal dose frozen below -5 degC or shattered by
        /// a fall, or a wet garbage bag that tore under load (docs/06, 6.2-6.5).
        /// </summary>
        public bool IsRuined { get; set; }

        /// <summary>Rounds currently chambered or loaded in a firearm.</summary>
        public int AmmoLoaded { get; set; }

        /// <summary>Items stored inside this item if it is a pack or portable container.</summary>
        public IReadOnlyList<ItemInstance> Contents => _contents != null ? _contents : EmptyContents;

        /// <summary>Creates a runtime item instance from an authored <see cref="ItemSpec"/>.</summary>
        public ItemInstance(ItemSpec spec, int stackCount = 1)
        {
            Spec = spec ?? throw new ArgumentNullException(nameof(spec));
            StackCount = ClampInt(stackCount, 1, spec.MaxStack);
            ConditionCeiling = spec.HasCondition ? 1f : 0f;
            Condition = spec.HasCondition ? 1f : 0f;
            InsulationCeilingMultiplier = 1f;
            RemainingUses = spec.MaxUses;
            FoodState = FoodState.Fresh;
            WaterQuality = spec.DefaultWaterQuality;
        }

        /// <summary>Creates a deep copy of this item instance (including any nested contents).</summary>
        public ItemInstance Clone()
        {
            var copy = new ItemInstance(Spec, StackCount)
            {
                Condition = Condition,
                ConditionCeiling = ConditionCeiling,
                InsulationCeilingMultiplier = InsulationCeilingMultiplier,
                Wetness = Wetness,
                RemainingUses = RemainingUses,
                SpoilProgress = SpoilProgress,
                IsFrozen = IsFrozen,
                FoodState = FoodState,
                WaterQuality = WaterQuality,
                IsRuined = IsRuined,
                AmmoLoaded = AmmoLoaded,
            };

            if (_contents != null && _contents.Count > 0)
            {
                copy._contents = new List<ItemInstance>(_contents.Count);
                for (var i = 0; i < _contents.Count; i++)
                {
                    copy._contents.Add(_contents[i].Clone());
                }
            }

            return copy;
        }

        /// <summary>Weight in kilograms of all items currently stored inside this container item.</summary>
        public float ContainedWeightKg
        {
            get
            {
                if (_contents == null || _contents.Count == 0)
                {
                    return 0f;
                }

                var sum = 0f;
                for (var i = 0; i < _contents.Count; i++)
                {
                    sum += _contents[i].TotalWeightKg;
                }

                return sum;
            }
        }

        /// <summary>Total carried weight of this stack plus any nested container contents, in kilograms.</summary>
        public float TotalWeightKg => Spec.WeightKg * StackCount + ContainedWeightKg;

        /// <summary>True when a degradable item has reached zero condition or been ruined.</summary>
        public bool IsBroken => IsRuined || (Spec.HasCondition && Condition <= 0f);

        /// <summary>Maximum dry insulation of this garment after permanent patch losses.</summary>
        public float EffectiveMaxInsulation => Spec.Insulation * Clamp01(InsulationCeilingMultiplier);

        /// <summary>
        /// Effective thermal insulation right now, matching <see cref="Garment.EffectiveInsulation"/>:
        /// soaked clothing retains only 15% of its dry insulation (docs/03, 3.3).
        /// </summary>
        public float EffectiveInsulation
        {
            get
            {
                if (!Spec.IsClothing)
                {
                    return 0f;
                }

                var wetnessFactor = 1f - 0.85f * Clamp01(Wetness);
                var conditionFactor = Spec.HasCondition ? Clamp01(Condition) : 1f;
                return EffectiveMaxInsulation * wetnessFactor * conditionFactor;
            }
        }

        /// <summary>Effective windproofing after condition wear.</summary>
        public float EffectiveWindproof =>
            Spec.IsClothing ? Spec.Windproof * (Spec.HasCondition ? Clamp01(Condition) : 1f) : 0f;

        /// <summary>Effective waterproofing after condition wear.</summary>
        public float EffectiveWaterproof =>
            Spec.IsClothing ? Spec.Waterproof * (Spec.HasCondition ? Clamp01(Condition) : 1f) : 0f;

        /// <summary>Effective bite resistance after condition wear.</summary>
        public float EffectiveBiteResistance =>
            Spec.IsClothing ? Spec.BiteResistance * (Spec.HasCondition ? Clamp01(Condition) : 1f) : 0f;

        /// <summary>Effective calories yielded if eaten in its current <see cref="FoodState"/> (docs/03, 3.9).</summary>
        public float EffectiveCalories => FoodAndWaterSim.EffectiveCaloriesFor(Spec.Calories, FoodState);

        /// <summary>Adjusts stack count within [1, <see cref="ItemSpec.MaxStack"/>].</summary>
        public void SetStackCount(int count)
        {
            StackCount = ClampInt(count, 1, Spec.MaxStack);
        }

        /// <summary>
        /// Stores an item inside this portable container or pack if capacity permits.
        /// </summary>
        public bool TryStoreInside(ItemInstance item, bool allowOverCapacity = false)
        {
            if (item == null || ReferenceEquals(item, this) || !Spec.IsContainer || IsRuined)
            {
                return false;
            }

            if (!allowOverCapacity && ContainedWeightKg + item.TotalWeightKg > Spec.ContainerCapacityKg + 1e-4f)
            {
                return false;
            }

            if (_contents == null)
            {
                _contents = new List<ItemInstance>();
            }

            if (item.Spec.Stackable)
            {
                for (var i = 0; i < _contents.Count; i++)
                {
                    var existing = _contents[i];
                    if (existing.NumericId == item.NumericId
                        && existing.StackCount < existing.Spec.MaxStack
                        && existing.FoodState == item.FoodState
                        && existing.WaterQuality == item.WaterQuality
                        && existing.IsRuined == item.IsRuined)
                    {
                        var room = existing.Spec.MaxStack - existing.StackCount;
                        var transfer = item.StackCount <= room ? item.StackCount : room;
                        existing.SetStackCount(existing.StackCount + transfer);
                        if (transfer == item.StackCount)
                        {
                            return true;
                        }

                        item.SetStackCount(item.StackCount - transfer);
                    }
                }
            }

            _contents.Add(item);
            return true;
        }

        /// <summary>Removes a stored item from this container item.</summary>
        public bool RemoveStoredItem(ItemInstance item)
        {
            return _contents != null && _contents.Remove(item);
        }

        /// <summary>Removes and returns all stored items (for example when a garbage bag tears).</summary>
        public List<ItemInstance> DrainStoredItems()
        {
            var drained = new List<ItemInstance>();
            if (_contents == null || _contents.Count == 0)
            {
                return drained;
            }

            drained.AddRange(_contents);
            _contents.Clear();
            return drained;
        }

        /// <summary>
        /// Projects a clothing item onto <see cref="Garment"/> for <see cref="HeatBalance"/>,
        /// <see cref="CoreTemperature"/>, <see cref="WetnessSystem"/>, and <see cref="ConditionCard"/>.
        /// </summary>
        public Garment ToGarment()
        {
            return new Garment
            {
                Name = Spec.DisplayName,
                Slot = Spec.ClothingSlot,
                Coverage = Spec.Coverage,
                Insulation = EffectiveMaxInsulation,
                Windproofing = Spec.Windproof,
                Waterproofing = Spec.Waterproof,
                Bulk = Spec.Bulk,
                Wetness = Wetness,
                Condition = Spec.HasCondition ? Condition : 1f,
                BiteResistance = Spec.BiteResistance,
            };
        }

        /// <summary>Copies updated wetness and condition back from a <see cref="Garment"/> after a thermal tick.</summary>
        public void SyncFromGarment(Garment garment)
        {
            if (garment == null)
            {
                return;
            }

            Wetness = Clamp01(garment.Wetness);
            if (Spec.HasCondition)
            {
                Condition = Clamp(garment.Condition, 0f, ConditionCeiling);
            }
        }

        /// <summary>
        /// Applies ambient temperature effects to sensitive medical items: antifungal doses ruin
        /// permanently below -5 degC (docs/03, 3.6 and docs/06, 6.5).
        /// </summary>
        public void StepThermalStorage(float ambientCelsius)
        {
            if (Spec.HasTag(ItemTags.Antifungal) && ambientCelsius < AntifungalDose.FreezeRuinCelsius)
            {
                IsRuined = true;
            }

            if (_contents != null)
            {
                for (var i = 0; i < _contents.Count; i++)
                {
                    _contents[i].StepThermalStorage(ambientCelsius);
                }
            }
        }

        /// <summary>
        /// Applies physical fall/impact shock to fragile carried items (antifungal vials shatter at condition 0).
        /// </summary>
        public void ApplyImpactDamage(float conditionLoss)
        {
            if (conditionLoss <= 0f || !Spec.HasCondition)
            {
                return;
            }

            Condition = Clamp(Condition - conditionLoss, 0f, ConditionCeiling);
            if (Condition <= 0f && Spec.HasTag(ItemTags.Antifungal))
            {
                IsRuined = true;
            }
        }

        private static float Clamp01(float value) => Clamp(value, 0f, 1f);

        private static float Clamp(float value, float min, float max)
        {
            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }

        private static int ClampInt(int value, int min, int max)
        {
            if (value < min)
            {
                return min;
            }

            return value > max ? max : value;
        }
    }

    /// <summary>
    /// Full transparent numeric inspection readout produced when holding an item up to examine it
    /// (docs/06-items-crafting-progression.md, 6.1: <b>No hidden stats</b>).
    /// </summary>
    public readonly struct ItemExamineReport
    {
        public string Id { get; }
        public ushort NumericId { get; }
        public string DisplayName { get; }
        public ItemCategory Category { get; }
        public float UnitWeightKg { get; }
        public float TotalWeightKg { get; }
        public int StackCount { get; }
        public int MaxStack { get; }
        public bool HasCondition { get; }
        public float Condition { get; }
        public float ConditionCeiling { get; }
        public float Wetness { get; }
        public int RemainingUses { get; }
        public int AmmoLoaded { get; }
        public bool TwoHanded { get; }
        public float ContainerCapacityKg { get; }
        public float ContainedWeightKg { get; }
        public bool IsClothing { get; }
        public GarmentSlot ClothingSlot { get; }
        public BodyZone Coverage { get; }
        public float Bulk { get; }
        public float InsulationDryMax { get; }
        public float InsulationEffective { get; }
        public float Windproof { get; }
        public float Waterproof { get; }
        public float BiteResistance { get; }
        public float BaseCalories { get; }
        public float EffectiveCalories { get; }
        public float Hydration { get; }
        public FoodState FoodState { get; }
        public WaterQuality WaterQuality { get; }
        public float SpoilProgress { get; }
        public float SpoilHoursAt20C { get; }
        public bool IsFrozen { get; }
        public bool IsRuined { get; }
        public IReadOnlyList<string> Tags { get; }
        public string FormattedText { get; }

        public ItemExamineReport(
            string id,
            ushort numericId,
            string displayName,
            ItemCategory category,
            float unitWeightKg,
            float totalWeightKg,
            int stackCount,
            int maxStack,
            bool hasCondition,
            float condition,
            float conditionCeiling,
            float wetness,
            int remainingUses,
            int ammoLoaded,
            bool twoHanded,
            float containerCapacityKg,
            float containedWeightKg,
            bool isClothing,
            GarmentSlot clothingSlot,
            BodyZone coverage,
            float bulk,
            float insulationDryMax,
            float insulationEffective,
            float windproof,
            float waterproof,
            float biteResistance,
            float baseCalories,
            float effectiveCalories,
            float hydration,
            FoodState foodState,
            WaterQuality waterQuality,
            float spoilProgress,
            float spoilHoursAt20C,
            bool isFrozen,
            bool isRuined,
            IReadOnlyList<string> tags,
            string formattedText)
        {
            Id = id;
            NumericId = numericId;
            DisplayName = displayName;
            Category = category;
            UnitWeightKg = unitWeightKg;
            TotalWeightKg = totalWeightKg;
            StackCount = stackCount;
            MaxStack = maxStack;
            HasCondition = hasCondition;
            Condition = condition;
            ConditionCeiling = conditionCeiling;
            Wetness = wetness;
            RemainingUses = remainingUses;
            AmmoLoaded = ammoLoaded;
            TwoHanded = twoHanded;
            ContainerCapacityKg = containerCapacityKg;
            ContainedWeightKg = containedWeightKg;
            IsClothing = isClothing;
            ClothingSlot = clothingSlot;
            Coverage = coverage;
            Bulk = bulk;
            InsulationDryMax = insulationDryMax;
            InsulationEffective = insulationEffective;
            Windproof = windproof;
            Waterproof = waterproof;
            BiteResistance = biteResistance;
            BaseCalories = baseCalories;
            EffectiveCalories = effectiveCalories;
            Hydration = hydration;
            FoodState = foodState;
            WaterQuality = waterQuality;
            SpoilProgress = spoilProgress;
            SpoilHoursAt20C = spoilHoursAt20C;
            IsFrozen = isFrozen;
            IsRuined = isRuined;
            Tags = tags;
            FormattedText = formattedText;
        }
    }

    /// <summary>
    /// Exposes the exact simulation numbers of any <see cref="ItemInstance"/> without hidden stats
    /// (docs/06-items-crafting-progression.md, 6.1).
    /// <para>
    /// While the condition card uses words for the character's own body (docs/08, 8.5), holding an
    /// object up to inspect it deliberately reveals real numbers — insulation 0.21, waterproofing
    /// 0.80, weight 1.40 kg — so packing and layering decisions are genuine trade-offs rather than
    /// guesswork.
    /// </para>
    /// </summary>
    public static class ItemExamine
    {
        /// <summary>Builds a complete numeric examine report for <paramref name="item"/>.</summary>
        public static ItemExamineReport Inspect(ItemInstance item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            var spec = item.Spec;
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder(256);

            sb.Append(spec.DisplayName);
            if (item.StackCount > 1)
            {
                sb.Append(" x").Append(item.StackCount.ToString(inv));
            }

            if (item.IsRuined)
            {
                sb.Append(" [RUINED]");
            }

            sb.AppendLine();
            sb.Append("Category: ").Append(spec.Category).Append(" | Weight: ")
                .Append(item.TotalWeightKg.ToString("F2", inv)).AppendLine(" kg");

            if (spec.HasCondition)
            {
                sb.Append("Condition: ").Append((item.Condition * 100f).ToString("F0", inv))
                    .Append("% / Ceiling: ").Append((item.ConditionCeiling * 100f).ToString("F0", inv))
                    .AppendLine("%");
            }

            if (item.Wetness > 0.001f || spec.IsClothing || spec.IsContainer)
            {
                sb.Append("Wetness: ").Append((item.Wetness * 100f).ToString("F0", inv)).AppendLine("%");
            }

            if (spec.IsClothing)
            {
                sb.Append("Slot: ").Append(spec.ClothingSlot)
                    .Append(" | Coverage: ").Append(spec.Coverage)
                    .Append(" | Bulk: ").Append(spec.Bulk.ToString("F2", inv)).AppendLine();
                sb.Append("Insulation: ").Append(item.EffectiveMaxInsulation.ToString("F2", inv))
                    .Append(" dry (").Append(item.EffectiveInsulation.ToString("F2", inv)).Append(" now)")
                    .Append(" | Windproof: ").Append(item.EffectiveWindproof.ToString("F2", inv))
                    .Append(" | Waterproof: ").Append(item.EffectiveWaterproof.ToString("F2", inv))
                    .Append(" | Bite Resistance: ").Append(item.EffectiveBiteResistance.ToString("F2", inv))
                    .AppendLine();
            }

            if (spec.IsContainer)
            {
                sb.Append("Capacity: ").Append(item.ContainedWeightKg.ToString("F2", inv))
                    .Append(" / ").Append(spec.ContainerCapacityKg.ToString("F1", inv)).AppendLine(" kg");
            }

            if (spec.Category == ItemCategory.Food || spec.Calories > 0f)
            {
                sb.Append("State: ").Append(item.FoodState)
                    .Append(" | Calories: ").Append(item.EffectiveCalories.ToString("F0", inv)).Append(" kcal");
                if (spec.Hydration > 0f)
                {
                    sb.Append(" | Hydration: +").Append(spec.Hydration.ToString("F0", inv)).Append('%');
                }

                if (spec.IsPerishable)
                {
                    sb.Append(" | Spoil: ").Append((item.SpoilProgress * 100f).ToString("F0", inv)).Append('%');
                }

                sb.AppendLine();
            }
            else if (spec.Category == ItemCategory.Drink || spec.Hydration > 0f)
            {
                sb.Append("Water Quality: ").Append(item.WaterQuality)
                    .Append(" | Hydration: +").Append(spec.Hydration.ToString("F0", inv)).AppendLine("%");
            }

            if (item.RemainingUses > 0 || spec.MaxUses > 0)
            {
                sb.Append("Uses: ").Append(item.RemainingUses.ToString(inv))
                    .Append('/').Append(spec.MaxUses.ToString(inv)).AppendLine();
            }

            if (spec.HasTag(ItemTags.Firearm))
            {
                sb.Append("Loaded: ").Append(item.AmmoLoaded.ToString(inv)).AppendLine();
            }

            if (spec.TwoHanded)
            {
                sb.AppendLine("Two-handed");
            }

            if (spec.Tags.Count > 0)
            {
                sb.Append("Tags: ").AppendLine(string.Join(", ", spec.Tags));
            }

            return new ItemExamineReport(
                id: spec.Id,
                numericId: spec.NumericId,
                displayName: spec.DisplayName,
                category: spec.Category,
                unitWeightKg: spec.WeightKg,
                totalWeightKg: item.TotalWeightKg,
                stackCount: item.StackCount,
                maxStack: spec.MaxStack,
                hasCondition: spec.HasCondition,
                condition: item.Condition,
                conditionCeiling: item.ConditionCeiling,
                wetness: item.Wetness,
                remainingUses: item.RemainingUses,
                ammoLoaded: item.AmmoLoaded,
                twoHanded: spec.TwoHanded,
                containerCapacityKg: spec.ContainerCapacityKg,
                containedWeightKg: item.ContainedWeightKg,
                isClothing: spec.IsClothing,
                clothingSlot: spec.ClothingSlot,
                coverage: spec.Coverage,
                bulk: spec.Bulk,
                insulationDryMax: item.EffectiveMaxInsulation,
                insulationEffective: item.EffectiveInsulation,
                windproof: item.EffectiveWindproof,
                waterproof: item.EffectiveWaterproof,
                biteResistance: item.EffectiveBiteResistance,
                baseCalories: spec.Calories,
                effectiveCalories: item.EffectiveCalories,
                hydration: spec.Hydration,
                foodState: item.FoodState,
                waterQuality: item.WaterQuality,
                spoilProgress: item.SpoilProgress,
                spoilHoursAt20C: spec.SpoilHours,
                isFrozen: item.IsFrozen,
                isRuined: item.IsRuined,
                tags: spec.Tags,
                formattedText: sb.ToString());
        }
    }
}
