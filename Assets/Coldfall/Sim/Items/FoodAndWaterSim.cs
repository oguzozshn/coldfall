using System;
using System.Collections.Generic;
using Unity.Mathematics;
using Random = Unity.Mathematics.Random;

namespace Coldfall.Sim
{
    /// <summary>
    /// The seven food states of docs/03-survival-systems.md, 3.9.
    /// </summary>
    public enum FoodState : byte
    {
        /// <summary>Full authored calories, no poisoning risk.</summary>
        Fresh = 0,

        /// <summary>-20% calories.</summary>
        Stale = 1,

        /// <summary>-50% calories, 45% food-poisoning risk.</summary>
        Spoiled = 2,

        /// <summary>Inedible by default; 95% food-poisoning risk if forced down.</summary>
        Rotten = 3,

        /// <summary>Spoilage paused below 0 degC; must be thawed before cooking.</summary>
        Frozen = 4,

        /// <summary>+15% calories, poisoning risk cleared, shorter post-cook spoilage timer.</summary>
        Cooked = 5,

        /// <summary>-40% calories, no poisoning risk.</summary>
        Burnt = 6,
    }

    /// <summary>
    /// The three water purity states of docs/03-survival-systems.md, 3.9.
    /// </summary>
    public enum WaterQuality : byte
    {
        /// <summary>Ponds, rain barrels, snowmelt, toilets: 65% dysentery risk.</summary>
        Tainted = 0,

        /// <summary>Boiled (8 game minutes in a pot over heat) or purified: safe.</summary>
        Treated = 1,

        /// <summary>Municipal taps prior to the day-10 water mains failure: safe while active.</summary>
        Mains = 2,
    }

    /// <summary>
    /// Outcome of eating a food item or drinking water.
    /// </summary>
    public readonly struct ConsumptionOutcome
    {
        public bool Consumed { get; }
        public float CaloriesGained { get; }
        public float HydrationGained { get; }
        public float CoreTempDeltaCelsius { get; }
        public bool ContractedFoodPoisoning { get; }
        public bool ContractedDysentery { get; }

        public ConsumptionOutcome(
            bool consumed,
            float caloriesGained,
            float hydrationGained,
            float coreTempDeltaCelsius,
            bool contractedFoodPoisoning,
            bool contractedDysentery)
        {
            Consumed = consumed;
            CaloriesGained = caloriesGained;
            HydrationGained = hydrationGained;
            CoreTempDeltaCelsius = coreTempDeltaCelsius;
            ContractedFoodPoisoning = contractedFoodPoisoning;
            ContractedDysentery = contractedDysentery;
        }
    }

    /// <summary>
    /// Food spoilage, cooking, snow eating, water boiling, rain barrels, snares, ice fishing,
    /// and foraging simulation (docs/03-survival-systems.md, 3.2 and 3.9).
    /// </summary>
    public static class FoodAndWaterSim
    {
        /// <summary>Food-poisoning probability when eating <see cref="FoodState.Spoiled"/> food (docs/03, 3.9).</summary>
        public const float SpoiledFoodPoisoningChance = 0.45f;

        /// <summary>Food-poisoning probability when forcing down <see cref="FoodState.Rotten"/> food (docs/03, 3.9).</summary>
        public const float RottenFoodPoisoningChance = 0.95f;

        /// <summary>Dysentery probability when drinking <see cref="WaterQuality.Tainted"/> water (docs/03, 3.9).</summary>
        public const float TaintedWaterDysenteryChance = 0.65f;

        /// <summary>Required pot-boiling time over a lit heat source to purify tainted water (docs/03, 3.9).</summary>
        public const float BoilDurationGameMinutes = 8f;

        /// <summary>Core heat lost when eating 1 litre of unmelted snow (docs/03, 3.2).</summary>
        public const float UnmeltedSnowCoreCelsiusLossPerLitre = 4f;

        /// <summary>Minimum hours before a placed snare can yield a rabbit (docs/03, 3.9).</summary>
        public const float SnareMinCheckHours = 6f;

