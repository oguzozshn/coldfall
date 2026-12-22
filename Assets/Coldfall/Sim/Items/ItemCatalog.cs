using System;
using System.Collections.Generic;

namespace Coldfall.Sim
{
    /// <summary>
    /// Authoritative catalog of all 186 item types in the Hallow Valley vertical slice
    /// (docs/06-items-crafting-progression.md, 6.1 and docs/10-roadmap.md, M3 work: ~180 item definitions).
    /// <para>
    /// Every item has a deterministic 1-based <see cref="ItemSpec.NumericId"/> and a permanent
    /// string <see cref="ItemSpec.Id"/>. <c>ColdfallAuthoringValidator</c> materialises these into
    /// <c>Assets/Data/Items/*.asset</c> <see cref="Coldfall.Data.ItemDefinition"/> assets and checks
    /// uniqueness and recipe references at build time.
    /// </para>
    /// </summary>
    public static class ItemCatalog
    {
        private static readonly List<ItemSpec> AllList = new List<ItemSpec>(192);
        private static readonly Dictionary<string, ItemSpec> ByIdMap =
            new Dictionary<string, ItemSpec>(192, StringComparer.Ordinal);
        private static readonly Dictionary<ushort, ItemSpec> ByNumericIdMap =
            new Dictionary<ushort, ItemSpec>(192);

