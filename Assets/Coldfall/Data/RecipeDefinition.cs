using System;
using UnityEngine;

namespace Coldfall.Data
{
    /// <summary>
    /// The nine recipe groups of docs/06-items-crafting-progression.md, 6.4.
    /// </summary>
    public enum RecipeGroupData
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
    /// Physical interaction site through which a <see cref="RecipeDefinition"/> becomes reachable (docs/06, 6.4).
    /// </summary>
    public enum InteractionContextData
    {
        InHand = 0,
        AtFire = 1,
        AtWorkbench = 2,
        AtPortal = 3,
        AtDamGenerator = 4,
        AtSnareSpot = 5,
        AtIceHole = 6,
    }

    /// <summary>
    /// How the character learns a recipe (docs/06, 6.4).
    /// </summary>
    public enum RecipeKnowledgeSourceData
    {
        KnownFromStart = 0,
        FoundInPrint = 1,
        InferredByCombination = 2,
    }

    /// <summary>
    /// Proficiency governing a recipe's speed, yield, or material efficiency (docs/06, 6.6).
    /// </summary>
    public enum ProficiencyKindData
    {
        None = 0,
        Carpentry = 1,
        FirstAid = 2,
        Cooking = 3,
        Blunt = 4,
        Blade = 5,
        Outdoorsman = 6,
    }

    /// <summary>
    /// One input item requirement on a <see cref="RecipeDefinition"/>.
    /// </summary>
    [Serializable]
    public struct RecipeInputDefinition
    {
        [Tooltip("Stable ItemDefinition.id consumed or required by this recipe.")]
        public string itemId;

        [Min(1)]
        [Tooltip("Units or stack count required.")]
        public int count;

        [Tooltip("True if the input is consumed on completion; false if kept (e.g. a pot or tool).")]
        public bool consumed;
    }

    /// <summary>
    /// Immutable authored data for one context-driven crafting recipe (docs/06-items-crafting-progression.md,
    /// 6.4 and docs/09-technical-architecture.md, 9.6). Pure data, zero simulation logic.
    /// </summary>
    [CreateAssetMenu(menuName = "Coldfall/Data/Recipe Definition", fileName = "Recipe_")]
    public sealed class RecipeDefinition : ScriptableObject
    {
        [Header("Identity & Context")]
        [Tooltip("Stable recipe identifier; never reused.")]
        public string id = string.Empty;

        [Tooltip("Localized verb phrase shown in the contextual interaction menu or fire radial.")]
        public string displayName = string.Empty;

        public RecipeGroupData group = RecipeGroupData.FireAndFuel;

        public InteractionContextData context = InteractionContextData.InHand;

        [Header("Requirements & Output")]
        public RecipeInputDefinition[] inputs = Array.Empty<RecipeInputDefinition>();

        [Tooltip("Tool/station tags that must be in reach: sharp, heatSource, sewing, hammer, wrench, pot.")]
        public string[] requiredTags = Array.Empty<string>();

        [Tooltip("Output item id produced on completion (empty for pure world-state actions like boarding a portal or repairing the dam generator).")]
        public string outputItemId = string.Empty;

        [Min(0)]
        public int outputCount = 1;

        [Min(0.1f)]
        [Tooltip("Base crafting duration in game minutes before proficiency scaling.")]
        public float durationGameMinutes = 5f;

        [Header("Progression & Discovery (docs/06, 6.4 & 6.6)")]
        public ProficiencyKindData proficiency = ProficiencyKindData.None;

        public RecipeKnowledgeSourceData knowledgeSource = RecipeKnowledgeSourceData.KnownFromStart;

        [Tooltip("ItemDefinition.id of the manual, magazine, recipe card, or service binder that teaches this recipe.")]
        public string printSourceItemId = string.Empty;

        [Range(0f, 30f)]
        [Tooltip("Safe reading time in game minutes (4-20 min for FoundInPrint recipes).")]
        public float readMinutes = 10f;
    }
}