        /// <summary>
        /// Returns effective kilocalories yielded by a food item in <paramref name="state"/>
        /// (docs/03-survival-systems.md, 3.9).
        /// </summary>
        public static float EffectiveCaloriesFor(float baseCalories, FoodState state)
        {
            if (baseCalories <= 0f)
            {
                return 0f;
            }

            switch (state)
            {
                case FoodState.Fresh:
                case FoodState.Frozen:
                    return baseCalories;
                case FoodState.Stale:
                    return baseCalories * 0.80f;
                case FoodState.Spoiled:
                    return baseCalories * 0.50f;
                case FoodState.Rotten:
                    return baseCalories * 0.15f;
                case FoodState.Cooked:
                    return baseCalories * 1.15f;
                case FoodState.Burnt:
                    return baseCalories * 0.60f;
                default:
                    return baseCalories;
            }
        }

        /// <summary>
        /// Advances ambient spoilage and sub-zero freezing on an <see cref="ItemInstance"/>
        /// over <paramref name="gameHours"/> (docs/03, 3.9 and docs/06, 6.2).
        /// </summary>
        public static void StepFoodStorage(
            ItemInstance item,
            float gameHours,
            float ambientCelsius,
            bool insidePoweredFridge = false,
            bool insidePoweredFreezer = false)
        {
            if (item == null || gameHours <= 0f)
            {
                return;
            }

            // Recurse into portable bags/containers.
            var contents = item.Contents;
            for (var i = 0; i < contents.Count; i++)
            {
                StepFoodStorage(contents[i], gameHours, ambientCelsius, insidePoweredFridge, insidePoweredFreezer);
            }

            if (!item.Spec.IsPerishable)
            {
                return;
            }

            // Below 0 degC (or inside a powered chest freezer) food freezes solid and stops spoiling.
            if (insidePoweredFreezer || ambientCelsius < 0f)
            {
                item.IsFrozen = true;
                if (item.FoodState != FoodState.Rotten)
                {
                    item.FoodState = FoodState.Frozen;
                }

                return;
            }

            // Thawing when brought back above 0 degC.
            if (item.IsFrozen && ambientCelsius > 1.0f)
            {
                item.IsFrozen = false;
                item.FoodState = DeriveUnfrozenState(item.SpoilProgress, wasCooked: false);
            }

            if (item.IsFrozen || item.FoodState == FoodState.Rotten)
            {
                return;
            }

            // Spoilage scales with ambient relative to 20 degC; a powered fridge slows spoilage 8x.
            float tempRate;
            if (insidePoweredFridge)
            {
                tempRate = 0.125f;
            }
            else
            {
                // Q10-like curve anchored at 1.0 at 20 degC, ~0.35 at 4 degC, ~1.5 at 28 degC.
                tempRate = math.clamp(math.pow(2f, (ambientCelsius - 20f) / 10f), 0.15f, 2.5f);
            }

            // Cooked food has a shorter new spoilage timer (1.5x faster than raw baseline if perishable).
            var cookedRate = item.FoodState == FoodState.Cooked ? 1.5f : 1f;
            var delta = (gameHours * tempRate * cookedRate) / math.max(1f, item.Spec.SpoilHours);
            item.SpoilProgress = math.clamp(item.SpoilProgress + delta, 0f, 1f);

            if (item.FoodState != FoodState.Cooked && item.FoodState != FoodState.Burnt
                || item.SpoilProgress >= 0.45f)
            {
                item.FoodState = DeriveUnfrozenState(item.SpoilProgress, item.FoodState == FoodState.Cooked);
            }
        }

        /// <summary>
        /// Thaws a frozen food item beside a fire or inside a warm room so it can be cooked.
        /// </summary>
        public static bool TryThaw(ItemInstance item, float ambientCelsius)
        {
            if (item == null || !item.IsFrozen || ambientCelsius <= 0f)
            {
                return false;
            }

            item.IsFrozen = false;
            item.FoodState = DeriveUnfrozenState(item.SpoilProgress, wasCooked: false);
            return true;
        }

