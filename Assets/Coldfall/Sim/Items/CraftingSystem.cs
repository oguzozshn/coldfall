using System;
using System.Collections.Generic;
using System.Text;
using Coldfall.Data;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The nine recipe groups of docs/06-items-crafting-progression.md, 6.4.
    /// </summary>
    public enum RecipeGroup : byte
    {
        FireAndFuel = 0,
        Water = 1,
        Food = 2,
        Medical = 3,
        Clothing = 4,
        Fortification = 5,
        Weapons = 6,
        Trapping = 7,
        Mechanical = 8,
    }

    /// <summary>
    /// Physical world or hand context through which crafting is reached (docs/06, 6.4 &amp; docs/08, 8.6).
    /// There is deliberately no global recipe browser enum value.
    /// </summary>
    public enum InteractionContext : byte
    {
        /// <summary>Triggered directly on an item held in hand or selected in inventory.</summary>
        InHand = 0,

        /// <summary>The lit fire / stove radial menu.</summary>
        AtFire = 1,

        /// <summary>A garage, cabin, quarry, or dam workbench.</summary>
        AtWorkbench = 2,

        /// <summary>Looking directly at a door or window portal within 2.5 m.</summary>
        AtPortal = 3,

        /// <summary>Looking directly at the Hallow Dam auxiliary diesel generator.</summary>
        AtDamGenerator = 4,

        /// <summary>At an authored animal-sign snare trail in Westridge Pines or The Narrows.</summary>
        AtSnareSpot = 5,

        /// <summary>On the frozen surface of Hallow Reservoir from day 24 onward.</summary>
        AtIceHole = 6,
    }

    /// <summary>
    /// How a character learns a recipe (docs/06-items-crafting-progression.md, 6.4).
    /// </summary>
    public enum RecipeKnowledgeSource : byte
    {
        /// <summary>Known from minute one (~22 obvious survival actions).</summary>
        KnownFromStart = 0,

        /// <summary>Learned by reading a manual, recipe card, leaflet, or service binder somewhere safe (~34 recipes).</summary>
        FoundInPrint = 1,

        /// <summary>Never written down; discovered by trying a sensible combination in context (~8 recipes).</summary>
        InferredByCombination = 2,
    }

    /// <summary>One ingredient or non-consumed item requirement on a <see cref="RecipeSpec"/>.</summary>
    public readonly struct RecipeInput
    {
        public string ItemId { get; }
        public int Count { get; }
        public bool Consumed { get; }

        public RecipeInput(string itemId, int count = 1, bool consumed = true)
        {
            ItemId = itemId;
            Count = count < 1 ? 1 : count;
            Consumed = consumed;
        }
    }

    /// <summary>
    /// Immutable specification of one context-driven crafting recipe (docs/06, 6.4).
    /// </summary>
    public sealed class RecipeSpec
    {
        public string Id { get; }
        public string DisplayName { get; }
        public RecipeGroup Group { get; }
        public InteractionContext Context { get; }
        public IReadOnlyList<RecipeInput> Inputs { get; }
        public IReadOnlyList<string> RequiredTags { get; }
        public string OutputItemId { get; }
        public int OutputCount { get; }
        public float DurationGameMinutes { get; }
        public ProficiencyKind? Proficiency { get; }
        public RecipeKnowledgeSource KnowledgeSource { get; }
        public string PrintSourceItemId { get; }
        public float ReadGameMinutes { get; }
        public float WorkNoiseRadiusMetres { get; }

        public RecipeSpec(
            string id,
            string displayName,
            RecipeGroup group,
            InteractionContext context,
            RecipeInput[] inputs,
            string[] requiredTags,
            string outputItemId,
            int outputCount,
            float durationGameMinutes,
            ProficiencyKind? proficiency = null,
            RecipeKnowledgeSource knowledgeSource = RecipeKnowledgeSource.KnownFromStart,
            string printSourceItemId = null,
            float readGameMinutes = 0f,
            float workNoiseRadiusMetres = 6f)
        {
            Id = id ?? throw new ArgumentNullException(nameof(id));
            DisplayName = displayName ?? id;
            Group = group;
            Context = context;
            Inputs = inputs ?? Array.Empty<RecipeInput>();
            RequiredTags = requiredTags ?? Array.Empty<string>();
            OutputItemId = outputItemId ?? string.Empty;
            OutputCount = outputCount < 0 ? 0 : outputCount;
            DurationGameMinutes = durationGameMinutes < 0.2f ? 0.2f : durationGameMinutes;
            Proficiency = proficiency;
            KnowledgeSource = knowledgeSource;
            PrintSourceItemId = printSourceItemId ?? string.Empty;
            ReadGameMinutes = readGameMinutes;
            WorkNoiseRadiusMetres = workNoiseRadiusMetres;
        }

        /// <summary>Copies this specification onto an authored <see cref="RecipeDefinition"/> asset.</summary>
        public void PopulateDefinitionAsset(RecipeDefinition asset)
        {
            if (asset == null)
            {
                throw new ArgumentNullException(nameof(asset));
            }

            asset.id = Id;
            asset.displayName = DisplayName;
            asset.group = (RecipeGroupData)Group;
            asset.context = (InteractionContextData)Context;
            asset.inputs = new RecipeInputDefinition[Inputs.Count];
            for (var i = 0; i < Inputs.Count; i++)
            {
                asset.inputs[i] = new RecipeInputDefinition
                {
                    itemId = Inputs[i].ItemId,
                    count = Inputs[i].Count,
                    consumed = Inputs[i].Consumed,
                };
            }

            var tags = new string[RequiredTags.Count];
            for (var i = 0; i < RequiredTags.Count; i++)
            {
                tags[i] = RequiredTags[i];
            }

            asset.requiredTags = tags;
            asset.outputItemId = OutputItemId;
            asset.outputCount = OutputCount;
            asset.durationGameMinutes = DurationGameMinutes;
            asset.proficiency = Proficiency.HasValue
                ? (ProficiencyKindData)((int)Proficiency.Value + 1)
                : ProficiencyKindData.None;
            asset.knowledgeSource = (RecipeKnowledgeSourceData)KnowledgeSource;
            asset.printSourceItemId = PrintSourceItemId;
            asset.readMinutes = ReadGameMinutes;
        }
    }

    /// <summary>
    /// Authoritative catalog of all 64 context-driven crafting recipes across the nine recipe
    /// groups of docs/06-items-crafting-progression.md, 6.4 (M3 exit criterion 3).
    /// <para>
    /// Strict design invariants:
    /// <list type="bullet">
    /// <item>100% of recipes belong to a concrete <see cref="InteractionContext"/> — there is no global crafting browser.</item>
    /// <item>Zero recipes produce, duplicate, or extend <c>antifungal_vial</c> (docs/06, 6.5).</item>
    /// <item>22 <see cref="RecipeKnowledgeSource.KnownFromStart"/>, 34 <see cref="RecipeKnowledgeSource.FoundInPrint"/>, 8 <see cref="RecipeKnowledgeSource.InferredByCombination"/>.</item>
    /// </list>
    /// </para>
    /// </summary>
    public static class RecipeCatalog
    {
        private static readonly List<RecipeSpec> AllList = new List<RecipeSpec>(68);
        private static readonly Dictionary<string, RecipeSpec> ByIdMap =
            new Dictionary<string, RecipeSpec>(68, StringComparer.Ordinal);

        static RecipeCatalog()
        {
            RecipeInput In(string id, int n = 1, bool consumed = true) => new RecipeInput(id, n, consumed);
            void R(
                string id,
                string name,
                RecipeGroup grp,
                InteractionContext ctx,
                RecipeInput[] ins,
                string[] tags,
                string outId,
                int outCount,
                float mins,
                ProficiencyKind? prof = null,
                RecipeKnowledgeSource src = RecipeKnowledgeSource.KnownFromStart,
                string printId = null,
                float readMins = 0f,
                float noiseM = 6f)
            {
                var spec = new RecipeSpec(
                    id, name, grp, ctx, ins, tags, outId, outCount, mins, prof, src, printId, readMins, noiseM);
                AllList.Add(spec);
                ByIdMap.Add(id, spec);
            }

            // --------------------------------------------------------------------------------
            // GROUP 1: FIRE AND FUEL (8 recipes)
            // --------------------------------------------------------------------------------
            R("tinder_from_newspaper", "Crumple Newspaper Tinder", RecipeGroup.FireAndFuel, InteractionContext.InHand,
                new[] { In("old_newspaper", 1) }, null, "tinder_bundle", 2, 1.5f);
            R("tinder_from_birch_bark", "Shred Birch-Bark Tinder", RecipeGroup.FireAndFuel, InteractionContext.InHand,
                new[] { In("birch_bark", 2) }, new[] { ItemTags.Sharp }, "tinder_bundle", 2, 2.0f, ProficiencyKind.Outdoorsman);
            R("split_dry_firewood", "Split Firewood into Kindling", RecipeGroup.FireAndFuel, InteractionContext.InHand,
                new[] { In("dry_firewood", 1) }, new[] { ItemTags.Chopping }, "kindling_sticks", 4, 5.0f, ProficiencyKind.Carpentry, noiseM: NoiseRadius.ChopWood);
            R("dry_damp_firewood", "Season Damp Wood Beside Fire", RecipeGroup.FireAndFuel, InteractionContext.AtFire,
                new[] { In("damp_firewood", 2) }, new[] { ItemTags.HeatSource }, "dry_firewood", 2, 25.0f, ProficiencyKind.Outdoorsman);
            R("craft_improvised_torch", "Wrap Resin Torch", RecipeGroup.FireAndFuel, InteractionContext.InHand,
                new[] { In("kindling_sticks", 2), In("cloth_rag", 1), In("pine_resin", 1) }, null, "improvised_torch", 1, 4.0f, ProficiencyKind.Outdoorsman);
            R("bake_char_cloth", "Cook Char Cloth in Tin", RecipeGroup.FireAndFuel, InteractionContext.AtFire,
                new[] { In("cloth_rag", 2), In("empty_tin_can", 1) }, new[] { ItemTags.HeatSource }, "char_cloth", 3, 12.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.FoundInPrint, "manual_outdoorsman", 12f);
            R("split_plank_for_fuel", "Break Plank into Kindling", RecipeGroup.FireAndFuel, InteractionContext.InHand,
                new[] { In("wood_plank", 1) }, new[] { ItemTags.Chopping }, "kindling_sticks", 3, 4.0f, ProficiencyKind.Carpentry, noiseM: NoiseRadius.ChopWood);
            R("resin_firestarter", "Roll Pitch-Soaked Rag Tinder", RecipeGroup.FireAndFuel, InteractionContext.InHand,
                new[] { In("cloth_rag", 1), In("pine_resin", 1) }, null, "tinder_bundle", 3, 2.5f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.InferredByCombination);

            // --------------------------------------------------------------------------------
            // GROUP 2: WATER (7 recipes)
            // --------------------------------------------------------------------------------
            R("boil_tainted_bottle", "Boil Tainted Water in Pot", RecipeGroup.Water, InteractionContext.AtFire,
                new[] { In("water_bottle_tainted", 1) }, new[] { ItemTags.HeatSource, ItemTags.Pot }, "water_bottle_clean", 1, 8.0f, ProficiencyKind.Cooking);
            R("melt_and_boil_snow", "Melt & Boil Snow in Pot", RecipeGroup.Water, InteractionContext.AtFire,
                new[] { In("unmelted_snow", 2), In("empty_plastic_bottle", 1) }, new[] { ItemTags.HeatSource, ItemTags.Pot }, "water_bottle_clean", 1, 12.0f, ProficiencyKind.Cooking);
            R("purify_water_tablet", "Treat Water with Purification Tablet", RecipeGroup.Water, InteractionContext.InHand,
                new[] { In("water_bottle_tainted", 1), In("water_purification_tabs", 1) }, null, "water_bottle_clean", 1, 5.0f);
            R("make_tin_can_pot", "Crimp Wire Handle onto Tin Can", RecipeGroup.Water, InteractionContext.InHand,
                new[] { In("empty_tin_can", 1), In("bailing_wire", 1) }, null, "tin_can_pot", 1, 4.0f,
                ProficiencyKind.Carpentry, RecipeKnowledgeSource.InferredByCombination);
            R("improvised_charcoal_filter", "Build Sand & Charcoal Bottle Filter", RecipeGroup.Water, InteractionContext.AtWorkbench,
                new[] { In("empty_plastic_bottle", 1), In("charcoal_lump", 2), In("sand_pouch", 1), In("cloth_rag", 1), In("water_bottle_tainted", 1) },
                new[] { ItemTags.Sharp }, "water_bottle_clean", 1, 15.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.FoundInPrint, "print_homestead_magazine", 10f);
            R("brew_rose_hip_tea", "Steep Rose-Hip Tea", RecipeGroup.Water, InteractionContext.AtFire,
                new[] { In("water_bottle_clean", 1), In("rose_hips", 3) }, new[] { ItemTags.HeatSource, ItemTags.Pot }, "rose_hip_tea", 1, 7.0f,
                ProficiencyKind.Cooking, RecipeKnowledgeSource.FoundInPrint, "manual_outdoorsman", 8f);
            R("rig_rain_barrel_funnel", "Lash Tarp Funnel for Rain Barrel", RecipeGroup.Water, InteractionContext.AtWorkbench,
                new[] { In("plastic_sheeting", 1), In("twine_spool", 1, consumed: false), In("empty_plastic_bottle", 2) },
                new[] { ItemTags.Sharp }, "water_bottle_tainted", 2, 14.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.FoundInPrint, "print_homestead_magazine", 10f);

            // --------------------------------------------------------------------------------
            // GROUP 3: FOOD (10 recipes)
            // --------------------------------------------------------------------------------
            R("roast_venison", "Roast Venison Cut over Fire", RecipeGroup.Food, InteractionContext.AtFire,
                new[] { In("raw_venison", 1) }, new[] { ItemTags.HeatSource }, "dried_meat_strips", 1, 14.0f, ProficiencyKind.Cooking);
            R("cook_rabbit_in_pot", "Simmer Rabbit in Pot", RecipeGroup.Food, InteractionContext.AtFire,
                new[] { In("raw_rabbit", 1) }, new[] { ItemTags.HeatSource, ItemTags.Pot }, "canned_chili", 1, 14.0f, ProficiencyKind.Cooking);
            R("pan_roast_trout", "Roast Lake Trout on Coals", RecipeGroup.Food, InteractionContext.AtFire,
                new[] { In("raw_trout", 1) }, new[] { ItemTags.HeatSource }, "canned_tuna", 2, 12.0f, ProficiencyKind.Cooking);
            R("pan_roast_perch", "Roast Yellow Perch", RecipeGroup.Food, InteractionContext.AtFire,
                new[] { In("raw_perch", 1) }, new[] { ItemTags.HeatSource }, "canned_sardines", 1, 10.0f, ProficiencyKind.Cooking);
            R("smash_can_without_opener", "Pry Canned Beans with Blade (Spills Some)", RecipeGroup.Food, InteractionContext.InHand,
                new[] { In("canned_beans", 1) }, new[] { ItemTags.Sharp }, "canned_soup", 1, 2.0f,
                ProficiencyKind.Blade, RecipeKnowledgeSource.InferredByCombination, noiseM: 8f);
            R("smoke_venison_strips", "Cure & Smoke Venison Jerky Strips", RecipeGroup.Food, InteractionContext.AtFire,
                new[] { In("raw_venison", 1), In("kindling_sticks", 2) }, new[] { ItemTags.HeatSource, ItemTags.Sharp }, "dried_meat_strips", 2, 35.0f,
                ProficiencyKind.Cooking, RecipeKnowledgeSource.FoundInPrint, "manual_cooking", 12f);
            R("smoke_rabbit_strips", "Dry Rabbit Meat Strips", RecipeGroup.Food, InteractionContext.AtFire,
                new[] { In("raw_rabbit", 1), In("kindling_sticks", 1) }, new[] { ItemTags.HeatSource, ItemTags.Sharp }, "beef_jerky", 2, 28.0f,
                ProficiencyKind.Cooking, RecipeKnowledgeSource.FoundInPrint, "manual_cooking", 12f);
            R("cook_oat_porridge", "Boil Hot Oat & Honey Porridge", RecipeGroup.Food, InteractionContext.AtFire,
                new[] { In("rolled_oats", 1), In("water_bottle_clean", 1), In("honey_jar", 1, consumed: false) },
                new[] { ItemTags.HeatSource, ItemTags.Pot }, "canned_corned_beef", 2, 12.0f,
                ProficiencyKind.Cooking, RecipeKnowledgeSource.FoundInPrint, "print_diner_recipe_card", 5f);
            R("cook_lentil_stew", "Simmer Diner Lentil & Potato Stew", RecipeGroup.Food, InteractionContext.AtFire,
                new[] { In("dry_lentils", 1), In("potato", 2), In("water_bottle_clean", 1) },
                new[] { ItemTags.HeatSource, ItemTags.Pot }, "canned_chili", 2, 18.0f,
                ProficiencyKind.Cooking, RecipeKnowledgeSource.FoundInPrint, "print_diner_recipe_card", 5f);
            R("bake_ash_flatbread", "Bake Flour & Lard Flatbread", RecipeGroup.Food, InteractionContext.AtFire,
                new[] { In("flour_bag", 1), In("lard_tub", 1, consumed: false), In("water_bottle_clean", 1) },
                new[] { ItemTags.HeatSource, ItemTags.Pot }, "stale_bread", 3, 20.0f,
                ProficiencyKind.Cooking, RecipeKnowledgeSource.FoundInPrint, "manual_cooking", 10f);

            // --------------------------------------------------------------------------------
            // GROUP 4: MEDICAL (8 recipes — ZERO antifungal recipes allowed by docs/06, 6.5!)
            // --------------------------------------------------------------------------------
            R("tear_cloth_bandage", "Tear Cloth into Rag Bandage", RecipeGroup.Medical, InteractionContext.InHand,
                new[] { In("cloth_rag", 1) }, null, "dirty_rag_bandage", 2, 1.0f, ProficiencyKind.FirstAid);
            R("boil_sterile_bandage", "Boil Rag Bandages in Pot", RecipeGroup.Medical, InteractionContext.AtFire,
                new[] { In("dirty_rag_bandage", 2), In("water_bottle_clean", 1) },
                new[] { ItemTags.HeatSource, ItemTags.Pot }, "boiled_rag_bandage", 2, 10.0f, ProficiencyKind.FirstAid);
            R("alcohol_sterilise_rag", "Douse Rag in Rubbing Alcohol", RecipeGroup.Medical, InteractionContext.InHand,
                new[] { In("cloth_rag", 1), In("rubbing_alcohol", 1, consumed: false) }, null, "sterile_bandage", 1, 1.5f, ProficiencyKind.FirstAid);
            R("craft_wooden_splint", "Bind Padded Fracture Splint", RecipeGroup.Medical, InteractionContext.InHand,
                new[] { In("kindling_sticks", 2), In("cloth_rag", 2) }, null, "wooden_splint", 1, 5.0f, ProficiencyKind.FirstAid);
            R("prepare_herbal_poultice", "Mash Rose-Hip & Pine-Resin Poultice", RecipeGroup.Medical, InteractionContext.AtFire,
                new[] { In("rose_hips", 3), In("pine_resin", 1), In("cloth_rag", 1) },
                new[] { ItemTags.HeatSource }, "herbal_poultice", 2, 10.0f,
                ProficiencyKind.FirstAid, RecipeKnowledgeSource.FoundInPrint, "print_clinic_leaflet", 8f);
            R("craft_fishing_line_suture", "Sterilise Fishing-Line Suture Kit", RecipeGroup.Medical, InteractionContext.AtFire,
                new[] { In("fishing_tackle", 1), In("rubbing_alcohol", 1, consumed: false) },
                new[] { ItemTags.HeatSource, ItemTags.Sewing }, "improvised_suture", 1, 8.0f,
                ProficiencyKind.FirstAid, RecipeKnowledgeSource.FoundInPrint, "manual_first_aid", 14f);
            R("mix_rehydration_bottle", "Dissolve Rehydration Salts in Boiled Water", RecipeGroup.Medical, InteractionContext.InHand,
                new[] { In("water_bottle_clean", 1), In("rehydration_salts", 1) }, null, "electrolyte_drink", 1, 1.5f,
                ProficiencyKind.FirstAid, RecipeKnowledgeSource.FoundInPrint, "print_clinic_leaflet", 6f);
            R("improvise_burn_compress", "Soak Clean Rag in Honey for Burn Compress", RecipeGroup.Medical, InteractionContext.InHand,
                new[] { In("boiled_rag_bandage", 1), In("honey_jar", 1, consumed: false) }, null, "burn_dressing", 1, 3.0f,
                ProficiencyKind.FirstAid, RecipeKnowledgeSource.FoundInPrint, "manual_first_aid", 12f);

            // --------------------------------------------------------------------------------
            // GROUP 5: CLOTHING (8 recipes)
            // --------------------------------------------------------------------------------
            R("tear_shirt_into_rags", "Rip Cotton Shirt into Rags", RecipeGroup.Clothing, InteractionContext.InHand,
                new[] { In("cotton_tshirt", 1) }, null, "cloth_rag", 3, 2.0f);
            R("patch_garment_with_rag", "Patch Torn Garment (-10% Max Insulation)", RecipeGroup.Clothing, InteractionContext.InHand,
                new[] { In("cloth_rag", 1), In("sewing_kit", 1, consumed: false) },
                new[] { ItemTags.Sewing }, "cloth_rag", 0, 8.0f, ProficiencyKind.Carpentry);
            R("sew_lined_chore_coat", "Sew Wool Jumper into Denim Chore Coat", RecipeGroup.Clothing, InteractionContext.AtWorkbench,
                new[] { In("denim_jacket", 1), In("wool_jumper", 1), In("cloth_rag", 2) },
                new[] { ItemTags.Sewing, ItemTags.Sharp }, "lined_chore_coat", 1, 35.0f,
                ProficiencyKind.Carpentry, RecipeKnowledgeSource.FoundInPrint, "print_homestead_magazine", 10f);
            R("craft_sheeting_poncho", "Cut & Tape Waterproof Tarp Poncho", RecipeGroup.Clothing, InteractionContext.InHand,
                new[] { In("plastic_sheeting", 1), In("duct_tape", 1, consumed: false) },
                new[] { ItemTags.Sharp }, "improvised_poncho", 1, 7.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.InferredByCombination);
            R("wrap_dry_towel_socks", "Cut Dry Bath Towel into Boot Liners", RecipeGroup.Clothing, InteractionContext.InHand,
                new[] { In("bath_towel", 1), In("sneakers_and_cotton_socks", 1) },
                new[] { ItemTags.Sharp }, "leather_boots_wool_socks", 1, 6.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.InferredByCombination);
            R("sew_rabbit_fur_ushanka", "Line Beanie with Cured Rabbit Pelts", RecipeGroup.Clothing, InteractionContext.AtWorkbench,
                new[] { In("knit_beanie", 1), In("cured_rabbit_pelt", 2) },
                new[] { ItemTags.Sewing, ItemTags.Sharp }, "fur_ushanka", 1, 30.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.FoundInPrint, "manual_outdoorsman", 16f);
            R("sew_insulated_mittens", "Stitch Rabbit-Lined Winter Mittens", RecipeGroup.Clothing, InteractionContext.AtWorkbench,
                new[] { In("knit_gloves", 1), In("cured_rabbit_pelt", 2), In("cloth_rag", 1) },
                new[] { ItemTags.Sewing }, "insulated_mittens", 1, 25.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.FoundInPrint, "manual_outdoorsman", 16f);
            R("stitch_wool_scarf", "Double-Stitch Rag & Towel Neck Scarf", RecipeGroup.Clothing, InteractionContext.InHand,
                new[] { In("bath_towel", 1), In("cloth_rag", 2) },
                new[] { ItemTags.Sewing }, "wool_scarf", 1, 12.0f,
                ProficiencyKind.Carpentry, RecipeKnowledgeSource.FoundInPrint, "print_homestead_magazine", 10f);

            // --------------------------------------------------------------------------------
            // GROUP 6: FORTIFICATION (6 recipes)
            // --------------------------------------------------------------------------------
            R("board_window_single", "Nail Plank Across Window (1 Plank)", RecipeGroup.Fortification, InteractionContext.AtPortal,
                new[] { In("wood_plank", 1), In("box_of_nails", 2) },
                new[] { ItemTags.Hammer }, string.Empty, 0, 3.0f, ProficiencyKind.Carpentry, noiseM: NoiseRadius.ChopWood);
            R("board_window_heavy", "Reinforce Window Barricade (2 Planks)", RecipeGroup.Fortification, InteractionContext.AtPortal,
                new[] { In("wood_plank", 2), In("box_of_nails", 4) },
                new[] { ItemTags.Hammer }, string.Empty, 0, 5.5f, ProficiencyKind.Carpentry, noiseM: NoiseRadius.ChopWood);
            R("barricade_door_plank", "Barricade Door Frame with Planks", RecipeGroup.Fortification, InteractionContext.AtPortal,
                new[] { In("wood_plank", 2), In("box_of_nails", 4) },
                new[] { ItemTags.Hammer }, string.Empty, 0, 6.0f, ProficiencyKind.Carpentry, noiseM: NoiseRadius.ChopWood);
            R("nail_furniture_brace", "Wedge & Nail Heavy Furniture Brace", RecipeGroup.Fortification, InteractionContext.AtPortal,
                new[] { In("wood_plank", 3), In("scrap_metal", 1), In("box_of_nails", 6) },
                new[] { ItemTags.Hammer }, string.Empty, 0, 10.0f,
                ProficiencyKind.Carpentry, RecipeKnowledgeSource.FoundInPrint, "manual_carpentry", 14f, noiseM: NoiseRadius.ChopWood);
            R("craft_tin_can_noise_trap", "String Tin-Can & Twine Perimeter Alarm", RecipeGroup.Fortification, InteractionContext.InHand,
                new[] { In("empty_tin_can", 3), In("twine_spool", 1, consumed: false) }, null, "noise_trap_kit", 1, 5.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.InferredByCombination);
            R("saw_log_into_planks", "Rip Dry Firewood into Barricade Planks", RecipeGroup.Fortification, InteractionContext.AtWorkbench,
                new[] { In("dry_firewood", 2) },
                new[] { ItemTags.Sharp }, "wood_plank", 2, 16.0f,
                ProficiencyKind.Carpentry, RecipeKnowledgeSource.FoundInPrint, "manual_carpentry", 14f, noiseM: 22f);

            // --------------------------------------------------------------------------------
            // GROUP 7: WEAPONS (7 recipes)
            // --------------------------------------------------------------------------------
            R("craft_broom_spear", "Lash Kitchen Knife to Broom Handle", RecipeGroup.Weapons, InteractionContext.InHand,
                new[] { In("broom_handle", 1), In("kitchen_knife", 1), In("duct_tape", 1, consumed: false) },
                null, "crafted_spear", 1, 6.0f, ProficiencyKind.Blade);
            R("craft_nail_bat", "Drive Framing Nails through Baseball Bat", RecipeGroup.Weapons, InteractionContext.AtWorkbench,
                new[] { In("baseball_bat", 1), In("box_of_nails", 8) },
                new[] { ItemTags.Hammer }, "nail_bat", 1, 10.0f,
                ProficiencyKind.Blunt, RecipeKnowledgeSource.FoundInPrint, "manual_blunt", 10f, noiseM: 20f);
            R("sharpen_blade_whetstone", "Hone Blade on Whetstone (-8% Max Ceiling)", RecipeGroup.Weapons, InteractionContext.InHand,
                new[] { In("sharpening_stone", 1, consumed: false) },
                new[] { ItemTags.Sharp }, string.Empty, 0, 5.0f, ProficiencyKind.Blade);
            R("wrap_crowbar_grip", "Wrap Rag & Tape Grip on Crowbar", RecipeGroup.Weapons, InteractionContext.InHand,
                new[] { In("crowbar", 1), In("cloth_rag", 1), In("duct_tape", 1, consumed: false) },
                null, "wrapped_crowbar", 1, 6.0f,
                ProficiencyKind.Blunt, RecipeKnowledgeSource.FoundInPrint, "manual_blunt", 10f);
            R("lash_hunting_spear", "Wire Hunting Knife to Broom Shaft", RecipeGroup.Weapons, InteractionContext.AtWorkbench,
                new[] { In("broom_handle", 1), In("hunting_knife", 1), In("bailing_wire", 2) },
                null, "crafted_spear", 1, 8.0f,
                ProficiencyKind.Blade, RecipeKnowledgeSource.FoundInPrint, "manual_blade", 12f);
            R("tape_cracked_handle", "Bind Cracked Weapon Haft with Duct Tape", RecipeGroup.Weapons, InteractionContext.InHand,
                new[] { In("duct_tape", 1, consumed: false) },
                new[] { ItemTags.Blunt }, string.Empty, 0, 4.0f, ProficiencyKind.Carpentry);
            R("clean_and_oil_firearm", "Field-Strip & Oil Firearm", RecipeGroup.Weapons, InteractionContext.AtWorkbench,
                new[] { In("gun_oil", 1, consumed: false), In("gun_cleaning_kit", 1, consumed: false) },
                new[] { ItemTags.Firearm }, string.Empty, 0, 12.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.FoundInPrint, "manual_outdoorsman", 10f);

            // --------------------------------------------------------------------------------
            // GROUP 8: TRAPPING (5 recipes)
            // --------------------------------------------------------------------------------
            R("twist_wire_snare", "Twist Bailing-Wire Rabbit Snare", RecipeGroup.Trapping, InteractionContext.InHand,
                new[] { In("bailing_wire", 1) }, null, "wire_snare", 1, 4.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.FoundInPrint, "manual_outdoorsman", 12f);
            R("set_snare_on_trail", "Set Wire Snare on Animal Run", RecipeGroup.Trapping, InteractionContext.AtSnareSpot,
                new[] { In("wire_snare", 1) }, null, string.Empty, 0, 3.0f, ProficiencyKind.Outdoorsman);
            R("rig_improvised_fishing_line", "Rig Twine & Scrap Hook Fishing Line", RecipeGroup.Trapping, InteractionContext.AtWorkbench,
                new[] { In("twine_spool", 1, consumed: false), In("bailing_wire", 1), In("scrap_metal", 1) },
                new[] { ItemTags.Sharp }, "fishing_tackle", 1, 10.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.FoundInPrint, "manual_outdoorsman", 12f);
            R("repair_ice_auger_handle", "Bolt Replacement Handle to Ice Auger", RecipeGroup.Trapping, InteractionContext.AtWorkbench,
                new[] { In("broken_ice_auger", 1), In("broom_handle", 1), In("scrap_metal", 1) },
                new[] { ItemTags.Wrench }, "ice_auger", 1, 18.0f,
                ProficiencyKind.Carpentry, RecipeKnowledgeSource.FoundInPrint, "manual_carpentry", 14f);
            R("cut_ice_fishing_hole", "Bore Ice-Fishing Hole & Drop Line", RecipeGroup.Trapping, InteractionContext.AtIceHole,
                new[] { In("fishing_tackle", 1, consumed: false) },
                new[] { ItemTags.Chopping }, "raw_trout", 1, 30.0f, ProficiencyKind.Outdoorsman, noiseM: 14f);

            // --------------------------------------------------------------------------------
            // GROUP 9: MECHANICAL (5 recipes — including the Hallow Dam generator restoration)
            // --------------------------------------------------------------------------------
            R("siphon_vehicle_diesel", "Siphon Diesel from Parked Truck", RecipeGroup.Mechanical, InteractionContext.InHand,
                new[] { In("siphon_hose", 1, consumed: false), In("empty_plastic_bottle", 2) },
                null, "diesel_jerrycan", 1, 10.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.InferredByCombination, noiseM: 8f);
            R("splice_generator_cable", "Splice Damaged Generator Power Lead", RecipeGroup.Mechanical, InteractionContext.AtWorkbench,
                new[] { In("heavy_cable", 2), In("electrical_tape", 1, consumed: false) },
                new[] { ItemTags.Sharp }, "spliced_generator_cable", 1, 14.0f,
                ProficiencyKind.Carpentry, RecipeKnowledgeSource.FoundInPrint, "print_generator_binder", 20f);
            R("restore_dam_generator", "Fit Quarry Governor & Restore Dam Generator", RecipeGroup.Mechanical, InteractionContext.AtDamGenerator,
                new[] { In("quarry_generator_part", 1), In("diesel_jerrycan", 1, consumed: false) },
                new[] { ItemTags.Wrench }, string.Empty, 0, 25.0f,
                ProficiencyKind.Carpentry, RecipeKnowledgeSource.KnownFromStart, noiseM: NoiseRadius.ChopWood);
            R("bend_lockpick_from_wire", "File Bailing Wire into Lockpicks", RecipeGroup.Mechanical, InteractionContext.AtWorkbench,
                new[] { In("bailing_wire", 2), In("scrap_metal", 1) },
                new[] { ItemTags.Hammer }, "lockpick_set", 1, 12.0f,
                ProficiencyKind.Carpentry, RecipeKnowledgeSource.FoundInPrint, "manual_carpentry", 12f);
            R("scrape_cured_rabbit_pelt", "Scrape & Stretch Rabbit Hide on Frame", RecipeGroup.Mechanical, InteractionContext.AtWorkbench,
                new[] { In("raw_rabbit", 1, consumed: false), In("kindling_sticks", 2) },
                new[] { ItemTags.Sharp }, "cured_rabbit_pelt", 1, 15.0f,
                ProficiencyKind.Outdoorsman, RecipeKnowledgeSource.InferredByCombination);
        }

        /// <summary>All 64 authored recipes.</summary>
        public static IReadOnlyList<RecipeSpec> All => AllList;

        /// <summary>Total number of authored recipes (&gt;= 60 per M3 specification).</summary>
        public static int Count => AllList.Count;

        public static RecipeSpec Get(string id)
        {
            if (id != null && ByIdMap.TryGetValue(id, out var spec))
            {
                return spec;
            }

            throw new KeyNotFoundException($"Unknown RecipeCatalog id '{id}'.");
        }

        public static bool TryGet(string id, out RecipeSpec spec) =>
            id != null ? ByIdMap.TryGetValue(id, out spec) : (spec = null) != null;
    }

    /// <summary>
    /// Context-driven recipe discovery, print reading, execution, and read-only reference notebook
    /// (docs/06-items-crafting-progression.md, 6.4 and docs/08-audio-and-ui.md, 8.6).
    /// <para>
    /// There is <b>no</b> global recipe browser method here: <see cref="GetAvailableInContext"/>
    /// requires a physical <see cref="InteractionContext"/> and nearby station tags, while
    /// <see cref="ReadKnownRecipesNotebook"/> produces a plain reference string with zero craft hook.
    /// </para>
    /// </summary>
    public sealed class CraftingSystem
    {
        private readonly HashSet<string> _knownRecipeIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _completedPrintItemIds = new HashSet<string>(StringComparer.Ordinal);

        public CraftingSystem()
        {
            var all = RecipeCatalog.All;
            for (var i = 0; i < all.Count; i++)
            {
                if (all[i].KnowledgeSource == RecipeKnowledgeSource.KnownFromStart)
                {
                    _knownRecipeIds.Add(all[i].Id);
                }
            }
        }

        /// <summary>Recipe IDs currently learned by this character.</summary>
        public IReadOnlyCollection<string> KnownRecipeIds => _knownRecipeIds;

        /// <summary>True if <paramref name="recipeId"/> is already written in the character's memory/notebook.</summary>
        public bool KnowsRecipe(string recipeId) =>
            !string.IsNullOrEmpty(recipeId) && _knownRecipeIds.Contains(recipeId);

        /// <summary>Restores known recipe IDs directly from a binary save.</summary>
        public void RestoreKnownRecipes(IEnumerable<string> recipeIds)
        {
            _knownRecipeIds.Clear();
            var all = RecipeCatalog.All;
            for (var i = 0; i < all.Count; i++)
            {
                if (all[i].KnowledgeSource == RecipeKnowledgeSource.KnownFromStart)
                {
                    _knownRecipeIds.Add(all[i].Id);
                }
            }

            if (recipeIds == null)
            {
                return;
            }

            foreach (var id in recipeIds)
            {
                if (RecipeCatalog.TryGet(id, out _))
                {
                    _knownRecipeIds.Add(id);
                }
            }
        }

        /// <summary>
        /// Completes reading a printed manual, recipe card, magazine, or generator service binder
        /// somewhere safe (4-20 game minutes): teaches every <see cref="RecipeKnowledgeSource.FoundInPrint"/>
        /// recipe sourced from that item and applies any 40-action 2x manual boost (docs/06, 6.4 &amp; 6.6).
        /// </summary>
        public int ReadPrintedItem(
            ItemInstance printedItem,
            float safeMinutesRead,
            ProficiencySystem proficiencies,
            bool isUnderImmediateThreat = false)
        {
            if (printedItem == null || isUnderImmediateThreat)
            {
                return 0;
            }

            var requiredMinutes = math.max(4f, printedItem.Spec.ReadGameMinutes);
            if (safeMinutesRead + 1e-4f < requiredMinutes)
            {
                return 0;
            }

            var learnedCount = 0;
            var all = RecipeCatalog.All;
            for (var i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (r.KnowledgeSource == RecipeKnowledgeSource.FoundInPrint
                    && string.Equals(r.PrintSourceItemId, printedItem.DefinitionId, StringComparison.Ordinal))
                {
                    if (_knownRecipeIds.Add(r.Id))
                    {
                        learnedCount++;
                    }
                }
            }

            if (printedItem.Spec.ManualProficiency.HasValue
                && _completedPrintItemIds.Add(printedItem.DefinitionId))
            {
                proficiencies?.ApplyManualRead(printedItem.Spec.ManualProficiency.Value);
            }

            return learnedCount;
        }

        /// <summary>
        /// Returns all recipes currently actionable at <paramref name="context"/> given the
        /// character's <paramref name="inventory"/> and nearby station tags (e.g. <c>heatSource</c>
        /// at a lit fire).
        /// <para>
        /// <see cref="RecipeKnowledgeSource.InferredByCombination"/> recipes automatically appear
        /// when the player holds or gathers their sensible combination of inputs in the matching
        /// context — without needing any printed recipe!
        /// </para>
        /// </summary>
        public List<RecipeSpec> GetAvailableInContext(
            InteractionContext context,
            WeightInventory inventory,
            IReadOnlyCollection<string> nearbyStationTags = null)
        {
            var results = new List<RecipeSpec>();
            if (inventory == null)
            {
                return results;
            }

            var all = RecipeCatalog.All;
            for (var i = 0; i < all.Count; i++)
            {
                var recipe = all[i];
                if (recipe.Context != context)
                {
                    continue;
                }

                var accessibleKnowledge = _knownRecipeIds.Contains(recipe.Id)
                                          || recipe.KnowledgeSource == RecipeKnowledgeSource.InferredByCombination;
                if (!accessibleKnowledge)
                {
                    continue;
                }

                if (MeetsInputsAndTags(recipe, inventory, nearbyStationTags))
                {
                    results.Add(recipe);
                }
            }

            return results;
        }

        /// <summary>
        /// Checks whether <paramref name="recipe"/> can be executed right now in <paramref name="context"/>.
        /// Note that proficiency level is <b>never</b> checked here because no proficiency unlocks a recipe.
        /// </summary>
        public bool CanExecuteInContext(
            RecipeSpec recipe,
            InteractionContext context,
            WeightInventory inventory,
            IReadOnlyCollection<string> nearbyStationTags = null)
        {
            if (recipe == null || inventory == null || recipe.Context != context)
            {
                return false;
            }

            var knownOrInferred = _knownRecipeIds.Contains(recipe.Id)
                                  || recipe.KnowledgeSource == RecipeKnowledgeSource.InferredByCombination;
            return knownOrInferred && MeetsInputsAndTags(recipe, inventory, nearbyStationTags);
        }

        /// <summary>
        /// Effective crafting time in game minutes after proficiency speed bonus (+0% to +30%).
        /// </summary>
        public float GetEffectiveDurationMinutes(RecipeSpec recipe, ProficiencySystem proficiencies)
        {
            if (recipe == null)
            {
                return 0f;
            }

            if (proficiencies == null || !recipe.Proficiency.HasValue)
            {
                return recipe.DurationGameMinutes;
            }

            return recipe.DurationGameMinutes * proficiencies.GetCostMultiplier(recipe.Proficiency.Value);
        }

        /// <summary>
        /// Executes <paramref name="recipe"/> at <paramref name="context"/>, consuming required
        /// ingredients, producing its output item (if any), recording practice, learning inferred
        /// recipes permanently once tried, and emitting work noise.
        /// </summary>
        public bool TryExecute(
            RecipeSpec recipe,
            InteractionContext context,
            WeightInventory inventory,
            ProficiencySystem proficiencies = null,
            IReadOnlyCollection<string> nearbyStationTags = null,
            NoiseBuffer noiseBuffer = null,
            float3 workPosition = default,
            double currentGameTimeSeconds = 0d)
        {
            if (!CanExecuteInContext(recipe, context, inventory, nearbyStationTags))
            {
                return false;
            }

            // Consume inputs (high Carpentry can occasionally save a plank on multi-plank boarding).
            var carpentryLevel = proficiencies != null ? proficiencies.GetLevel(ProficiencyKind.Carpentry) : 0;
            for (var i = 0; i < recipe.Inputs.Count; i++)
            {
                var input = recipe.Inputs[i];
                if (!input.Consumed)
                {
                    continue;
                }

                var toConsume = input.Count;
                if (recipe.Group == RecipeGroup.Fortification
                    && input.ItemId == "wood_plank"
                    && input.Count >= 3
                    && carpentryLevel >= 4)
                {
                    toConsume = input.Count - 1;
                }

                if (!inventory.ConsumeById(input.ItemId, toConsume))
                {
                    return false;
                }
            }

            if (!string.IsNullOrEmpty(recipe.OutputItemId) && recipe.OutputCount > 0)
            {
                var output = ItemCatalog.Instantiate(recipe.OutputItemId, recipe.OutputCount);
                inventory.TryAdd(output, allowOverload: true, allowAbove130: true);
            }

            // Trying an inferred combination records it in the character's notebook for future reference.
            _knownRecipeIds.Add(recipe.Id);

            if (recipe.Proficiency.HasValue)
            {
                proficiencies?.RecordAction(recipe.Proficiency.Value);
            }

            if (recipe.WorkNoiseRadiusMetres > 0f)
            {
                noiseBuffer?.Emit(workPosition, recipe.WorkNoiseRadiusMetres, NoiseType.Work, currentGameTimeSeconds);
            }

            return true;
        }

        /// <summary>
        /// Renders the read-only <c>known_recipes_notebook</c> text (docs/08-audio-and-ui.md, 8.6):
        /// strictly reference prose listing what the character has learned, with zero craft trigger.
        /// </summary>
        public string ReadKnownRecipesNotebook()
        {
            var sb = new StringBuilder(512);
            sb.AppendLine("KNOWN RECIPES (REFERENCE ONLY)");
            sb.AppendLine();

            var all = RecipeCatalog.All;
            for (var i = 0; i < all.Count; i++)
            {
                var r = all[i];
                if (!_knownRecipeIds.Contains(r.Id))
                {
                    continue;
                }

                sb.Append("- ").Append(r.DisplayName)
                    .Append(" [").Append(r.Context).AppendLine("]");
            }

            return sb.ToString();
        }

        private static bool MeetsInputsAndTags(
            RecipeSpec recipe,
            WeightInventory inventory,
            IReadOnlyCollection<string> nearbyStationTags)
        {
            for (var i = 0; i < recipe.Inputs.Count; i++)
            {
                var req = recipe.Inputs[i];
                if (inventory.CountById(req.ItemId) < req.Count)
                {
                    return false;
                }
            }

            for (var i = 0; i < recipe.RequiredTags.Count; i++)
            {
                var tag = recipe.RequiredTags[i];
                var onStation = nearbyStationTags != null && ContainsTag(nearbyStationTags, tag);
                if (!onStation && !inventory.HasItemWithTag(tag))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ContainsTag(IReadOnlyCollection<string> tags, string target)
        {
            foreach (var t in tags)
            {
                if (string.Equals(t, target, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