        static ItemCatalog()
        {
            ushort nextId = 1;
            void Add(ItemSpec spec)
            {
                if (ByIdMap.ContainsKey(spec.Id))
                {
                    throw new InvalidOperationException($"Duplicate ItemCatalog id: {spec.Id}");
                }

                AllList.Add(spec);
                ByIdMap.Add(spec.Id, spec);
                ByNumericIdMap.Add(spec.NumericId, spec);
            }

            ItemSpec S(
                string id,
                string name,
                ItemCategory cat,
                float kg,
                float bulk = 0f,
                bool stack = false,
                int maxStack = 1,
                float maxCond = 0f,
                int maxUses = 0,
                bool twoHand = false,
                string[] tags = null,
                float capKg = 0f,
                float spoilH = 0f,
                float kcal = 0f,
                float hyd = 0f,
                WaterQuality water = WaterQuality.Treated,
                bool cloth = false,
                GarmentSlot slot = GarmentSlot.TorsoOuter,
                BodyZone cov = BodyZone.None,
                float ins = 0f,
                float wind = 0f,
                float wproof = 0f,
                float bite = 0f,
                MeleeWeaponKind? melee = null,
                ProficiencyKind? manualProf = null,
                float readMin = 0f)
            {
                var spec = new ItemSpec(
                    numericId: nextId++,
                    id: id,
                    displayName: name,
                    category: cat,
                    weightKg: kg,
                    bulk: bulk,
                    stackable: stack,
                    maxStack: maxStack,
                    maxCondition: maxCond,
                    maxUses: maxUses,
                    twoHanded: twoHand,
                    tags: tags,
                    containerCapacityKg: capKg,
                    spoilHours: spoilH,
                    calories: kcal,
                    hydration: hyd,
                    defaultWaterQuality: water,
                    isClothing: cloth,
                    clothingSlot: slot,
                    coverage: cov,
                    insulation: ins,
                    windproof: wind,
                    waterproof: wproof,
                    biteResistance: bite,
                    meleeKind: melee,
                    manualProficiency: manualProf,
                    readGameMinutes: readMin);
                Add(spec);
                return spec;
            }

            // ================================================================================
            // 1. FOOD (34 items: canned, dry goods, perishables, hunted/fished, foraged, cooked)
            // ================================================================================
            S("canned_beans", "Canned Beans", ItemCategory.Food, 0.45f, kcal: 440f, hyd: 8f);
            S("canned_soup", "Canned Vegetable Soup", ItemCategory.Food, 0.42f, kcal: 290f, hyd: 22f);
            S("canned_peaches", "Canned Peaches in Syrup", ItemCategory.Food, 0.44f, kcal: 340f, hyd: 18f);
            S("canned_tuna", "Canned Tuna", ItemCategory.Food, 0.22f, kcal: 260f, hyd: 4f);
            S("canned_corned_beef", "Canned Corned Beef", ItemCategory.Food, 0.38f, kcal: 620f);
            S("canned_chili", "Canned Beef Chili", ItemCategory.Food, 0.46f, kcal: 540f, hyd: 10f);
            S("canned_sardines", "Tin of Sardines", ItemCategory.Food, 0.18f, kcal: 280f, hyd: 3f);
            S("canned_tomatoes", "Canned Plum Tomatoes", ItemCategory.Food, 0.40f, kcal: 140f, hyd: 25f);
            S("canned_corn", "Canned Sweetcorn", ItemCategory.Food, 0.38f, kcal: 240f, hyd: 12f);
            S("canned_dog_food", "Canned Dog Food", ItemCategory.Food, 0.42f, kcal: 390f, hyd: 6f);
            S("peanut_butter", "Jar of Peanut Butter", ItemCategory.Food, 0.50f, maxUses: 4, kcal: 1100f);
            S("saltine_crackers", "Box of Saltine Crackers", ItemCategory.Food, 0.25f, kcal: 480f);
            S("rolled_oats", "Bag of Rolled Oats", ItemCategory.Food, 0.55f, kcal: 820f);
            S("white_rice", "Bag of White Rice", ItemCategory.Food, 0.70f, kcal: 960f);
            S("dry_lentils", "Bag of Dry Lentils", ItemCategory.Food, 0.60f, kcal: 840f);
            S("beef_jerky", "Packet of Beef Jerky", ItemCategory.Food, 0.14f, spoilH: 720f, kcal: 360f);
            S("granola_bar", "Oat Granola Bar", ItemCategory.Food, 0.08f, stack: true, maxStack: 6, kcal: 220f);
            S("chocolate_bar", "Dark Chocolate Bar", ItemCategory.Food, 0.10f, stack: true, maxStack: 5, kcal: 460f);
            S("trail_mix", "Pouch of Trail Mix", ItemCategory.Food, 0.20f, kcal: 560f);
            S("hard_candy", "Roll of Hard Candy", ItemCategory.Food, 0.06f, stack: true, maxStack: 8, kcal: 140f);
            S("flour_bag", "Paper Sack of Flour", ItemCategory.Food, 0.90f, kcal: 1150f);
            S("lard_tub", "Tub of Cooking Lard", ItemCategory.Food, 0.45f, spoilH: 600f, kcal: 1350f);
            S("honey_jar", "Jar of Clover Honey", ItemCategory.Food, 0.35f, kcal: 780f);
            S("raw_venison", "Raw Venison Cut", ItemCategory.Food, 0.65f, spoilH: 36f, kcal: 720f);
            S("raw_rabbit", "Raw Rabbit Meat", ItemCategory.Food, 0.48f, spoilH: 30f, kcal: 510f);
            S("raw_trout", "Raw Lake Trout", ItemCategory.Food, 0.52f, spoilH: 22f, kcal: 470f);
            S("raw_perch", "Raw Yellow Perch", ItemCategory.Food, 0.36f, spoilH: 22f, kcal: 330f);
            S("stale_bread", "Loaf of Bread", ItemCategory.Food, 0.35f, spoilH: 72f, kcal: 540f);
            S("cheddar_wedge", "Cheddar Wedge", ItemCategory.Food, 0.28f, spoilH: 140f, kcal: 620f);
            S("orchard_apple", "Late Orchard Apple", ItemCategory.Food, 0.16f, stack: true, maxStack: 6, spoilH: 168f, kcal: 95f, hyd: 10f);
            S("potato", "Russet Potato", ItemCategory.Food, 0.20f, stack: true, maxStack: 8, spoilH: 360f, kcal: 165f);
            S("dried_meat_strips", "Smoked Meat Strips", ItemCategory.Food, 0.22f, spoilH: 960f, kcal: 580f);
            S("rose_hips", "Handful of Rose Hips", ItemCategory.Food, 0.08f, stack: true, maxStack: 10, spoilH: 240f, kcal: 65f);
            S("late_mushrooms", "Foraged Late Oyster Mushrooms", ItemCategory.Food, 0.12f, stack: true, maxStack: 6, spoilH: 48f, kcal: 80f, hyd: 6f);

            // ================================================================================
            // 2. DRINK (13 items)
            // ================================================================================
            S("water_bottle_clean", "Plastic Water Bottle (Clean)", ItemCategory.Drink, 0.55f, hyd: 45f, water: WaterQuality.Treated);
            S("water_bottle_tainted", "Plastic Water Bottle (Tainted)", ItemCategory.Drink, 0.55f, hyd: 45f, water: WaterQuality.Tainted);
            S("water_canteen", "Metal Canteen", ItemCategory.Drink, 0.85f, maxUses: 2, hyd: 70f, water: WaterQuality.Treated);
            S("thermos_hot_tea", "Thermos of Hot Tea", ItemCategory.Drink, 0.65f, kcal: 40f, hyd: 50f, water: WaterQuality.Treated);
            S("rose_hip_tea", "Cup of Rose-Hip Tea", ItemCategory.Drink, 0.32f, kcal: 55f, hyd: 38f, water: WaterQuality.Treated);
            S("black_coffee", "Tin Mug of Black Coffee", ItemCategory.Drink, 0.32f, kcal: 15f, hyd: 32f, water: WaterQuality.Treated);
            S("orange_soda", "Can of Orange Soda", ItemCategory.Drink, 0.36f, kcal: 160f, hyd: 28f, water: WaterQuality.Treated);
            S("cola_can", "Can of Cola", ItemCategory.Drink, 0.36f, kcal: 150f, hyd: 28f, water: WaterQuality.Treated);
            S("apple_juice", "Carton of Apple Juice", ItemCategory.Drink, 0.52f, spoilH: 180f, kcal: 210f, hyd: 42f, water: WaterQuality.Treated);
            S("condensed_milk", "Tin of Condensed Milk", ItemCategory.Drink, 0.34f, kcal: 640f, hyd: 18f, water: WaterQuality.Treated);
            S("electrolyte_drink", "Rehydration Solution Bottle", ItemCategory.Drink, 0.52f, kcal: 60f, hyd: 65f, water: WaterQuality.Treated);
            S("unmelted_snow", "Handful of Clean Snow", ItemCategory.Drink, 0.30f, stack: true, maxStack: 8, hyd: 20f, water: WaterQuality.Tainted);
            S("pot_boiled_water", "Pot of Boiled Water", ItemCategory.Drink, 1.45f, tags: new[] { ItemTags.Pot }, hyd: 85f, water: WaterQuality.Treated);

            // ================================================================================
            // 3. MEDICAL (17 items, including the load-bearing antifungal_vial)
            // ================================================================================
            S("antifungal_vial", "Systemic Antifungal Vial", ItemCategory.Medical, AntifungalDose.WeightKg,
                maxCond: 1f, maxUses: 1, tags: new[] { ItemTags.Antifungal });
            S("sterile_bandage", "Sterile Gauze Bandage", ItemCategory.Medical, 0.06f, stack: true, maxStack: 6);
            S("boiled_rag_bandage", "Boiled Cloth Bandage", ItemCategory.Medical, 0.07f, stack: true, maxStack: 6);
            S("dirty_rag_bandage", "Torn Rag Strip", ItemCategory.Medical, 0.06f, stack: true, maxStack: 10);
            S("antiseptic_bottle", "Bottle of Antiseptic", ItemCategory.Medical, 0.28f, maxUses: 5);
            S("rubbing_alcohol", "Isopropyl Rubbing Alcohol", ItemCategory.Medical, 0.32f, maxUses: 5, tags: new[] { ItemTags.Tinder });
            S("antibiotics_pack", "Blister Pack of Antibiotics", ItemCategory.Medical, 0.05f, stack: true, maxStack: 8);
            S("painkillers_bottle", "Bottle of Painkillers", ItemCategory.Medical, 0.06f, stack: true, maxStack: 10);
            S("suture_kit", "Surgical Suture Needle & Catgut", ItemCategory.Medical, 0.08f, maxCond: 1f, maxUses: 4, tags: new[] { ItemTags.Sewing });
            S("improvised_suture", "Fishing-Line Suture Kit", ItemCategory.Medical, 0.09f, maxCond: 1f, maxUses: 2, tags: new[] { ItemTags.Sewing });
            S("wooden_splint", "Padded Wooden Splint", ItemCategory.Medical, 0.45f, maxCond: 1f);
            S("tweezers", "Steel Tweezers", ItemCategory.Medical, 0.05f, maxCond: 1f, tags: new[] { ItemTags.Tweezers });
            S("burn_dressing", "Cooling Burn Gel Dressing", ItemCategory.Medical, 0.12f, stack: true, maxStack: 4);
            S("herbal_poultice", "Pine-Resin Herbal Poultice", ItemCategory.Medical, 0.11f, stack: true, maxStack: 4);
            S("rehydration_salts", "Sachet of Rehydration Salts", ItemCategory.Medical, 0.04f, stack: true, maxStack: 8);
            S("water_purification_tabs", "Water Purification Tablets", ItemCategory.Medical, 0.04f, stack: true, maxStack: 12);
            S("medical_tape", "Roll of Surgical Tape", ItemCategory.Medical, 0.08f, maxUses: 4);

            // ================================================================================
            // 4. TOOL (18 items)
            // ================================================================================
            S("cooking_pot", "Enamel Cooking Pot", ItemCategory.Tool, 0.75f, maxCond: 1f, tags: new[] { ItemTags.Pot });
            S("tin_can_pot", "Improvised Tin-Can Pot", ItemCategory.Tool, 0.18f, maxCond: 1f, tags: new[] { ItemTags.Pot });
            S("can_opener", "Pocket Can Opener", ItemCategory.Tool, 0.07f, maxCond: 1f, tags: new[] { ItemTags.CanOpener });
            S("claw_hammer", "Claw Hammer", ItemCategory.Tool, 0.75f, maxCond: 1f, tags: new[] { ItemTags.Hammer, ItemTags.Blunt });
            S("handsaw", "Carpenter's Handsaw", ItemCategory.Tool, 0.65f, maxCond: 1f, tags: new[] { ItemTags.Sharp });
            S("pipe_wrench", "Heavy Pipe Wrench", ItemCategory.Tool, 1.35f, maxCond: 1f, tags: new[] { ItemTags.Wrench, ItemTags.Blunt });
            S("socket_wrench", "Ratchet Wrench Set", ItemCategory.Tool, 0.90f, maxCond: 1f, tags: new[] { ItemTags.Wrench });
            S("sewing_kit", "Sewing Needle & Thread Tin", ItemCategory.Tool, 0.12f, maxCond: 1f, maxUses: 8, tags: new[] { ItemTags.Sewing });
            S("sharpening_stone", "Coarse Whetstone", ItemCategory.Tool, 0.28f, maxCond: 1f, maxUses: 10);
            S("gun_cleaning_kit", "Firearm Cleaning Rod & Patches", ItemCategory.Tool, 0.34f, maxCond: 1f, maxUses: 8);
            S("ice_auger", "Hand Ice Auger", ItemCategory.Tool, 2.60f, maxCond: 1f, twoHand: true, tags: new[] { ItemTags.Chopping });
            S("broken_ice_auger", "Ice Auger (Broken Handle)", ItemCategory.Tool, 2.20f, maxCond: 0.2f, twoHand: true);
            S("siphon_hose", "Rubber Siphon Hose", ItemCategory.Tool, 0.38f, maxCond: 1f);
            S("lockpick_set", "Improvised Tension Wrench & Pick", ItemCategory.Tool, 0.08f, maxCond: 1f, maxUses: 6);
            S("fishing_tackle", "Line, Hook & Lead Sinker", ItemCategory.Tool, 0.16f, maxCond: 1f);
            S("wire_snare", "Loop Wire Snare", ItemCategory.Tool, 0.18f, maxCond: 1f);
            S("tourist_map", "Hallow County Tourist Map", ItemCategory.Tool, 0.09f, twoHand: true);
            S("magnetic_compass", "Orienteering Compass", ItemCategory.Tool, 0.08f, maxCond: 1f);

            // ================================================================================
            // 5. WEAPON (14 items: all melee profiles + crafted variants + 3 firearms)
            // ================================================================================
            S("kitchen_knife", "Kitchen Chef's Knife", ItemCategory.Weapon, 0.28f, maxCond: 1f,
                tags: new[] { ItemTags.Sharp }, melee: MeleeWeaponKind.KitchenKnife);
            S("hunting_knife", "Fixed-Blade Hunting Knife", ItemCategory.Weapon, 0.36f, maxCond: 1f,
                tags: new[] { ItemTags.Sharp }, melee: MeleeWeaponKind.KitchenKnife);
            S("crowbar", "Forged Steel Crowbar", ItemCategory.Weapon, 1.85f, maxCond: 1f,
                tags: new[] { ItemTags.Blunt, ItemTags.Prying }, melee: MeleeWeaponKind.Crowbar);
            S("hatchet", "Camp Hatchet", ItemCategory.Weapon, 1.10f, maxCond: 1f,
                tags: new[] { ItemTags.Sharp, ItemTags.Chopping, ItemTags.Hammer }, melee: MeleeWeaponKind.Hatchet);
            S("fire_axe", "Volunteer Fire Axe", ItemCategory.Weapon, 2.95f, maxCond: 1f, twoHand: true,
                tags: new[] { ItemTags.Sharp, ItemTags.Chopping }, melee: MeleeWeaponKind.FireAxe);
            S("baseball_bat", "Ash Baseball Bat", ItemCategory.Weapon, 0.95f, maxCond: 1f,
                tags: new[] { ItemTags.Blunt }, melee: MeleeWeaponKind.BaseballBat);
            S("nail_bat", "Spiked Nail Bat", ItemCategory.Weapon, 1.25f, maxCond: 1f,
                tags: new[] { ItemTags.Blunt, ItemTags.Sharp }, melee: MeleeWeaponKind.BaseballBat);
            S("wrapped_crowbar", "Grip-Wrapped Crowbar", ItemCategory.Weapon, 1.92f, maxCond: 1f,
                tags: new[] { ItemTags.Blunt, ItemTags.Prying }, melee: MeleeWeaponKind.Crowbar);
            S("sledgehammer", "Quarry Sledgehammer", ItemCategory.Weapon, 4.60f, maxCond: 1f, twoHand: true,
                tags: new[] { ItemTags.Blunt, ItemTags.Hammer }, melee: MeleeWeaponKind.Sledgehammer);
            S("pitchfork", "Three-Tine Hay Pitchfork", ItemCategory.Weapon, 2.10f, maxCond: 1f, twoHand: true,
                tags: new[] { ItemTags.Sharp }, melee: MeleeWeaponKind.Pitchfork);
            S("crafted_spear", "Knife-Lashed Broom Spear", ItemCategory.Weapon, 1.35f, maxCond: 1f, twoHand: true,
                tags: new[] { ItemTags.Sharp }, melee: MeleeWeaponKind.Spear);
            S("pump_shotgun", "12-Gauge Pump Shotgun", ItemCategory.Weapon, 3.40f, maxCond: 1f, twoHand: true,
                tags: new[] { ItemTags.Firearm });
            S("service_pistol", "9mm Cruiser Pistol", ItemCategory.Weapon, 0.95f, maxCond: 1f,
                tags: new[] { ItemTags.Firearm });
            S("hunting_rifle", "Bolt-Action .308 Rifle", ItemCategory.Weapon, 3.65f, maxCond: 1f, twoHand: true,
                tags: new[] { ItemTags.Firearm });

            // ================================================================================
            // 6. CLOTHING (28 items across Head, Face, TorsoBase, TorsoMid, TorsoOuter, Hands, Legs, Feet)
            // ================================================================================
            // Head (4)
            S("knit_beanie", "Wool Knit Beanie", ItemCategory.Clothing, 0.14f, bulk: 0.02f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Head, cov: BodyZone.Head, ins: 0.16f, wind: 0.35f, wproof: 0.15f, bite: 0.08f);
            S("rain_hood_hat", "Oilskin Sou'wester Hat", ItemCategory.Clothing, 0.22f, bulk: 0.03f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Head, cov: BodyZone.Head, ins: 0.08f, wind: 0.70f, wproof: 0.88f, bite: 0.12f);
            S("fur_ushanka", "Rabbit-Lined Trapper Hat", ItemCategory.Clothing, 0.34f, bulk: 0.06f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Head, cov: BodyZone.Head, ins: 0.29f, wind: 0.78f, wproof: 0.42f, bite: 0.22f);
            S("hard_hat", "Quarry Hard Hat", ItemCategory.Clothing, 0.42f, bulk: 0.05f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Head, cov: BodyZone.Head, ins: 0.04f, wind: 0.50f, wproof: 0.90f, bite: 0.55f);

            // Face (3)
            S("cotton_bandana", "Cotton Neck Bandana", ItemCategory.Clothing, 0.06f, bulk: 0.01f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Face, cov: BodyZone.Head, ins: 0.05f, wind: 0.25f, wproof: 0.05f, bite: 0.05f);
            S("wool_scarf", "Heavy Wool Scarf", ItemCategory.Clothing, 0.24f, bulk: 0.04f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Face, cov: BodyZone.Head, ins: 0.18f, wind: 0.55f, wproof: 0.15f, bite: 0.18f);
            S("fleece_balaclava", "Windblock Balaclava", ItemCategory.Clothing, 0.18f, bulk: 0.03f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Face, cov: BodyZone.Head, ins: 0.22f, wind: 0.75f, wproof: 0.30f, bite: 0.14f);

            // TorsoBase (4)
            S("cotton_tshirt", "Cotton Undershirt", ItemCategory.Clothing, 0.18f, bulk: 0.02f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoBase, cov: BodyZone.Torso, ins: 0.06f, wind: 0.05f, wproof: 0.05f, bite: 0.04f);
            S("merino_thermal_top", "Merino Thermal Base Top", ItemCategory.Clothing, 0.26f, bulk: 0.04f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoBase, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.18f, wind: 0.15f, wproof: 0.10f, bite: 0.08f);
            S("flannel_work_shirt", "Plaid Flannel Work Shirt", ItemCategory.Clothing, 0.38f, bulk: 0.06f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoBase, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.14f, wind: 0.20f, wproof: 0.10f, bite: 0.14f);
            S("heavy_henley", "Thick Waffle Henley", ItemCategory.Clothing, 0.34f, bulk: 0.05f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoBase, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.15f, wind: 0.18f, wproof: 0.08f, bite: 0.10f);

            // TorsoMid (4)
            S("wool_jumper", " Fisherman's Wool Jumper", ItemCategory.Clothing, 0.68f, bulk: 0.12f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoMid, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.26f, wind: 0.30f, wproof: 0.18f, bite: 0.18f);
            S("fleece_pullover", "Zip Fleece Pullover", ItemCategory.Clothing, 0.48f, bulk: 0.09f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoMid, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.22f, wind: 0.35f, wproof: 0.20f, bite: 0.12f);
            S("cotton_hoodie", "Heavy Cotton Hoodie", ItemCategory.Clothing, 0.62f, bulk: 0.11f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoMid, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.17f, wind: 0.25f, wproof: 0.08f, bite: 0.16f);
            S("quilted_gilet", "Down Quilted Vest", ItemCategory.Clothing, 0.42f, bulk: 0.08f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoMid, cov: BodyZone.Torso, ins: 0.24f, wind: 0.50f, wproof: 0.35f, bite: 0.14f);

            // TorsoOuter (6)
            S("denim_jacket", "Denim Trucker Jacket", ItemCategory.Clothing, 1.15f, bulk: 0.14f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoOuter, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.14f, wind: 0.42f, wproof: 0.12f, bite: 0.44f);
            S("yellow_rain_shell", "Waterproof Storm Shell", ItemCategory.Clothing, 0.72f, bulk: 0.08f, maxCond: 1f,
                tags: new[] { ItemTags.Waterproof },
                cloth: true, slot: GarmentSlot.TorsoOuter, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.09f, wind: 0.88f, wproof: 0.92f, bite: 0.15f);
            S("down_winter_parka", "Expedition Down Parka", ItemCategory.Clothing, 1.95f, bulk: 0.32f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoOuter, cov: BodyZone.Torso | BodyZone.Arms | BodyZone.Head, ins: 0.34f, wind: 0.85f, wproof: 0.52f, bite: 0.28f);
            S("leather_work_jacket", "Thick Cowhide Jacket", ItemCategory.Clothing, 2.25f, bulk: 0.18f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoOuter, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.19f, wind: 0.75f, wproof: 0.40f, bite: 0.72f);
            S("lined_chore_coat", "Hand-Sewn Lined Chore Coat", ItemCategory.Clothing, 1.75f, bulk: 0.24f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.TorsoOuter, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.30f, wind: 0.72f, wproof: 0.46f, bite: 0.48f);
            S("improvised_poncho", "Tarp Sheeting Rain Poncho", ItemCategory.Clothing, 0.58f, bulk: 0.10f, maxCond: 1f,
                tags: new[] { ItemTags.Waterproof },
                cloth: true, slot: GarmentSlot.TorsoOuter, cov: BodyZone.Torso | BodyZone.Arms, ins: 0.04f, wind: 0.70f, wproof: 0.85f, bite: 0.08f);

            // Hands (3)
            S("knit_gloves", "Thin Knit Gloves", ItemCategory.Clothing, 0.10f, bulk: 0.03f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Hands, cov: BodyZone.Hands, ins: 0.14f, wind: 0.25f, wproof: 0.10f, bite: 0.10f);
            S("leather_work_gloves", "Rigger Leather Gloves", ItemCategory.Clothing, 0.24f, bulk: 0.06f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Hands, cov: BodyZone.Hands, ins: 0.16f, wind: 0.60f, wproof: 0.40f, bite: 0.65f);
            S("insulated_mittens", "Ski Gauntlet Mittens", ItemCategory.Clothing, 0.32f, bulk: 0.14f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Hands, cov: BodyZone.Hands, ins: 0.31f, wind: 0.85f, wproof: 0.72f, bite: 0.26f);

            // Legs (2)
            S("work_jeans", "Canvas Work Trousers", ItemCategory.Clothing, 0.78f, bulk: 0.08f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Legs, cov: BodyZone.Legs, ins: 0.15f, wind: 0.45f, wproof: 0.18f, bite: 0.42f);
            S("insulated_snow_pants", "Quilted Snow Bibs", ItemCategory.Clothing, 1.30f, bulk: 0.22f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Legs, cov: BodyZone.Legs, ins: 0.30f, wind: 0.82f, wproof: 0.68f, bite: 0.34f);

            // Feet (2)
            S("sneakers_and_cotton_socks", "Trainers & Cotton Socks", ItemCategory.Clothing, 0.85f, bulk: 0.05f, maxCond: 1f,
                cloth: true, slot: GarmentSlot.Feet, cov: BodyZone.Feet, ins: 0.11f, wind: 0.30f, wproof: 0.20f, bite: 0.18f);
            S("leather_boots_wool_socks", "Waterproof Boots & Dry Wool Socks", ItemCategory.Clothing, 1.55f, bulk: 0.12f, maxCond: 1f,
                tags: new[] { ItemTags.Waterproof },
                cloth: true, slot: GarmentSlot.Feet, cov: BodyZone.Feet, ins: 0.27f, wind: 0.80f, wproof: 0.84f, bite: 0.54f);

            // ================================================================================
            // 7. MATERIAL (22 items, including quarry_generator_part)
            // ================================================================================
            S("wood_plank", "Sawn Pine Plank", ItemCategory.Material, 1.40f, stack: true, maxStack: 6);
            S("box_of_nails", "Handful of Framing Nails", ItemCategory.Material, 0.04f, stack: true, maxStack: 40);
            S("cloth_rag", "Clean Cloth Rag", ItemCategory.Material, 0.06f, stack: true, maxStack: 12, tags: new[] { ItemTags.Tinder });
            S("duct_tape", "Roll of Duct Tape", ItemCategory.Material, 0.24f, maxUses: 5);
            S("twine_spool", "Spool of Jute Twine", ItemCategory.Material, 0.16f, maxUses: 6, tags: new[] { ItemTags.Tinder });
            S("bailing_wire", "Coil of Bailing Wire", ItemCategory.Material, 0.22f, stack: true, maxStack: 8);
            S("plastic_sheeting", "Heavy Tarp Sheeting", ItemCategory.Material, 0.48f, stack: true, maxStack: 4, tags: new[] { ItemTags.Waterproof });
            S("bath_towel", "Dry Cotton Bath Towel", ItemCategory.Material, 0.35f, stack: true, maxStack: 4);
            S("cured_rabbit_pelt", "Dried Rabbit Hide", ItemCategory.Material, 0.28f, stack: true, maxStack: 6);
            S("empty_tin_can", "Empty Tin Can", ItemCategory.Material, 0.08f, stack: true, maxStack: 8);
            S("empty_plastic_bottle", "Empty Plastic Bottle", ItemCategory.Material, 0.05f, stack: true, maxStack: 6);
            S("broom_handle", "Wooden Broom Handle", ItemCategory.Material, 0.65f, stack: true, maxStack: 3);
            S("scrap_metal", "Hardware Scrap Bracket", ItemCategory.Material, 0.45f, stack: true, maxStack: 8);
            S("heavy_cable", "Insulated Copper Generator Lead", ItemCategory.Material, 0.85f, stack: true, maxStack: 4);
            S("spliced_generator_cable", "Spliced Heavy Power Lead", ItemCategory.Material, 0.90f);
            S("electrical_tape", "Roll of Electrical Tape", ItemCategory.Material, 0.10f, maxUses: 5);
            S("gun_oil", "Can of Gun Oil", ItemCategory.Material, 0.20f, maxUses: 6);
            S("charcoal_lump", "Lump of Wood Charcoal", ItemCategory.Material, 0.12f, stack: true, maxStack: 10);
            S("sand_pouch", "Scoop of Clean Quarry Sand", ItemCategory.Material, 0.35f, stack: true, maxStack: 6);
            S("pine_resin", "Lump of Pine Pitch Resin", ItemCategory.Material, 0.09f, stack: true, maxStack: 8, tags: new[] { ItemTags.Tinder });
            S("noise_trap_kit", "Tin-Can & Twine Trip Alarm", ItemCategory.Material, 0.34f, stack: true, maxStack: 4);
            S("quarry_generator_part", "Auxiliary Diesel Governor Assembly", ItemCategory.Material, 3.20f);

            // ================================================================================
            // 8. FUEL (9 items)
            // ================================================================================
            S("dry_firewood", "Split Dry Hardwood Log", ItemCategory.Fuel, 1.00f, stack: true, maxStack: 10);
            S("damp_firewood", "Damp Autumn Firewood", ItemCategory.Fuel, 1.15f, stack: true, maxStack: 10);
            S("kindling_sticks", "Bundle of Dry Kindling", ItemCategory.Fuel, 0.35f, stack: true, maxStack: 12);
            S("tinder_bundle", "Dry Tinder Bundle", ItemCategory.Fuel, 0.08f, stack: true, maxStack: 12, tags: new[] { ItemTags.Tinder });
            S("birch_bark", "Curl of Birch Bark", ItemCategory.Fuel, 0.05f, stack: true, maxStack: 15, tags: new[] { ItemTags.Tinder });
            S("char_cloth", "Tin of Char Cloth", ItemCategory.Fuel, 0.06f, stack: true, maxStack: 10, tags: new[] { ItemTags.Tinder });
            S("old_newspaper", "Folded County Newspaper", ItemCategory.Fuel, 0.12f, stack: true, maxStack: 8, tags: new[] { ItemTags.Tinder });
            S("propane_canister", "Camp Propane Canister", ItemCategory.Fuel, 0.95f, maxUses: 4);
            S("diesel_jerrycan", "Jerrycan of Siphoned Diesel (10 L)", ItemCategory.Fuel, 8.50f, maxUses: 10);

            // ================================================================================
            // 9. LIGHT (8 items)
            // ================================================================================
            S("disposable_lighter", "Plastic Butane Lighter", ItemCategory.Light, 0.03f, maxCond: 1f, maxUses: 25,
                tags: new[] { ItemTags.HeatSource });
            S("waterproof_matches", "Box of Storm Matches", ItemCategory.Light, 0.04f, stack: true, maxStack: 20,
                tags: new[] { ItemTags.HeatSource });
            S("pocket_flashlight", "Aluminium Flashlight", ItemCategory.Light, 0.28f, maxCond: 1f, maxUses: 10);
            S("kerosene_lantern", "Storm Kerosene Lantern", ItemCategory.Light, 0.95f, maxCond: 1f, maxUses: 8,
                tags: new[] { ItemTags.HeatSource });
            S("improvised_torch", "Resin-Wrapped Wood Torch", ItemCategory.Light, 0.55f, maxCond: 1f, maxUses: 4,
                tags: new[] { ItemTags.HeatSource });
            S("road_flare", "Highway Road Flare", ItemCategory.Light, 0.22f, stack: true, maxStack: 6,
                tags: new[] { ItemTags.HeatSource });
            S("tallow_candle", "Wax Stub Candle", ItemCategory.Light, 0.09f, stack: true, maxStack: 8);
            S("headlamp", "Elastic Miner's Headlamp", ItemCategory.Light, 0.20f, maxCond: 1f, maxUses: 8);

            // ================================================================================
            // 10. CONTAINER (6 items — exact docs/06, 6.2 pack capacities and rules)
            // ================================================================================
            S("school_backpack", "Canvas School Backpack", ItemCategory.Container, 0.65f, bulk: 0.15f, maxCond: 1f,
                capKg: 14.0f, cloth: true, slot: GarmentSlot.Back);
            S("hiking_pack", "Internal-Frame Hiking Pack", ItemCategory.Container, 1.45f, bulk: 0.35f, maxCond: 1f,
                capKg: 24.0f, cloth: true, slot: GarmentSlot.Back);
            S("duffel_bag", "Heavy Canvas Duffel Bag", ItemCategory.Container, 0.90f, maxCond: 1f, twoHand: true,
                capKg: 20.0f);
            S("garbage_bag", "Black Plastic Garbage Bag", ItemCategory.Container, 0.40f, maxCond: 1f,
                tags: new[] { ItemTags.FabricBag }, capKg: 10.0f);
            S("metal_toolbox", "Portable Steel Toolbox", ItemCategory.Container, 1.80f, maxCond: 1f,
                capKg: 8.0f);
            S("first_aid_pouch", "Zippered Red First-Aid Pouch", ItemCategory.Container, 0.25f, maxCond: 1f,
                capKg: 3.5f);

            // ================================================================================
            // 11. MISC (17 items: ammo, 6 manuals, printed recipe sources, keys, readable pads)
            // ================================================================================
            S("shotgun_shells", "12-Gauge Buckshot Shells", ItemCategory.Misc, 0.05f, stack: true, maxStack: 24);
            S("pistol_rounds", "9mm Parabellum Rounds", ItemCategory.Misc, 0.015f, stack: true, maxStack: 40);
            S("rifle_cartridges", ".308 Hunting Cartridges", ItemCategory.Misc, 0.028f, stack: true, maxStack: 20);
            S("aa_batteries", "Pair of Alkaline Batteries", ItemCategory.Misc, 0.05f, stack: true, maxStack: 12);
            S("manual_carpentry", "Framing & Joinery Paperback", ItemCategory.Misc, 0.60f,
                tags: new[] { ItemTags.Manual }, manualProf: ProficiencyKind.Carpentry, readMin: 14f);
            S("manual_first_aid", "Wilderness First Responder Guide", ItemCategory.Misc, 0.60f,
                tags: new[] { ItemTags.Manual }, manualProf: ProficiencyKind.FirstAid, readMin: 16f);
            S("manual_cooking", "Country Larder & Smokehouse Book", ItemCategory.Misc, 0.60f,
                tags: new[] { ItemTags.Manual }, manualProf: ProficiencyKind.Cooking, readMin: 12f);
            S("manual_blunt", "Riot Baton & Leverage Drill Pamphlet", ItemCategory.Misc, 0.45f,
                tags: new[] { ItemTags.Manual }, manualProf: ProficiencyKind.Blunt, readMin: 10f);
            S("manual_blade", "Butchery & Edge Maintenance Manual", ItemCategory.Misc, 0.55f,
                tags: new[] { ItemTags.Manual }, manualProf: ProficiencyKind.Blade, readMin: 12f);
            S("manual_outdoorsman", "Northern Trapper's Almanac", ItemCategory.Misc, 0.60f,
                tags: new[] { ItemTags.Manual }, manualProf: ProficiencyKind.Outdoorsman, readMin: 18f);
            S("print_diner_recipe_card", "Pinned Diner Kitchen Recipe Card", ItemCategory.Misc, 0.03f,
                tags: new[] { ItemTags.RecipePrint }, readMin: 5f);
            S("print_generator_binder", "Dam Auxiliary Generator Service Binder", ItemCategory.Misc, 0.75f,
                tags: new[] { ItemTags.RecipePrint }, readMin: 20f);
            S("print_homestead_magazine", "Backwoods Homesteading Magazine", ItemCategory.Misc, 0.22f,
                tags: new[] { ItemTags.RecipePrint }, readMin: 10f);
            S("print_clinic_leaflet", "County Civil-Defence Medical Leaflet", ItemCategory.Misc, 0.04f,
                tags: new[] { ItemTags.RecipePrint }, readMin: 8f);
            S("pharmacy_cabinet_key", "Cross Street Pharmacy Narcotics Key", ItemCategory.Misc, 0.03f);
            S("controls_notepad", "Pocket Controls Notepad", ItemCategory.Misc, 0.05f);
            S("known_recipes_notebook", "Pencilled Known-Recipes Notebook", ItemCategory.Misc, 0.12f);
        }