        /// <summary>
        /// Attempts to cook a food item over a lit heat source. Frozen food cannot be cooked
        /// until thawed (docs/03, 3.9). Cooking proficiency reduces burn risk and boosts yield.
        /// </summary>
        public static bool TryCook(
            ItemInstance item,
            bool hasHeatSource,
            ProficiencySystem proficiencies,
            ref Random rng,
            bool unattendedTooLong = false)
        {
            if (item == null || !hasHeatSource || item.IsFrozen || item.FoodState == FoodState.Rotten)
            {
                return false;
            }

            if (item.Spec.Category != ItemCategory.Food && item.Spec.Calories <= 0f)
            {
                return false;
            }

            var cookingBonus = proficiencies != null ? proficiencies.GetBonus(ProficiencyKind.Cooking) : 0f;
            var baseBurnChance = unattendedTooLong ? 0.65f : 0.12f;
            var effectiveBurnChance = baseBurnChance * (1f - cookingBonus);

            if (rng.NextFloat() < effectiveBurnChance)
            {
                item.FoodState = FoodState.Burnt;
                item.SpoilProgress = 0f;
            }
            else
            {
                item.FoodState = FoodState.Cooked;
                // Reset spoilage clock for the shorter post-cook window; Cooking slows re-spoilage slightly.
                item.SpoilProgress = 0f;
            }

            proficiencies?.RecordAction(ProficiencyKind.Cooking);
            return true;
        }

        /// <summary>
        /// Boils tainted water in a pot over a heat source for at least 8 game minutes,
        /// converting <see cref="WaterQuality.Tainted"/> into <see cref="WaterQuality.Treated"/>.
        /// </summary>
        public static bool TryBoilWater(
            ItemInstance waterContainer,
            bool hasHeatSource,
            bool hasPot,
            float boiledGameMinutes,
            ProficiencySystem proficiencies = null)
        {
            if (waterContainer == null || !hasHeatSource || !hasPot)
            {
                return false;
            }

            var speedScale = proficiencies != null
                ? 1f / (1f + proficiencies.GetBonus(ProficiencyKind.Cooking) * 0.5f)
                : 1f;
            if (boiledGameMinutes + 1e-4f < BoilDurationGameMinutes * speedScale)
            {
                return false;
            }

            waterContainer.WaterQuality = WaterQuality.Treated;
            proficiencies?.RecordAction(ProficiencyKind.Cooking);
            return true;
        }

        /// <summary>
        /// Consumes one unit of food, applying calories, hydration, food-poisoning rolls, and
        /// appending to the character's recent-meals log for the forensic run summary.
        /// </summary>
        public static ConsumptionOutcome ConsumeFood(
            ItemInstance item,
            SurvivalNeeds needs,
            Illnesses illnesses,
            ref Random rng,
            ProficiencySystem proficiencies = null,
            List<string> recentFoodsLog = null,
            bool forceEatRotten = false)
        {
            if (item == null || needs == null || item.IsFrozen)
            {
                return default;
            }

            if (item.FoodState == FoodState.Rotten && !forceEatRotten)
            {
                return default;
            }

            var calories = item.EffectiveCalories;
            if (item.FoodState == FoodState.Cooked && proficiencies != null)
            {
                // Cooking proficiency raises cooked calorie yield up to +30% cap (docs/06, 6.6).
                calories *= 1f + proficiencies.GetBonus(ProficiencyKind.Cooking) * 0.35f;
            }

            var hydration = item.Spec.Hydration;
            needs.Eat(calories);
            if (hydration > 0f)
            {
                needs.Drink(hydration);
            }

            var poisoned = false;
            var rawMeatRisk = item.Spec.Id.Contains("raw_") && item.FoodState != FoodState.Cooked && item.FoodState != FoodState.Burnt;
            if (item.FoodState == FoodState.Spoiled || rawMeatRisk)
            {
                if (rng.NextFloat() < SpoiledFoodPoisoningChance)
                {
                    illnesses?.Catch(IllnessKind.FoodPoisoning);
                    poisoned = true;
                }
            }
            else if (item.FoodState == FoodState.Rotten)
            {
                if (rng.NextFloat() < RottenFoodPoisoningChance)
                {
                    illnesses?.Catch(IllnessKind.FoodPoisoning);
                    poisoned = true;
                }
            }

            if (recentFoodsLog != null)
            {
                recentFoodsLog.Add(item.Spec.DisplayName);
                while (recentFoodsLog.Count > 3)
                {
                    recentFoodsLog.RemoveAt(0);
                }
            }

            return new ConsumptionOutcome(
                consumed: true,
                caloriesGained: calories,
                hydrationGained: hydration,
                coreTempDeltaCelsius: 0f,
                contractedFoodPoisoning: poisoned,
                contractedDysentery: false);
        }

