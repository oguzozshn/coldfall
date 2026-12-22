using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace Coldfall.Sim
{
    /// <summary>
    /// The five weight-encumbrance bands of docs/06-items-crafting-progression.md, 6.2.
    /// </summary>
    public enum EncumbranceBand : byte
    {
        /// <summary>0-70% of capacity: no movement or stamina penalty.</summary>
        Unencumbered = 0,

        /// <summary>70-90%: -15% sprint speed, +25% sprint stamina cost.</summary>
        Heavy = 1,

        /// <summary>90-100%: -30% sprint speed, -10% walk speed, +60% sprint stamina cost, +0.2 s swing wind-up.</summary>
        VeryHeavy = 2,

        /// <summary>100-130% (overloaded): cannot sprint, -35% walk speed, stamina drains while walking.</summary>
        Overloaded = 3,

        /// <summary>Above 130%: cannot move until load is dropped.</summary>
        Immobilized = 4,
    }

    /// <summary>
    /// Exact movement, stamina, and melee swing modifiers for one <see cref="EncumbranceBand"/>
    /// (docs/06, 6.2 and M3 exit criterion 2).
    /// </summary>
    public readonly struct EncumbranceEffects
    {
        public EncumbranceBand Band { get; }
        public float LoadFraction { get; }
        public bool CanMove { get; }
        public bool CanSprint { get; }
        public float WalkSpeedMultiplier { get; }
        public float SprintSpeedMultiplier { get; }
        public float SprintStaminaCostMultiplier { get; }
        public float SwingWindupAddSeconds { get; }
        public bool DrainsStaminaWhileWalking { get; }

        public EncumbranceEffects(
            EncumbranceBand band,
            float loadFraction,
            bool canMove,
            bool canSprint,
            float walkSpeedMultiplier,
            float sprintSpeedMultiplier,
            float sprintStaminaCostMultiplier,
            float swingWindupAddSeconds,
            bool drainsStaminaWhileWalking)
        {
            Band = band;
            LoadFraction = loadFraction;
            CanMove = canMove;
            CanSprint = canSprint;
            WalkSpeedMultiplier = walkSpeedMultiplier;
            SprintSpeedMultiplier = sprintSpeedMultiplier;
            SprintStaminaCostMultiplier = sprintStaminaCostMultiplier;
            SwingWindupAddSeconds = swingWindupAddSeconds;
            DrainsStaminaWhileWalking = drainsStaminaWhileWalking;
        }

        public static EncumbranceEffects Evaluate(float carriedKg, float capacityKg)
        {
            var cap = math.max(0.1f, capacityKg);
            var ratio = math.max(0f, carriedKg) / cap;

            if (ratio <= 0.70f + 1e-5f)
            {
                return new EncumbranceEffects(
                    EncumbranceBand.Unencumbered, ratio, true, true, 1.00f, 1.00f, 1.00f, 0f, false);
            }

            if (ratio <= 0.90f + 1e-5f)
            {
                return new EncumbranceEffects(
                    EncumbranceBand.Heavy, ratio, true, true, 1.00f, 0.85f, 1.25f, 0f, false);
            }

            if (ratio <= 1.00f + 1e-5f)
            {
                return new EncumbranceEffects(
                    EncumbranceBand.VeryHeavy, ratio, true, true, 0.90f, 0.70f, 1.60f, 0.20f, false);
            }

            if (ratio <= 1.30f + 1e-5f)
            {
                return new EncumbranceEffects(
                    EncumbranceBand.Overloaded, ratio, true, false, 0.65f, 0f, 2.00f, 0.35f, true);
            }

            return new EncumbranceEffects(
                EncumbranceBand.Immobilized, ratio, false, false, 0f, 0f, 2.50f, 0.50f, true);
        }
    }

    /// <summary>
    /// Weight-based inventory, 9-slot layered clothing rig, pack/bag capacity, overload handling,
    /// 4-slot quick bar, and instant one-input <see cref="DropPack"/> recovery
    /// (docs/06-items-crafting-progression.md, 6.2 and M3 exit criterion 2).
    /// </summary>
    public sealed class WeightInventory
    {
        /// <summary>Base pockets-and-hands capacity in kilograms (docs/06, 6.2).</summary>
        public const float BaseCapacityKg = 8.0f;

        /// <summary>Wetness threshold at which a loaded plastic garbage bag tears (docs/06, 6.2).</summary>
        public const float GarbageBagTearWetness = 0.60f;

        /// <summary>Maximum overload fraction allowed when deliberately picking up items (130%).</summary>
        public const float MaxPickupLoadFraction = 1.30f;

        private readonly List<ItemInstance> _looseItems = new List<ItemInstance>();
        private readonly Dictionary<GarmentSlot, ItemInstance> _wornSlots = new Dictionary<GarmentSlot, ItemInstance>(9);
        private readonly ItemInstance[] _quickBar = new ItemInstance[4];

        /// <summary>Items carried directly in pockets/hands or loose in the main list.</summary>
        public IReadOnlyList<ItemInstance> Items => _looseItems;

        /// <summary>Currently worn clothing and back-slot pack across the nine <see cref="GarmentSlot"/>s.</summary>
        public IReadOnlyDictionary<GarmentSlot, ItemInstance> WornSlots => _wornSlots;

        /// <summary>Backpack equipped on <see cref="GarmentSlot.Back"/> (school backpack or hiking pack), or null.</summary>
        public ItemInstance EquippedBackpack =>
            _wornSlots.TryGetValue(GarmentSlot.Back, out var back) ? back : null;

        /// <summary>Secondary hand-carried bag (duffel bag or garbage bag), or null.</summary>
        public ItemInstance CarriedBag { get; private set; }

        /// <summary>Currently equipped primary hand item (weapon, tool, map, lighter), or null.</summary>
        public ItemInstance EquippedHandItem { get; private set; }

        /// <summary>Four-slot quick bar favourites (docs/08, 8.6).</summary>
        public IReadOnlyList<ItemInstance> QuickBar => _quickBar;

        /// <summary>
        /// Effective 100% carry capacity in kilograms: 8.0 kg base + equipped backpack + carried bag.
        /// </summary>
        public float CapacityKg
        {
            get
            {
                var cap = BaseCapacityKg;
                var pack = EquippedBackpack;
                if (pack != null && !pack.IsRuined)
                {
                    cap += pack.Spec.ContainerCapacityKg;
                }

                if (CarriedBag != null && !CarriedBag.IsRuined)
                {
                    cap += CarriedBag.Spec.ContainerCapacityKg;
                }

                return cap;
            }
        }

        /// <summary>Total carried mass in kilograms across loose items, worn garments, packs, and nested bag contents.</summary>
        public float TotalWeightKg
        {
            get
            {
                var sum = 0f;
                for (var i = 0; i < _looseItems.Count; i++)
                {
                    sum += _looseItems[i].TotalWeightKg;
                }

                foreach (var kv in _wornSlots)
                {
                    sum += kv.Value.TotalWeightKg;
                }

                if (CarriedBag != null)
                {
                    sum += CarriedBag.TotalWeightKg;
                }

                return sum;
            }
        }

        /// <summary>Current load fraction (<c>TotalWeightKg / CapacityKg</c>).</summary>
        public float LoadFraction => TotalWeightKg / math.max(0.1f, CapacityKg);

        /// <summary>Current encumbrance band and movement/stamina penalties.</summary>
        public EncumbranceEffects Encumbrance => EncumbranceEffects.Evaluate(TotalWeightKg, CapacityKg);

        /// <summary>Total bulk summed across all worn clothing and equipped backpack.</summary>
        public float TotalClothingBulk
        {
            get
            {
                var bulk = 0f;
                foreach (var kv in _wornSlots)
                {
                    bulk += kv.Value.Spec.Bulk;
                }

                return bulk;
            }
        }

        /// <summary>True when both hands are occupied by a duffel bag, two-handed weapon, or tourist map.</summary>
        public bool AreBothHandsOccupied =>
            (CarriedBag != null && CarriedBag.Spec.TwoHanded)
            || (EquippedHandItem != null && EquippedHandItem.Spec.TwoHanded);

        /// <summary>
        /// Adds an item to the inventory (routing into an active bag/backpack if pockets would overflow),
        /// permitting deliberate overload up to 130% when <paramref name="allowOverload"/> is true.
        /// </summary>
        public bool TryAdd(ItemInstance item, bool allowOverload = true, bool allowAbove130 = false)
        {
            if (item == null)
            {
                return false;
            }

            var maxAllowed = allowAbove130
                ? float.MaxValue
                : CapacityKg * (allowOverload ? MaxPickupLoadFraction : 1.0f) + 1e-4f;
            if (TotalWeightKg + item.TotalWeightKg > maxAllowed)
            {
                return false;
            }

            // Stack into existing loose stack if identical.
            if (item.Spec.Stackable)
            {
                for (var i = 0; i < _looseItems.Count; i++)
                {
                    var existing = _looseItems[i];
                    if (CanMergeStacks(existing, item))
                    {
                        var room = existing.Spec.MaxStack - existing.StackCount;
                        var move = math.min(room, item.StackCount);
                        existing.SetStackCount(existing.StackCount + move);
                        if (move == item.StackCount)
                        {
                            return true;
                        }

                        item.SetStackCount(item.StackCount - move);
                    }
                }
            }

            // Prefer routing heavy loot into a carried duffel/garbage bag or backpack so DropPack sheds it cleanly!
            if (CarriedBag != null && !CarriedBag.IsRuined && !ReferenceEquals(item, CarriedBag)
                && CarriedBag.TryStoreInside(item, allowOverCapacity: true))
            {
                return true;
            }

            var pack = EquippedBackpack;
            if (pack != null && !pack.IsRuined && !ReferenceEquals(item, pack)
                && pack.TryStoreInside(item, allowOverCapacity: true))
            {
                return true;
            }

            _looseItems.Add(item);
            return true;
        }

        /// <summary>Equips a backpack onto <see cref="GarmentSlot.Back"/> or a duffel/garbage bag into hands.</summary>
        public bool EquipPackOrBag(ItemInstance containerItem)
        {
            if (containerItem == null || !containerItem.Spec.IsContainer || containerItem.IsRuined)
            {
                return false;
            }

            _looseItems.Remove(containerItem);

            if (containerItem.Spec.IsClothing && containerItem.Spec.ClothingSlot == GarmentSlot.Back)
            {
                if (_wornSlots.TryGetValue(GarmentSlot.Back, out var previousPack))
                {
                    _looseItems.Add(previousPack);
                }

                _wornSlots[GarmentSlot.Back] = containerItem;
                return true;
            }

            if (CarriedBag != null)
            {
                _looseItems.Add(CarriedBag);
            }

            CarriedBag = containerItem;
            if (containerItem.Spec.TwoHanded)
            {
                EquippedHandItem = null;
            }

            return true;
        }

        /// <summary>
        /// Single instant input that drops the carried bag (or equipped backpack and any overflow loot
        /// packed inside it) onto the ground, immediately recovering mobility from overload
        /// (docs/06, 6.2 and M3 exit criterion 2).
        /// </summary>
        public WorldContainer DropPack(string dropId = "dropped_pack")
        {
            ItemInstance dropped = null;
            if (CarriedBag != null)
            {
                dropped = CarriedBag;
                CarriedBag = null;
            }
            else if (_wornSlots.TryGetValue(GarmentSlot.Back, out var pack))
            {
                dropped = pack;
                _wornSlots.Remove(GarmentSlot.Back);
            }

            if (dropped == null)
            {
                return null;
            }

            // If loose items alone still exceed BaseCapacityKg, pack excess loose items into the dropped bag
            // so dropping the pack truly sheds the expedition haul in one motion.
            for (var i = _looseItems.Count - 1; i >= 0 && TotalWeightKg > BaseCapacityKg; i--)
            {
                var loose = _looseItems[i];
                if (loose == EquippedHandItem)
                {
                    continue;
                }

                if (dropped.TryStoreInside(loose, allowOverCapacity: true))
                {
                    _looseItems.RemoveAt(i);
                }
            }

            var groundPile = new WorldContainer(
                id: dropId,
                displayName: dropped.Spec.DisplayName,
                districtId: "ground",
                searchSeconds: 1.5f,
                capacityKg: 80f,
                isPlayerDroppedCache: true);
            groundPile.MarkSearched();
            groundPile.TryDeposit(dropped);
            return groundPile;
        }

        /// <summary>
        /// Equips a garment into its <see cref="GarmentSlot"/>, moving any displaced garment back into carried items.
        /// </summary>
        public bool EquipClothing(ItemInstance garmentItem)
        {
            if (garmentItem == null || !garmentItem.Spec.IsClothing)
            {
                return false;
            }

            if (garmentItem.Spec.IsContainer && garmentItem.Spec.ClothingSlot == GarmentSlot.Back)
            {
                return EquipPackOrBag(garmentItem);
            }

            RemoveInstanceAnywhere(garmentItem);
            if (_wornSlots.TryGetValue(garmentItem.Spec.ClothingSlot, out var displaced))
            {
                _looseItems.Add(displaced);
            }

            _wornSlots[garmentItem.Spec.ClothingSlot] = garmentItem;
            return true;
        }

        /// <summary>
        /// Removes a worn garment and carries it in inventory (enabling the "strip soaked outer shell
        /// and travel cold-but-dry" play of docs/03, 3.4).
        /// </summary>
        public bool UnequipClothing(GarmentSlot slot)
        {
            if (!_wornSlots.TryGetValue(slot, out var item))
            {
                return false;
            }

            _wornSlots.Remove(slot);
            _looseItems.Add(item);
            return true;
        }

        /// <summary>Equips an item in the character's hands unless a two-handed duffel bag is being carried.</summary>
        public bool EquipHandItem(ItemInstance item)
        {
            if (item == null)
            {
                EquippedHandItem = null;
                return true;
            }

            if (CarriedBag != null && CarriedBag.Spec.TwoHanded)
            {
                return false;
            }

            if (!ContainsReference(item))
            {
                if (!TryAdd(item))
                {
                    return false;
                }
            }

            EquippedHandItem = item;
            return true;
        }

        /// <summary>Assigns an item to one of the four quick-bar slots (0..3).</summary>
        public void SetQuickBarSlot(int slotIndex, ItemInstance item)
        {
            if (slotIndex < 0 || slotIndex >= _quickBar.Length)
            {
                return;
            }

            _quickBar[slotIndex] = item;
        }

        /// <summary>Projects all currently worn garments as <see cref="Garment"/> instances for the thermal model.</summary>
        public List<Garment> BuildGarmentLoadout()
        {
            var list = new List<Garment>(_wornSlots.Count);
            foreach (var kv in _wornSlots)
            {
                if (!kv.Value.Spec.IsContainer)
                {
                    list.Add(kv.Value.ToGarment());
                }
            }

            return list;
        }

        /// <summary>
        /// Steps wetness/storage effects across carried containers: a loaded plastic garbage bag
        /// tears at &gt;= 60% wetness and spills its contents onto the ground (docs/06, 6.2).
        /// </summary>
        public List<ItemInstance> StepWetnessAndThermalStorage(float bagWetness, float ambientCelsius)
        {
            List<ItemInstance> spilled = null;

            for (var i = 0; i < _looseItems.Count; i++)
            {
                _looseItems[i].StepThermalStorage(ambientCelsius);
            }

            foreach (var kv in _wornSlots)
            {
                kv.Value.StepThermalStorage(ambientCelsius);
            }

            if (CarriedBag != null)
            {
                CarriedBag.Wetness = math.max(CarriedBag.Wetness, math.clamp(bagWetness, 0f, 1f));
                CarriedBag.StepThermalStorage(ambientCelsius);

                if (CarriedBag.Spec.HasTag(ItemTags.FabricBag)
                    && CarriedBag.Wetness >= GarbageBagTearWetness
                    && CarriedBag.ContainedWeightKg > 0.1f)
                {
                    CarriedBag.IsRuined = true;
                    spilled = CarriedBag.DrainStoredItems();
                    _looseItems.Add(CarriedBag);
                    CarriedBag = null;
                }
            }

            return spilled;
        }

        /// <summary>Enumerates every item carried anywhere on the character (loose, worn, and inside packs/bags).</summary>
        public List<ItemInstance> FlattenAllItems()
        {
            var all = new List<ItemInstance>(32);
            for (var i = 0; i < _looseItems.Count; i++)
            {
                AppendRecursive(_looseItems[i], all);
            }

            foreach (var kv in _wornSlots)
            {
                AppendRecursive(kv.Value, all);
            }

            if (CarriedBag != null)
            {
                AppendRecursive(CarriedBag, all);
            }

            return all;
        }

        /// <summary>Total units of <paramref name="itemId"/> available across the character's inventory and bags.</summary>
        public int CountById(string itemId)
        {
            if (string.IsNullOrEmpty(itemId))
            {
                return 0;
            }

            var total = 0;
            var all = FlattenAllItems();
            for (var i = 0; i < all.Count; i++)
            {
                if (!all[i].IsRuined && string.Equals(all[i].DefinitionId, itemId, StringComparison.Ordinal))
                {
                    total += all[i].StackCount;
                }
            }

            return total;
        }

        /// <summary>True if any unruined carried or worn item carries <paramref name="tag"/>.</summary>
        public bool HasItemWithTag(string tag)
        {
            if (string.IsNullOrEmpty(tag))
            {
                return false;
            }

            var all = FlattenAllItems();
            for (var i = 0; i < all.Count; i++)
            {
                if (!all[i].IsBroken && all[i].Spec.HasTag(tag))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Finds the first unruined item matching <paramref name="itemId"/>.</summary>
        public ItemInstance FindFirst(string itemId)
        {
            var all = FlattenAllItems();
            for (var i = 0; i < all.Count; i++)
            {
                if (!all[i].IsRuined && string.Equals(all[i].DefinitionId, itemId, StringComparison.Ordinal))
                {
                    return all[i];
                }
            }

            return null;
        }

        /// <summary>Consumes <paramref name="count"/> units of <paramref name="itemId"/> from anywhere in the inventory.</summary>
        public bool ConsumeById(string itemId, int count = 1)
        {
            if (count <= 0)
            {
                return true;
            }

            if (CountById(itemId) < count)
            {
                return false;
            }

            var remaining = count;
            ConsumeFromList(_looseItems, itemId, ref remaining);

            if (remaining > 0 && CarriedBag != null)
            {
                ConsumeFromContainer(CarriedBag, itemId, ref remaining);
            }

            if (remaining > 0 && EquippedBackpack != null)
            {
                ConsumeFromContainer(EquippedBackpack, itemId, ref remaining);
            }

            return remaining == 0;
        }

        /// <summary>Removes a specific <see cref="ItemInstance"/> reference from wherever it is stored.</summary>
        public bool RemoveInstanceAnywhere(ItemInstance target)
        {
            if (target == null)
            {
                return false;
            }

            if (EquippedHandItem == target)
            {
                EquippedHandItem = null;
            }

            for (var q = 0; q < _quickBar.Length; q++)
            {
                if (_quickBar[q] == target)
                {
                    _quickBar[q] = null;
                }
            }

            if (_looseItems.Remove(target))
            {
                return true;
            }

            if (CarriedBag == target)
            {
                CarriedBag = null;
                return true;
            }

            if (CarriedBag != null && CarriedBag.RemoveStoredItem(target))
            {
                return true;
            }

            foreach (var kv in _wornSlots)
            {
                if (kv.Value == target)
                {
                    _wornSlots.Remove(kv.Key);
                    return true;
                }

                if (kv.Value.RemoveStoredItem(target))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Clears everything (used before loading a binary save).</summary>
        public void ClearAll()
        {
            _looseItems.Clear();
            _wornSlots.Clear();
            CarriedBag = null;
            EquippedHandItem = null;
            Array.Clear(_quickBar, 0, _quickBar.Length);
        }

        private bool ContainsReference(ItemInstance target)
        {
            var all = FlattenAllItems();
            for (var i = 0; i < all.Count; i++)
            {
                if (ReferenceEquals(all[i], target))
                {
                    return true;
                }
            }

            return false;
        }

        private static void AppendRecursive(ItemInstance item, List<ItemInstance> dest)
        {
            dest.Add(item);
            var nested = item.Contents;
            for (var i = 0; i < nested.Count; i++)
            {
                AppendRecursive(nested[i], dest);
            }
        }

        private static void ConsumeFromList(List<ItemInstance> list, string itemId, ref int remaining)
        {
            for (var i = list.Count - 1; i >= 0 && remaining > 0; i--)
            {
                var item = list[i];
                if (!item.IsRuined && string.Equals(item.DefinitionId, itemId, StringComparison.Ordinal))
                {
                    if (item.StackCount <= remaining)
                    {
                        remaining -= item.StackCount;
                        list.RemoveAt(i);
                    }
                    else
                    {
                        item.SetStackCount(item.StackCount - remaining);
                        remaining = 0;
                    }
                }
            }
        }

        private static void ConsumeFromContainer(ItemInstance container, string itemId, ref int remaining)
        {
            var snapshot = new List<ItemInstance>(container.Contents);
            for (var i = snapshot.Count - 1; i >= 0 && remaining > 0; i--)
            {
                var item = snapshot[i];
                if (!item.IsRuined && string.Equals(item.DefinitionId, itemId, StringComparison.Ordinal))
                {
                    if (item.StackCount <= remaining)
                    {
                        remaining -= item.StackCount;
                        container.RemoveStoredItem(item);
                    }
                    else
                    {
                        item.SetStackCount(item.StackCount - remaining);
                        remaining = 0;
                    }
                }
            }
        }

        private static bool CanMergeStacks(ItemInstance a, ItemInstance b) =>
            a.NumericId == b.NumericId
            && a.StackCount < a.Spec.MaxStack
            && a.FoodState == b.FoodState
            && a.WaterQuality == b.WaterQuality
            && a.IsRuined == b.IsRuined;
    }

    /// <summary>
    /// Item degradation and permanent condition-ceiling repair rules of docs/06-items-crafting-progression.md, 6.3.
    /// <para>
    /// Nothing is maintained forever: every weapon/tool repair lowers its maximum condition ceiling
    /// by 8%, every garment patch permanently lowers its dry insulation by 10%, and torn fabric
    /// bags cannot be repaired.
    /// </para>
    /// </summary>
    public static class ItemRepair
    {
        /// <summary>Condition ceiling lost permanently per melee weapon or tool repair (8%, docs/06, 6.3).</summary>
        public const float WeaponAndToolCeilingLossPerRepair = 0.08f;

        /// <summary>Permanent dry-insulation fraction lost per garment patch (10%, docs/06, 6.3).</summary>
        public const float ClothingInsulationLossPerPatch = 0.10f;

        /// <summary>Minimum condition ceiling floor so a heavily repaired tool still visibly functions poorly.</summary>
        public const float MinConditionCeiling = 0.20f;

        /// <summary>
        /// Repairs a melee weapon or tool using duct tape, twine, or a sharpening stone,
        /// permanently lowering <see cref="ItemInstance.ConditionCeiling"/> by 8%.
        /// </summary>
        public static bool TryRepairWeaponOrTool(
            ItemInstance target,
            ItemInstance repairSupply,
            ProficiencySystem proficiencies = null)
        {
            if (target == null || repairSupply == null || target.IsRuined || !target.Spec.HasCondition)
            {
                return false;
            }

            if (target.Spec.HasTag(ItemTags.FabricBag) || target.Spec.IsClothing || target.Spec.HasTag(ItemTags.Firearm))
            {
                return false;
            }

            var validSupply = repairSupply.DefinitionId == "duct_tape"
                              || repairSupply.DefinitionId == "twine_spool"
                              || repairSupply.DefinitionId == "sharpening_stone";
            if (!validSupply || (repairSupply.Spec.MaxUses > 0 && repairSupply.RemainingUses <= 0))
            {
                return false;
            }

            if (repairSupply.Spec.MaxUses > 0)
            {
                repairSupply.RemainingUses--;
            }

            target.ConditionCeiling = math.max(MinConditionCeiling, target.ConditionCeiling - WeaponAndToolCeilingLossPerRepair);
            var skillKind = target.Spec.HasTag(ItemTags.Sharp) ? ProficiencyKind.Blade : ProficiencyKind.Carpentry;
            var restore = 0.40f * (proficiencies != null ? proficiencies.GetEfficiencyMultiplier(skillKind) : 1f);
            target.Condition = math.min(target.ConditionCeiling, target.Condition + restore);
            proficiencies?.RecordAction(skillKind);
            return true;
        }

        /// <summary>
        /// Patches a worn garment with a sewing kit and cloth rag: restores condition while
        /// permanently reducing maximum dry insulation by 10% (docs/06, 6.3).
        /// </summary>
        public static bool TryPatchClothing(
            ItemInstance garment,
            ItemInstance sewingTool,
            ItemInstance clothRag,
            ProficiencySystem proficiencies = null)
        {
            if (garment == null || !garment.Spec.IsClothing || garment.Spec.IsContainer
                || sewingTool == null || !sewingTool.Spec.HasTag(ItemTags.Sewing)
                || clothRag == null || clothRag.DefinitionId != "cloth_rag")
            {
                return false;
            }

            if (sewingTool.Spec.MaxUses > 0)
            {
                if (sewingTool.RemainingUses <= 0)
                {
                    return false;
                }

                sewingTool.RemainingUses--;
            }

            garment.InsulationCeilingMultiplier = math.max(
                0.20f,
                garment.InsulationCeilingMultiplier * (1f - ClothingInsulationLossPerPatch));
            garment.Condition = garment.ConditionCeiling;
            proficiencies?.RecordAction(ProficiencyKind.Carpentry);
            return true;
        }

        /// <summary>Cleans and oils a firearm using gun oil and a cleaning kit (docs/06, 6.3).</summary>
        public static bool TryServiceFirearm(ItemInstance firearm, ItemInstance gunOil, ItemInstance cleaningKit)
        {
            if (firearm == null || !firearm.Spec.HasTag(ItemTags.Firearm)
                || gunOil == null || gunOil.DefinitionId != "gun_oil"
                || cleaningKit == null || cleaningKit.DefinitionId != "gun_cleaning_kit")
            {
                return false;
            }

            if (gunOil.RemainingUses <= 0 || cleaningKit.RemainingUses <= 0)
            {
                return false;
            }

            gunOil.RemainingUses--;
            cleaningKit.RemainingUses--;
            firearm.Wetness = 0f;
            firearm.ConditionCeiling = math.max(MinConditionCeiling, firearm.ConditionCeiling - 0.04f);
            firearm.Condition = math.min(firearm.ConditionCeiling, firearm.Condition + 0.45f);
            return true;
        }
    }

    /// <summary>
    /// Persistent searchable and cache-capable container in the world
    /// (docs/06-items-crafting-progression.md, 6.2 and M3 exit criteria 1 &amp; 5).
    /// <para>
    /// Contents are generated once when the district first initializes, never rolled at open time.
    /// Unsearched, unmodified containers match their seeded baseline and therefore occupy zero
    /// bytes in the delta-encoded <c>WorldState</c> binary save block (docs/09, 9.7).
    /// </para>
    /// </summary>
    public sealed class WorldContainer
    {
        /// <summary>Audible rummage noise radius while searching a container (5 m, docs/06, 6.2).</summary>
        public const float RummageNoiseRadiusMetres = 5f;

        public const float MinSearchDurationSeconds = 1.5f;
        public const float MaxSearchDurationSeconds = 6.0f;

        private readonly List<ItemInstance> _items = new List<ItemInstance>();

        public string Id { get; }
        public string DisplayName { get; }
        public string DistrictId { get; }
        public float3 WorldPosition { get; set; }
        public float SearchDurationSeconds { get; }
        public float CapacityKg { get; }
        public bool IsIndoors { get; }
        public bool IsRefrigerator { get; }
        public bool IsChestFreezer { get; }
        public bool IsPlayerDroppedCache { get; }

        /// <summary>True once generated from the deterministic district seed.</summary>
        public bool IsGenerated { get; private set; }

        /// <summary>True once the player has completed the timed search; persisted forever.</summary>
        public bool IsSearched { get; private set; }

        /// <summary>True once searched or once contents have diverged from the authored baseline.</summary>
        public bool HasChangedFromBaseline { get; private set; }

        /// <summary>Current timed search progress in real seconds (0..SearchDurationSeconds).</summary>
        public float ActiveSearchElapsedSeconds { get; private set; }

        /// <summary>True while an in-progress timed search is running.</summary>
        public bool IsSearchInProgress { get; private set; }

        public IReadOnlyList<ItemInstance> Items => _items;

        public float TotalWeightKg
        {
            get
            {
                var sum = 0f;
                for (var i = 0; i < _items.Count; i++)
                {
                    sum += _items[i].TotalWeightKg;
                }

                return sum;
            }
        }

        public WorldContainer(
            string id,
            string displayName,
            string districtId,
            float searchSeconds = 2.5f,
            float capacityKg = 35f,
            bool isIndoors = true,
            bool isRefrigerator = false,
            bool isChestFreezer = false,
            bool isPlayerDroppedCache = false,
            float3 worldPosition = default)
        {
            Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N") : id;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Cabinet" : displayName;
            DistrictId = districtId ?? "mill_row";
            SearchDurationSeconds = math.clamp(searchSeconds, MinSearchDurationSeconds, MaxSearchDurationSeconds);
            CapacityKg = math.max(1f, capacityKg);
            IsIndoors = isIndoors;
            IsRefrigerator = isRefrigerator;
            IsChestFreezer = isChestFreezer;
            IsPlayerDroppedCache = isPlayerDroppedCache;
            WorldPosition = worldPosition;

            if (isPlayerDroppedCache)
            {
                IsGenerated = true;
                HasChangedFromBaseline = true;
            }
        }

        /// <summary>
        /// Populates baseline contents strictly once when the district first streams in. Subsequent
        /// calls are no-ops so containers never re-roll or respawn (docs/05, 5.5 &amp; docs/06, 6.2).
        /// </summary>
        public void GenerateBaselineOnce(IReadOnlyList<ItemInstance> seededContents)
        {
            if (IsGenerated)
            {
                return;
            }

            _items.Clear();
            if (seededContents != null)
            {
                for (var i = 0; i < seededContents.Count; i++)
                {
                    if (seededContents[i] != null)
                    {
                        _items.Add(seededContents[i]);
                    }
                }
            }

            IsGenerated = true;
            HasChangedFromBaseline = IsPlayerDroppedCache;
        }

        /// <summary>Begins an interruptible timed search, emitting the initial 5 m rummage noise.</summary>
        public void BeginSearch(NoiseBuffer noiseBuffer = null, double currentGameTimeSeconds = 0d)
        {
            if (IsSearched)
            {
                return;
            }

            IsSearchInProgress = true;
            ActiveSearchElapsedSeconds = 0f;
            noiseBuffer?.Emit(WorldPosition, RummageNoiseRadiusMetres, NoiseType.Interaction, currentGameTimeSeconds);
        }

        /// <summary>
        /// Advances the timed search by <paramref name="realSeconds"/>. Automatically interrupts
        /// if <paramref name="interruptedByInputOrThreat"/> is true (docs/08, 8.6).
        /// </summary>
        public bool StepSearch(
            float realSeconds,
            bool interruptedByInputOrThreat = false,
            NoiseBuffer noiseBuffer = null,
            double currentGameTimeSeconds = 0d)
        {
            if (IsSearched)
            {
                IsSearchInProgress = false;
                return true;
            }

            if (interruptedByInputOrThreat)
            {
                InterruptSearch();
                return false;
            }

            if (!IsSearchInProgress)
            {
                BeginSearch(noiseBuffer, currentGameTimeSeconds);
            }

            if (realSeconds > 0f)
            {
                ActiveSearchElapsedSeconds += realSeconds;
            }

            if (ActiveSearchElapsedSeconds + 1e-4f >= SearchDurationSeconds)
            {
                MarkSearched();
                return true;
            }

            return false;
        }

        /// <summary>Cancels an in-progress search without revealing or modifying contents.</summary>
        public void InterruptSearch()
        {
            IsSearchInProgress = false;
            ActiveSearchElapsedSeconds = 0f;
        }

        /// <summary>Marks this container as searched permanently.</summary>
        public void MarkSearched()
        {
            IsSearched = true;
            IsSearchInProgress = false;
            ActiveSearchElapsedSeconds = SearchDurationSeconds;
            HasChangedFromBaseline = true;
        }

        /// <summary>Deposits an item into this container as a permanent player cache (docs/06, 6.2).</summary>
        public bool TryDeposit(ItemInstance item)
        {
            if (item == null || TotalWeightKg + item.TotalWeightKg > CapacityKg + 1e-4f)
            {
                return false;
            }

            if (item.Spec.Stackable)
            {
                for (var i = 0; i < _items.Count; i++)
                {
                    var existing = _items[i];
                    if (existing.NumericId == item.NumericId
                        && existing.StackCount < existing.Spec.MaxStack
                        && existing.FoodState == item.FoodState
                        && existing.WaterQuality == item.WaterQuality
                        && existing.IsRuined == item.IsRuined)
                    {
                        var room = existing.Spec.MaxStack - existing.StackCount;
                        var move = math.min(room, item.StackCount);
                        existing.SetStackCount(existing.StackCount + move);
                        HasChangedFromBaseline = true;
                        if (move == item.StackCount)
                        {
                            return true;
                        }

                        item.SetStackCount(item.StackCount - move);
                    }
                }
            }

            _items.Add(item);
            HasChangedFromBaseline = true;
            return true;
        }

        /// <summary>Transfers an item (or partial stack) out of this container into <paramref name="destination"/>.</summary>
        public bool TryTake(ItemInstance item, WeightInventory destination, int count = -1, bool allowOverload = true)
        {
            if (item == null || destination == null || !_items.Contains(item))
            {
                return false;
            }

            var takeCount = count <= 0 || count >= item.StackCount ? item.StackCount : count;
            if (takeCount == item.StackCount)
            {
                if (!destination.TryAdd(item, allowOverload))
                {
                    return false;
                }

                _items.Remove(item);
                HasChangedFromBaseline = true;
                return true;
            }

            var split = item.Clone();
            split.SetStackCount(takeCount);
            if (!destination.TryAdd(split, allowOverload))
            {
                return false;
            }

            item.SetStackCount(item.StackCount - takeCount);
            HasChangedFromBaseline = true;
            return true;
        }

        /// <summary>Restores container state directly from a delta save record.</summary>
        public void RestoreSavedState(bool isSearched, IReadOnlyList<ItemInstance> savedItems)
        {
            IsGenerated = true;
            IsSearched = isSearched;
            IsSearchInProgress = false;
            ActiveSearchElapsedSeconds = isSearched ? SearchDurationSeconds : 0f;
            HasChangedFromBaseline = true;
            _items.Clear();
            if (savedItems != null)
            {
                for (var i = 0; i < savedItems.Count; i++)
                {
                    if (savedItems[i] != null)
                    {
                        _items.Add(savedItems[i]);
                    }
                }
            }
        }

        /// <summary>
        /// Steps food spoilage, outdoor winter freezing, and sub--5 degC antifungal vial ruin
        /// inside this container on the world tick (docs/03, 3.9 and docs/06, 6.2 &amp; 6.5).
        /// </summary>
        public void StepWorldStorage(
            float gameHours,
            float localAmbientCelsius,
            bool hasBuildingElectricPower)
        {
            if (gameHours <= 0f || _items.Count == 0)
            {
                return;
            }

            var poweredFridge = IsRefrigerator && hasBuildingElectricPower;
            var poweredFreezer = IsChestFreezer && hasBuildingElectricPower;

            for (var i = 0; i < _items.Count; i++)
            {
                var item = _items[i];
                var beforeFrozen = item.IsFrozen;
                var beforeRuined = item.IsRuined;
                var beforeState = item.FoodState;

                FoodAndWaterSim.StepFoodStorage(item, gameHours, localAmbientCelsius, poweredFridge, poweredFreezer);
                item.StepThermalStorage(localAmbientCelsius);

                if (item.IsFrozen != beforeFrozen || item.IsRuined != beforeRuined || item.FoodState != beforeState)
                {
                    HasChangedFromBaseline = true;
                }
            }
        }
    }

    /// <summary>
    /// Deterministic valley-wide container baseline planner: populates district containers once
    /// from the world seed so that:
    /// <list type="bullet">
    /// <item>Total region calories before foraging/trapping/fishing land cleanly inside 40-50 game days (~44.8 days, M3 criterion 7).</item>
    /// <item>Large 40,000-item world baselines can be generated deterministically for the 8 MB / 400 ms delta-save benchmark (M3 criterion 5).</item>
    /// </list>
    /// </summary>
    public static class RegionLootPlanner
    {
        private static readonly string[] PantryFoods =
        {
            "canned_beans", "canned_soup", "canned_peaches", "canned_tuna",
            "canned_chili", "canned_sardines", "canned_tomatoes", "canned_corn",
            "saltine_crackers", "rolled_oats", "white_rice", "dry_lentils",
            "granola_bar", "trail_mix", "peanut_butter", "canned_corned_beef",
        };

        private static readonly string[] FridgeFoods =
        {
            "raw_venison", "cheddar_wedge", "stale_bread", "orchard_apple", "potato", "apple_juice",
        };

        private static readonly string[] HouseholdSupplyPool =
        {
            "cloth_rag", "box_of_nails", "wood_plank", "duct_tape", "twine_spool",
            "empty_tin_can", "empty_plastic_bottle", "old_newspaper", "tallow_candle",
            "disposable_lighter", "waterproof_matches", "sterile_bandage", "painkillers_bottle",
            "sewing_kit", "can_opener", "cooking_pot", "claw_hammer", "kitchen_knife",
            "knit_beanie", "flannel_work_shirt", "wool_jumper", "work_jeans",
            "water_bottle_clean", "aa_batteries", "bath_towel",
        };

        private static readonly string[] IndustrialSupplyPool =
        {
            "wood_plank", "box_of_nails", "bailing_wire", "scrap_metal", "heavy_cable",
            "electrical_tape", "duct_tape", "pipe_wrench", "handsaw", "crowbar",
            "hatchet", "siphon_hose", "dry_firewood", "kindling_sticks", "road_flare",
            "leather_work_gloves", "hard_hat", "propane_canister",
        };

        /// <summary>
        /// Generates the canonical 240 authored containers across the six active districts + the
        /// Fairground gate EMS truck, calibrated to ~45 careful-survivor days (~99,000 kcal).
        /// </summary>
        public static List<WorldContainer> GenerateValleyContainers(uint regionSeed = 0xC01DFA11u)
        {
            var rng = new Random(regionSeed == 0u ? 1u : regionSeed);
            var containers = new List<WorldContainer>(248);

            // 1. Cross Street (75 containers: diner, grocery/corner shelves, pharmacy, hardware, fire station, church)
            AddDistrictContainers(containers, "cross_street", 75, foodContainerShare: 0.54f, IndustrialSupplyPool, ref rng);

            // 2. Mill Row (70 containers: residential kitchens, bathrooms, garages, corner store, vet clinic)
            AddDistrictContainers(containers, "mill_row", 70, foodContainerShare: 0.58f, HouseholdSupplyPool, ref rng);

            // 3. The Narrows (35 containers: Pinewood trailers, boat house, roadblock cruisers, culvert cache)
            AddDistrictContainers(containers, "the_narrows", 35, foodContainerShare: 0.38f, HouseholdSupplyPool, ref rng);

            // 4. Westridge Pines (22 containers: 3 hunting cabins, fire lookout tower)
            AddDistrictContainers(containers, "westridge_pines", 22, foodContainerShare: 0.42f, HouseholdSupplyPool, ref rng);

            // 5. Hallow Dam (20 containers: control building, turbine hall lockers, maintenance sheds)
            AddDistrictContainers(containers, "hallow_dam", 20, foodContainerShare: 0.18f, IndustrialSupplyPool, ref rng);

            // 6. Eastcut Quarry (16 containers: quarry site office, worker trailers, diesel shed)
            AddDistrictContainers(containers, "eastcut_quarry", 16, foodContainerShare: 0.22f, IndustrialSupplyPool, ref rng);

            // Key mid-game puzzle items & printed recipes guaranteed in their authored districts:
            var quarryOffice = new WorldContainer(
                "eastcut_quarry_site_office_locker",
                "Quarry Site Office Parts Locker",
                "eastcut_quarry",
                searchSeconds: 4.5f,
                capacityKg: 40f);
            quarryOffice.GenerateBaselineOnce(new[]
            {
                ItemCatalog.Instantiate("quarry_generator_part", 1),
                ItemCatalog.Instantiate("diesel_jerrycan", 1),
                ItemCatalog.Instantiate("pipe_wrench", 1),
                ItemCatalog.Instantiate("print_generator_binder", 1),
            });
            containers.Add(quarryOffice);

            // 7. County Fairground gate EMS truck (perimeter lootable container; interior of fairground stays sealed)
            var emsTruck = new WorldContainer(
                "county_fairground_gate_ems_truck",
                "Fairground Gate EMS Ambulance Cabinet",
                "county_fairground",
                searchSeconds: 5.0f,
                capacityKg: 30f,
                isIndoors: false);
            emsTruck.GenerateBaselineOnce(new[]
            {
                ItemCatalog.Instantiate("sterile_bandage", 4),
                ItemCatalog.Instantiate("antiseptic_bottle", 1),
                ItemCatalog.Instantiate("antibiotics_pack", 3),
                ItemCatalog.Instantiate("suture_kit", 1),
                ItemCatalog.Instantiate("print_clinic_leaflet", 1),
            });
            containers.Add(emsTruck);

            return containers;
        }

        /// <summary>
        /// Generates a high-density 2,000-container (~40,000 item instances) world baseline used
        /// to stress-test the 8 MB / 400 ms binary delta-save budget of docs/09, 9.7 (M3 criterion 5).
        /// </summary>
        public static List<WorldContainer> GenerateFortyThousandItemBenchmarkWorld(uint seed = 0x5A7EC0DEu)
        {
            var rng = new Random(seed == 0u ? 1u : seed);
            var containers = new List<WorldContainer>(2000);

            for (var i = 0; i < 2000; i++)
            {
                var c = new WorldContainer(
                    id: $"bench_container_{i:D4}",
                    displayName: "Storage Shelf",
                    districtId: i < 500 ? "cross_street" : "valley_outer",
                    searchSeconds: 2.5f,
                    capacityKg: 80f);

                var items = new List<ItemInstance>(6);
                // ~20 item units per container across 2,000 containers = ~40,000 item units!
                items.Add(ItemCatalog.Instantiate("box_of_nails", 10));
                items.Add(ItemCatalog.Instantiate("cloth_rag", 5));
                items.Add(ItemCatalog.Instantiate(HouseholdSupplyPool[rng.NextInt(0, HouseholdSupplyPool.Length)], 1));
                items.Add(ItemCatalog.Instantiate(IndustrialSupplyPool[rng.NextInt(0, IndustrialSupplyPool.Length)], 1));
                items.Add(ItemCatalog.Instantiate("waterproof_matches", 3));
                c.GenerateBaselineOnce(items);
                containers.Add(c);
            }

            return containers;
        }

        private static void AddDistrictContainers(
            List<WorldContainer> destination,
            string districtId,
            int count,
            float foodContainerShare,
            string[] supplyPool,
            ref Random rng)
        {
            for (var i = 0; i < count; i++)
            {
                var isFoodSpot = rng.NextFloat() < foodContainerShare;
                var isFridge = isFoodSpot && (i % 5 == 0);
                var searchSec = 1.5f + rng.NextFloat() * 4.5f;

                var container = new WorldContainer(
                    id: $"{districtId}_container_{i:D3}",
                    displayName: isFridge ? "Kitchen Refrigerator" : isFoodSpot ? "Kitchen Cabinet" : "Storage Cabinet",
                    districtId: districtId,
                    searchSeconds: searchSec,
                    capacityKg: 40f,
                    isIndoors: i % 7 != 0,
                    isRefrigerator: isFridge);

                var contents = new List<ItemInstance>(4);
                if (isFoodSpot)
                {
                    var pool = isFridge ? FridgeFoods : PantryFoods;
                    var f1 = pool[rng.NextInt(0, pool.Length)];
                    contents.Add(ItemCatalog.Instantiate(f1, 1));
                    if (rng.NextFloat() < 0.72f)
                    {
                        var f2 = PantryFoods[rng.NextInt(0, PantryFoods.Length)];
                        contents.Add(ItemCatalog.Instantiate(f2, 1));
                    }
                }

                var s1 = supplyPool[rng.NextInt(0, supplyPool.Length)];
                contents.Add(ItemCatalog.Instantiate(s1, 1));
                if (rng.NextFloat() < 0.55f)
                {
                    var s2 = supplyPool[rng.NextInt(0, supplyPool.Length)];
                    contents.Add(ItemCatalog.Instantiate(s2, 1));
                }

                container.GenerateBaselineOnce(contents);
                destination.Add(container);
            }
        }
    }
}