        /// <summary>All 186 authored item specifications in deterministic NumericId order.</summary>
        public static IReadOnlyList<ItemSpec> All => AllList;

        /// <summary>Total number of authored item specifications (&gt;= 180 per M3 specification).</summary>
        public static int Count => AllList.Count;

        /// <summary>Looks up an item specification by its stable string ID; throws if missing.</summary>
        public static ItemSpec Get(string id)
        {
            if (id != null && ByIdMap.TryGetValue(id, out var spec))
            {
                return spec;
            }

            throw new KeyNotFoundException($"Unknown ItemCatalog id '{id}'.");
        }

        /// <summary>Attempts to look up an item specification by string ID.</summary>
        public static bool TryGet(string id, out ItemSpec spec)
        {
            if (id != null)
            {
                return ByIdMap.TryGetValue(id, out spec);
            }

            spec = null;
            return false;
        }

        /// <summary>Looks up an item specification by its 1-based binary save numeric ID.</summary>
        public static ItemSpec GetByNumericId(ushort numericId)
        {
            if (ByNumericIdMap.TryGetValue(numericId, out var spec))
            {
                return spec;
            }

            throw new KeyNotFoundException($"Unknown ItemCatalog numericId '{numericId}'.");
        }

        /// <summary>Attempts to look up an item specification by numeric ID.</summary>
        public static bool TryGetByNumericId(ushort numericId, out ItemSpec spec) =>
            ByNumericIdMap.TryGetValue(numericId, out spec);