        /// <summary>
        /// Drinks water or eats unmelted snow, rolling the 65% dysentery chance on tainted water
        /// and applying the -4 degC/litre core heat penalty on unmelted snow (docs/03, 3.2 &amp; 3.9).
        /// </summary>
        public static ConsumptionOutcome DrinkWater(
            WaterQuality quality,
            float hydrationPercentGain,
            SurvivalNeeds needs,
            CoreTemperature coreTemp,
            Illnesses illnesses,
            ref Random rng,
            bool isUnmeltedSnow = false,
            float snowLitres = 0.5f)
        {
            if (needs == null || hydrationPercentGain <= 0f)
            {
                return default;
            }

            needs.Drink(hydrationPercentGain);

            var tempDelta = 0f;
            if (isUnmeltedSnow && snowLitres > 0f && coreTemp != null)
            {
                tempDelta = -UnmeltedSnowCoreCelsiusLossPerLitre * snowLitres;
                coreTemp.SetCelsius(coreTemp.Celsius + tempDelta);
            }

            var dysentery = false;
            if (quality == WaterQuality.Tainted && rng.NextFloat() < TaintedWaterDysenteryChance)
            {
                illnesses?.Catch(IllnessKind.Dysentery);
                dysentery = true;
            }

            return new ConsumptionOutcome(
                consumed: true,
                caloriesGained: 0f,
                hydrationGained: hydrationPercentGain,
                coreTempDeltaCelsius: tempDelta,
                contractedFoodPoisoning: false,
                contractedDysentery: dysentery);
        }

        /// <summary>
        /// Attempts to draw tap water from a sink. Succeeds only before the day-10 water mains shutdown.
        /// </summary>
        public static bool TryDrawMainsTapWater(WorldDecayCalendar calendar, out WaterQuality quality)
        {
            if (calendar != null && !calendar.IsWaterMainsActive)
            {
                quality = WaterQuality.Tainted;
                return false;
            }

            quality = WaterQuality.Mains;
            return true;
        }

        private static FoodState DeriveUnfrozenState(float spoilProgress, bool wasCooked)
        {
            if (spoilProgress >= 1f)
            {
                return FoodState.Rotten;
            }

            if (spoilProgress >= 0.65f)
            {
                return FoodState.Spoiled;
            }

            if (spoilProgress >= 0.30f)
            {
                return FoodState.Stale;
            }

            return wasCooked ? FoodState.Cooked : FoodState.Fresh;
        }
    }

    /// <summary>
    /// Outdoor rain barrel collector (docs/03, 3.9 and docs/05, 5.5): collects tainted rainwater
    /// during autumn rain and freezes shut permanently on day 20 when winter arrives.
    /// </summary>
    public sealed class RainBarrelSim
    {
        public const float MaxLitres = 20f;

        public float StoredLitres { get; private set; }

        public RainBarrelSim(float initialLitres = 4f)
        {
            StoredLitres = math.clamp(initialLitres, 0f, MaxLitres);
        }

        public bool IsFrozenShut(WorldDecayCalendar calendar) =>
            calendar != null && calendar.AreRainBarrelsFrozen;

        public void Step(float gameHours, WeatherState weather, WorldDecayCalendar calendar)
        {
            if (gameHours <= 0f || IsFrozenShut(calendar))
            {
                return;
            }

            float litresPerHour;
            switch (weather)
            {
                case WeatherState.Drizzle:
                    litresPerHour = 0.35f;
                    break;
                case WeatherState.Rain:
                    litresPerHour = 1.20f;
                    break;
                case WeatherState.Downpour:
                    litresPerHour = 3.00f;
                    break;
                default:
                    litresPerHour = 0f;
                    break;
            }

            if (litresPerHour > 0f)
            {
                StoredLitres = math.min(MaxLitres, StoredLitres + litresPerHour * gameHours);
            }
        }

