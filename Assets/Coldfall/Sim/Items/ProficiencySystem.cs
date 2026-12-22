using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// The six learn-by-doing proficiencies of docs/06-items-crafting-progression.md, 6.6.
    /// <para>
    /// Pillar 4 requires that the character never become powerful: proficiency removes early-game
    /// fumbling up to a hard +30% ceiling at level 5, never raises melee damage, and never
    /// unlocks any recipe, action, or interaction.
    /// </para>
    /// </summary>
    public enum ProficiencyKind : byte
    {
        /// <summary>Boarding, barricading, repairing, splitting wood -> barricade health, plank conservation, action speed.</summary>
        Carpentry = 0,

        /// <summary>Bandaging, suturing, splinting, administering doses -> treatment success, bandage effectiveness, bleed stop speed.</summary>
        FirstAid = 1,

        /// <summary>Cooking, preserving, boiling -> calorie yield, lower burn chance, preserved-food timers.</summary>
        Cooking = 2,

        /// <summary>Melee hits with blunt weapons -> swing speed, stamina per swing, knockback. NEVER damage.</summary>
        Blunt = 3,

        /// <summary>Melee hits with bladed weapons -> swing speed, stamina per swing, durability conservation. NEVER damage.</summary>
        Blade = 4,

        /// <summary>Snaring, fishing, foraging, bad-weather navigation -> trap/forage yield, slight wind-chill resistance.</summary>
        Outdoorsman = 5,
    }

    /// <summary>
    /// The five flat character-creation starting traits of docs/06-items-crafting-progression.md, 6.6.
    /// Five buttons, no point buy, sixty seconds from main menu to the valley.
    /// </summary>
    public enum StartingTrait : byte
    {
        /// <summary>All proficiencies start at 0, plus +10% faster practice gain everywhere.</summary>
        NothingInParticular = 0,

        /// <summary>Starts at Carpentry level 2 (80 actions).</summary>
        Carpenter = 1,

        /// <summary>Starts at First aid level 2 (80 actions).</summary>
        Nurse = 2,

        /// <summary>Starts at Cooking level 2 (80 actions).</summary>
        LineCook = 3,

        /// <summary>Starts at Outdoorsman level 2 (80 actions).</summary>
        Hunter = 4,
    }

    /// <summary>
    /// Tracks practice counts, manual 2x boosts, levels 0..5, and the hard +30% progression
    /// ceiling for all six <see cref="ProficiencyKind"/> skills (docs/06, 6.6 and M3 criterion 4).
    /// </summary>
    public sealed class ProficiencySystem
    {
        /// <summary>Total number of proficiencies in the game.</summary>
        public const int ProficiencyCount = 6;

        /// <summary>Maximum proficiency level.</summary>
        public const int MaxLevel = 5;

        /// <summary>Bonus granted per level (+6% per level, +30% at level 5).</summary>
        public const float BonusPerLevel = 0.06f;

        /// <summary>Hard progression cap (+30%) across the entire game (docs/06, 6.6).</summary>
        public const float HardCapBonus = 0.30f;

        /// <summary>Number of boosted actions granted when reading a skill manual (docs/06, 6.6).</summary>
        public const int ManualBoostActions = 40;

        /// <summary>Practice multiplier while a manual boost is active.</summary>
        public const float ManualPracticeMultiplier = 2.0f;

        /// <summary>Global practice gain multiplier for <see cref="StartingTrait.NothingInParticular"/>.</summary>
        public const float NothingInParticularPracticeMultiplier = 1.10f;

        /// <summary>
        /// Cumulative practice thresholds for levels 0..5 verbatim from docs/06, 6.6:
        /// 0, 25, 80, 200, 450, 900.
        /// </summary>
        public static readonly int[] LevelThresholds = { 0, 25, 80, 200, 450, 900 };

        public static readonly ProficiencyKind[] AllKinds =
        {
            ProficiencyKind.Carpentry,
            ProficiencyKind.FirstAid,
            ProficiencyKind.Cooking,
            ProficiencyKind.Blunt,
            ProficiencyKind.Blade,
            ProficiencyKind.Outdoorsman,
        };

        private readonly float[] _practicePoints = new float[ProficiencyCount];
        private readonly int[] _manualBoostRemaining = new int[ProficiencyCount];

        /// <summary>Chosen starting trait for this run.</summary>
        public StartingTrait Trait { get; private set; }

        /// <summary>Creates a proficiency tracker initialised with <paramref name="trait"/>.</summary>
        public ProficiencySystem(StartingTrait trait = StartingTrait.NothingInParticular)
        {
            ApplyStartingTrait(trait);
        }

        /// <summary>Resets and applies one of the five starting traits of docs/06, 6.6.</summary>
        public void ApplyStartingTrait(StartingTrait trait)
        {
            Trait = trait;
            Array.Clear(_practicePoints, 0, _practicePoints.Length);
            Array.Clear(_manualBoostRemaining, 0, _manualBoostRemaining.Length);

            switch (trait)
            {
                case StartingTrait.Carpenter:
                    _practicePoints[(int)ProficiencyKind.Carpentry] = LevelThresholds[2];
                    break;
                case StartingTrait.Nurse:
                    _practicePoints[(int)ProficiencyKind.FirstAid] = LevelThresholds[2];
                    break;
                case StartingTrait.LineCook:
                    _practicePoints[(int)ProficiencyKind.Cooking] = LevelThresholds[2];
                    break;
                case StartingTrait.Hunter:
                    _practicePoints[(int)ProficiencyKind.Outdoorsman] = LevelThresholds[2];
                    break;
            }
        }

        /// <summary>Cumulative practice points accumulated in <paramref name="kind"/>.</summary>
        public float GetPracticePoints(ProficiencyKind kind) => _practicePoints[(int)kind];

        /// <summary>Remaining 2x manual-boosted actions on <paramref name="kind"/>.</summary>
        public int GetManualBoostActionsRemaining(ProficiencyKind kind) => _manualBoostRemaining[(int)kind];

        /// <summary>Directly restores practice and manual-boost state from a binary save.</summary>
        public void SetRawState(ProficiencyKind kind, float practicePoints, int manualBoostRemaining)
        {
            var idx = (int)kind;
            _practicePoints[idx] = math.max(0f, practicePoints);
            _manualBoostRemaining[idx] = math.max(0, manualBoostRemaining);
        }

        /// <summary>
        /// Current discrete proficiency level (0..5) derived from cumulative practice thresholds.
        /// </summary>
        public int GetLevel(ProficiencyKind kind)
        {
            var pts = _practicePoints[(int)kind];
            var level = 0;
            for (var i = 1; i <= MaxLevel; i++)
            {
                if (pts + 1e-4f >= LevelThresholds[i])
                {
                    level = i;
                }
                else
                {
                    break;
                }
            }

            return level;
        }

        /// <summary>
        /// Cumulative fractional bonus in [0.00, 0.30] (+6% per level, hard-capped at +30%).
        /// </summary>
        public float GetBonus(ProficiencyKind kind)
        {
            var level = GetLevel(kind);
            return math.min(HardCapBonus, level * BonusPerLevel);
        }

        /// <summary>
        /// Efficiency multiplier in [1.00, 1.30] (e.g. barricade health, swing speed, yield).
        /// Never exceeds 1.30f (M3 exit criterion 4).
        /// </summary>
        public float GetEfficiencyMultiplier(ProficiencyKind kind) => 1f + GetBonus(kind);

        /// <summary>
        /// Cost or duration multiplier in [1 / 1.30, 1.00] (e.g. stamina per swing, action time,
        /// blade durability wear, planks consumed).
        /// </summary>
        public float GetCostMultiplier(ProficiencyKind kind) => 1f / GetEfficiencyMultiplier(kind);

        /// <summary>
        /// Melee damage multiplier contributed by <see cref="ProficiencyKind.Blunt"/> or
        /// <see cref="ProficiencyKind.Blade"/>.
        /// <para>
        /// <b>Architectural rule (docs/06, 6.6 &amp; M3 exit criterion 4):</b> No proficiency ever
        /// changes damage. This returns identically <c>1.0f</c> at every level 0..5.
        /// </para>
        /// </summary>
        public float GetMeleeDamageMultiplier(ProficiencyKind weaponProficiency) => 1f;

        /// <summary>
        /// True if any recipe, action, or interaction is gated behind proficiency level.
        /// Always <c>false</c> per docs/06, 6.6 ("no proficiency unlocks a recipe, an action, or an interaction").
        /// </summary>
        public bool UnlocksAnyRecipeOrAction(ProficiencyKind kind) => false;

        /// <summary>
        /// Records completed practice actions in <paramref name="kind"/>, consuming manual 2x
        /// boost charges if active and applying the +10% <see cref="StartingTrait.NothingInParticular"/>
        /// practice rate when selected.
        /// </summary>
        public void RecordAction(ProficiencyKind kind, int actionCount = 1)
        {
            if (actionCount <= 0)
            {
                return;
            }

            var idx = (int)kind;
            var traitScale = Trait == StartingTrait.NothingInParticular
                ? NothingInParticularPracticeMultiplier
                : 1f;

            for (var i = 0; i < actionCount; i++)
            {
                var manualScale = 1f;
                if (_manualBoostRemaining[idx] > 0)
                {
                    manualScale = ManualPracticeMultiplier;
                    _manualBoostRemaining[idx]--;
                }

                _practicePoints[idx] += 1f * traitScale * manualScale;
            }
        }

        /// <summary>
        /// Applies a read paperback manual: doubles practice gain for the next 40 actions
        /// in <paramref name="kind"/> (docs/06, 6.6).
        /// </summary>
        public void ApplyManualRead(ProficiencyKind kind)
        {
            var idx = (int)kind;
            _manualBoostRemaining[idx] += ManualBoostActions;
        }

        /// <summary>
        /// Non-numeric fiction word printed on <see cref="ConditionCard"/> (docs/06, 6.6 &amp;
        /// docs/08, 8.5): <c>clumsy</c>, <c>practised</c>, or <c>competent</c>. Never contains digits.
        /// </summary>
        public string GetConditionCardWord(ProficiencyKind kind) => WordForLevel(GetLevel(kind));

        /// <summary>Maps level 0..5 to its non-numeric condition-card word.</summary>
        public static string WordForLevel(int level)
        {
            if (level >= 4)
            {
                return "competent";
            }

            return level >= 2 ? "practised" : "clumsy";
        }

        /// <summary>Human-readable label used on the condition card.</summary>
        public static string LabelFor(ProficiencyKind kind)
        {
            switch (kind)
            {
                case ProficiencyKind.Carpentry:
                    return "Carpentry";
                case ProficiencyKind.FirstAid:
                    return "First aid";
                case ProficiencyKind.Cooking:
                    return "Cooking";
                case ProficiencyKind.Blunt:
                    return "Blunt";
                case ProficiencyKind.Blade:
                    return "Blade";
                case ProficiencyKind.Outdoorsman:
                    return "Outdoors";
                default:
                    return kind.ToString();
            }
        }

        /// <summary>Appends non-numeric proficiency lines to a <see cref="ConditionReport"/>.</summary>
        public void PopulateConditionCardLines(List<ConditionLine> destination)
        {
            if (destination == null)
            {
                return;
            }

            for (var i = 0; i < AllKinds.Length; i++)
            {
                var kind = AllKinds[i];
                destination.Add(new ConditionLine(LabelFor(kind), new[] { GetConditionCardWord(kind) }));
            }
        }
    }
}