        /// <summary>Creates a new runtime <see cref="ItemInstance"/> from <paramref name="id"/>.</summary>
        public static ItemInstance Instantiate(string id, int count = 1) =>
            new ItemInstance(Get(id), count);
    }

    /// <summary>
    /// Audits the total shelf and refrigerated calories authored across Hallow Valley's containers
    /// before renewable foraging, snaring, and ice fishing (docs/05, 5.5 and M3 exit criterion 7:
    /// must land inside 40-50 game days for a careful player).
    /// </summary>
    public static class RegionCalorieAuditor
    {
        /// <summary>
        /// Daily calorie expenditure of a careful survivor (16 h shelter/walking/chores + 8 h sleep,
        /// avoiding unnecessary cold shivering and sprinting: ~2,200 kcal/day per docs/03, 3.2).
        /// </summary>
        public const float CarefulPlayerCaloriesPerDay = 2200f;

        /// <summary>Minimum acceptable region calorie budget in careful survivor days (M3 criterion 7).</summary>
        public const float MinTargetDays = 40f;

        /// <summary>Maximum acceptable region calorie budget in careful survivor days (M3 criterion 7).</summary>
        public const float MaxTargetDays = 50f;

        /// <summary>Result of auditing a set of valley containers.</summary>
        public readonly struct CalorieAuditReport
        {
            public int ContainerCount { get; }
            public int TotalItemInstances { get; }
            public int EdibleItemCount { get; }
            public float TotalCalories { get; }
            public float CarefulPlayerDays { get; }
            public bool WithinTargetBand =>
                CarefulPlayerDays >= MinTargetDays && CarefulPlayerDays <= MaxTargetDays;

            public CalorieAuditReport(
                int containerCount,
                int totalItemInstances,
                int edibleItemCount,
                float totalCalories)
            {
                ContainerCount = containerCount;
                TotalItemInstances = totalItemInstances;
                EdibleItemCount = edibleItemCount;
                TotalCalories = totalCalories;
                CarefulPlayerDays = totalCalories / CarefulPlayerCaloriesPerDay;
            }
        }