        public float TryCollectTaintedLitres(float requestedLitres, WorldDecayCalendar calendar)
        {
            if (requestedLitres <= 0f || IsFrozenShut(calendar) || StoredLitres <= 0f)
            {
                return 0f;
            }

            var drawn = math.min(StoredLitres, requestedLitres);
            StoredLitres -= drawn;
            return drawn;
        }
    }

    /// <summary>
    /// Authored animal-sign snare, post-day-24 ice fishing, and seasonal foraging helper (docs/03, 3.9).
    /// </summary>
    public sealed class WildernessSubsistenceSim
    {
        public bool IsSnareSet { get; private set; }
        public float SnareElapsedHours { get; private set; }
        public bool HasCaughtRabbit { get; private set; }

        public void SetSnare()
        {
            IsSnareSet = true;
            SnareElapsedHours = 0f;
            HasCaughtRabbit = false;
        }

        public void StepSnare(float gameHours, ProficiencySystem proficiencies, ref Random rng)
        {
            if (!IsSnareSet || HasCaughtRabbit || gameHours <= 0f)
            {
                return;
            }

            var prevHours = SnareElapsedHours;
            SnareElapsedHours += gameHours;

            if (prevHours < FoodAndWaterSim.SnareMinCheckHours
                && SnareElapsedHours >= FoodAndWaterSim.SnareMinCheckHours)
            {
                var bonus = proficiencies != null ? proficiencies.GetBonus(ProficiencyKind.Outdoorsman) : 0f;
                var catchChance = math.clamp(0.55f * (1f + bonus), 0f, 0.85f);
                if (rng.NextFloat() < catchChance)
                {
                    HasCaughtRabbit = true;
                }
            }
        }

        public bool TryHarvestSnare(ProficiencySystem proficiencies)
        {
            if (!IsSnareSet || !HasCaughtRabbit)
            {
                return false;
            }

            IsSnareSet = false;
            HasCaughtRabbit = false;
            SnareElapsedHours = 0f;
            proficiencies?.RecordAction(ProficiencyKind.Outdoorsman);
            return true;
        }

        /// <summary>
        /// Attempts ice fishing on Hallow Reservoir: requires day 24+ frozen lake, an auger or
        /// hatchet to cut the hole, fishing tackle, and 20-60 game minutes stationary in the wind.
        /// </summary>
        public static bool TryIceFish(
            WorldDecayCalendar calendar,
            bool hasAugerOrHatchet,
            bool hasFishingTackle,
            float stationaryMinutes,
            ProficiencySystem proficiencies,
            ref Random rng)
        {
            if (calendar == null || !calendar.IsLakeFrozen
                || !hasAugerOrHatchet || !hasFishingTackle
                || stationaryMinutes < 20f)
            {
                return false;
            }

            var bonus = proficiencies != null ? proficiencies.GetBonus(ProficiencyKind.Outdoorsman) : 0f;
            var durationFactor = math.clamp(stationaryMinutes / 60f, 0.33f, 1f);
            var catchChance = math.clamp(0.65f * durationFactor * (1f + bonus), 0.15f, 0.90f);
            proficiencies?.RecordAction(ProficiencyKind.Outdoorsman);
            return rng.NextFloat() < catchChance;
        }

        /// <summary>
        /// Attempts a foraging sweep (rose hips, late mushrooms, birch bark). Deliberately poor
        /// in autumn, nearly zero after day 20, and zero in deep winter day 30+ (docs/03, 3.9).
        /// </summary>
        public static int RollForageYieldUnits(
            WorldDecayCalendar calendar,
            ProficiencySystem proficiencies,
            ref Random rng)
        {
            var seasonMult = calendar != null ? calendar.ForagingYieldMultiplier : 1f;
            if (seasonMult <= 0f)
            {
                return 0;
            }

            var bonus = proficiencies != null ? proficiencies.GetBonus(ProficiencyKind.Outdoorsman) : 0f;
            var chance = math.clamp(0.50f * seasonMult * (1f + bonus), 0f, 0.80f);
            proficiencies?.RecordAction(ProficiencyKind.Outdoorsman);
            return rng.NextFloat() < chance ? 1 : 0;
        }
    }
}