        /// <summary>
        /// Measures total calories across an arbitrary collection of <see cref="WorldContainer"/>s.
        /// </summary>
        public static CalorieAuditReport Measure(IReadOnlyList<WorldContainer> containers)
        {
            if (containers == null)
            {
                return new CalorieAuditReport(0, 0, 0, 0f);
            }

            var totalItems = 0;
            var edibleItems = 0;
            var totalCalories = 0f;

            for (var c = 0; c < containers.Count; c++)
            {
                var items = containers[c].Items;
                for (var i = 0; i < items.Count; i++)
                {
                    AccumulateItem(items[i], ref totalItems, ref edibleItems, ref totalCalories);
                }
            }

            return new CalorieAuditReport(containers.Count, totalItems, edibleItems, totalCalories);
        }

        /// <summary>
        /// Generates the canonical Hallow Valley baseline container set and audits its total calories.
        /// </summary>
        public static CalorieAuditReport AuditCanonicalValley(uint regionSeed = 0xC01DFA11u)
        {
            var containers = RegionLootPlanner.GenerateValleyContainers(regionSeed);
            return Measure(containers);
        }

        private static void AccumulateItem(
            ItemInstance item,
            ref int totalItems,
            ref int edibleItems,
            ref float totalCalories)
        {
            if (item == null)
            {
                return;
            }

            totalItems += item.StackCount;
            if (!item.IsRuined && item.EffectiveCalories > 0f)
            {
                edibleItems += item.StackCount;
                totalCalories += item.EffectiveCalories * item.StackCount;
            }

            var nested = item.Contents;
            for (var i = 0; i < nested.Count; i++)
            {
                AccumulateItem(nested[i], ref totalItems, ref edibleItems, ref totalCalories);
            }
        }
    }
}
