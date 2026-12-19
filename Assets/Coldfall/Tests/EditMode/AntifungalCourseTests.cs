using System.Linq;
using Coldfall.Sim;
using NUnit.Framework;

namespace Coldfall.Tests
{
    /// <summary>
    /// Guards the fungal bite clock, the four-dose valley economy, frozen-vial spoilage and every
    /// single one of the eight requirements of the 72-hour antifungal course (docs/03, 3.6 and
    /// docs/10-roadmap.md M2 exit criterion 7).
    /// </summary>
    [TestFixture]
    public sealed class AntifungalCourseTests
    {
        private static AntifungalMonitorContext CompliantShelterContext(bool asleep = false)
        {
            return new AntifungalMonitorContext
            {
                IsIndoors = true,
                BuildingId = 101,
                IsSprinting = false,
                IsFighting = false,
                IsChopping = false,
                IsAsleep = asleep,
                HydrationPercent = 80f,
                Calories = 2300f,
                CoreCelsius = 37.2f,
            };
        }

        private static void AdvanceCompliantDay(BiteInfection bite, Illnesses illnesses)
        {
            // 9 hours asleep + 15 hours quiet rest indoors = 24 compliant hours with >= 8 h sleep.
            bite.Step(9d * 3600d, CompliantShelterContext(asleep: true), illnesses);
            bite.Step(15d * 3600d, CompliantShelterContext(asleep: false), illnesses);
        }

        [Test]
        public void RegionHoldsExactlyFourDosesAndCachingBelowMinusFiveRuinsAVial()
        {
            var supply = AntifungalEconomy.CreateRegionSupply();

            Assert.That(supply.Length, Is.EqualTo(4), "M2 exit criterion 7: exactly four doses exist in the region");
            Assert.That(AntifungalEconomy.ValidateSupply(supply), Is.True);
            Assert.That(AntifungalEconomy.ValidateSupply(supply.Take(3).ToArray()), Is.False);

            // Mild fridge storage (+2 C) keeps a vial intact; an unheated shed at -8 C ruins it.
            supply[0].StepStorage(ambientCelsius: 2f);
            Assert.That(supply[0].IsRuined, Is.False);
            Assert.That(supply[0].IsUsable, Is.True);

            supply[0].StepStorage(ambientCelsius: -8f);
            Assert.That(supply[0].IsRuined, Is.True, "M2 exit criterion 7: a dose cached below -5 degC is ruined");
            Assert.That(supply[0].IsUsable, Is.False);
        }

        [Test]
        public void UntreatedBiteNotifiesImmediatelyAndAdvancesThroughAllFiveStagesToDeath()
        {
            var bite = new BiteInfection();
            bite.ContractBite();

            Assert.That(bite.HasUnacknowledgedBiteNotification, Is.True,
                "M2 exit criterion 7: a bite produces the unmissable notification");
            Assert.That(bite.Stage, Is.EqualTo(FungalBiteStage.Incubation));

            var context = CompliantShelterContext();

            bite.Step(10d * 3600d, context);
            Assert.That(bite.Stage, Is.EqualTo(FungalBiteStage.Fever));
            Assert.That(bite.FeverCelsiusOffset, Is.EqualTo(1.5f));

            bite.Step(20d * 3600d, context);
            Assert.That(bite.Stage, Is.EqualTo(FungalBiteStage.Weakness));
            Assert.That(bite.AimSteadinessMultiplier, Is.EqualTo(0.5f));

            bite.Step(35d * 3600d, context);
            Assert.That(bite.Stage, Is.EqualTo(FungalBiteStage.Collapse));
            Assert.That(bite.CanRun, Is.False);

            bite.Step(25d * 3600d, context);
            Assert.That(bite.Stage, Is.EqualTo(FungalBiteStage.Death));
            Assert.That(bite.IsDead, Is.True);
        }

        [Test]
        public void CourseSucceedsWhenAllEightRequirementsAreMetLeavingOnlyOneSpareDoseInTheRegion()
        {
            var supply = AntifungalEconomy.CreateRegionSupply();
            var illnesses = new Illnesses();
            illnesses.Catch(IllnessKind.FungalInfection);

            var bite = new BiteInfection();
            bite.ContractBite();

            // Wait 6 hours (within the 24 h first-dose window), then inject Dose 1.
            bite.Step(6d * 3600d, CompliantShelterContext(), illnesses);
            Assert.That(bite.TryAdministerDose(supply[0], CompliantShelterContext()), Is.True);
            Assert.That(bite.CourseState, Is.EqualTo(AntifungalCourseState.Active));

            // Day 1 (24 h), then Dose 2.
            AdvanceCompliantDay(bite, illnesses);
            Assert.That(bite.TryAdministerDose(supply[1], CompliantShelterContext()), Is.True);

            // Day 2 (48 h), then Dose 3.
            AdvanceCompliantDay(bite, illnesses);
            Assert.That(bite.TryAdministerDose(supply[2], CompliantShelterContext()), Is.True);

            // Day 3 (72 h) completes the cure.
            AdvanceCompliantDay(bite, illnesses);

            Assert.That(bite.CourseState, Is.EqualTo(AntifungalCourseState.Succeeded));
            Assert.That(bite.IsInfected, Is.False);
            Assert.That(bite.WasCuredOnce, Is.True);
            Assert.That(illnesses.Has(IllnessKind.FungalInfection), Is.False);

            var remainingVials = supply.Count(d => d.IsUsable);
            Assert.That(remainingVials, Is.EqualTo(1),
                "one cure leaves one spare vial: a second bite in the same run cannot be cured");
        }

        [Test]
        public void CourseFailsWhenFirstDoseIsAfterTwentyFourHours()
        {
            var supply = AntifungalEconomy.CreateRegionSupply();
            var bite = new BiteInfection();
            bite.ContractBite();

            bite.Step(25d * 3600d, CompliantShelterContext());
            Assert.That(bite.TryAdministerDose(supply[0], CompliantShelterContext()), Is.False);
            Assert.That(bite.CourseState, Is.EqualTo(AntifungalCourseState.Failed));
            Assert.That(bite.FailureReason, Is.EqualTo(AntifungalFailureReason.FirstDoseTooLate));
        }

        [Test]
        public void CourseFailsWhenAFollowUpDoseWindowIsMissed()
        {
            var supply = AntifungalEconomy.CreateRegionSupply();
            var bite = new BiteInfection();
            bite.ContractBite();

            Assert.That(bite.TryAdministerDose(supply[0], CompliantShelterContext()), Is.True);
            AdvanceCompliantDay(bite, null);

            // Wait another 7 hours without Dose 2 -> 31 h since Dose 1 (outside 24 +/- 6 h).
            bite.Step(7d * 3600d, CompliantShelterContext());

            Assert.That(bite.CourseState, Is.EqualTo(AntifungalCourseState.Failed));
            Assert.That(bite.FailureReason, Is.EqualTo(AntifungalFailureReason.MissedDoseWindow));
        }

        [Test]
        public void CourseFailsWhenThePlayerSprints()
        {
            var supply = AntifungalEconomy.CreateRegionSupply();
            var bite = new BiteInfection();
            bite.ContractBite();

            Assert.That(bite.TryAdministerDose(supply[0], CompliantShelterContext()), Is.True);

            var sprinting = CompliantShelterContext();
            sprinting.IsSprinting = true;
            bite.Step(60d, sprinting);

            Assert.That(bite.CourseState, Is.EqualTo(AntifungalCourseState.Failed));
            Assert.That(bite.FailureReason, Is.EqualTo(AntifungalFailureReason.ExcessExertion));
        }

        [Test]
        public void CourseFailsOnEachRemainingRequirementViolation()
        {
            // Requirement 4: leaving the bound shelter building.
            {
                var supply = AntifungalEconomy.CreateRegionSupply();
                var bite = new BiteInfection();
                bite.ContractBite();
                bite.TryAdministerDose(supply[0], CompliantShelterContext());

                var movedBuilding = CompliantShelterContext();
                movedBuilding.BuildingId = 999;
                bite.Step(60d, movedBuilding);
                Assert.That(bite.FailureReason, Is.EqualTo(AntifungalFailureReason.LeftShelter));
            }

            // Requirement 5: hydration <= 60%.
            {
                var supply = AntifungalEconomy.CreateRegionSupply();
                var bite = new BiteInfection();
                bite.ContractBite();
                bite.TryAdministerDose(supply[0], CompliantShelterContext());

                var thirsty = CompliantShelterContext();
                thirsty.HydrationPercent = 58f;
                bite.Step(60d, thirsty);
                Assert.That(bite.FailureReason, Is.EqualTo(AntifungalFailureReason.HydrationTooLow));
            }

            // Requirement 6: calories < 1800.
            {
                var supply = AntifungalEconomy.CreateRegionSupply();
                var bite = new BiteInfection();
                bite.ContractBite();
                bite.TryAdministerDose(supply[0], CompliantShelterContext());

                var hungry = CompliantShelterContext();
                hungry.Calories = 1750f;
                bite.Step(60d, hungry);
                Assert.That(bite.FailureReason, Is.EqualTo(AntifungalFailureReason.CaloriesTooLow));
            }

            // Requirement 7: core temperature outside 36.0-39.0 C.
            {
                var supply = AntifungalEconomy.CreateRegionSupply();
                var bite = new BiteInfection();
                bite.ContractBite();
                bite.TryAdministerDose(supply[0], CompliantShelterContext());

                var chilled = CompliantShelterContext();
                chilled.CoreCelsius = 35.6f;
                bite.Step(60d, chilled);
                Assert.That(bite.FailureReason, Is.EqualTo(AntifungalFailureReason.CoreTemperatureOutOfRange));
            }

            // Requirement 8: fewer than 8 hours of sleep in a 24-hour treatment day.
            {
                var supply = AntifungalEconomy.CreateRegionSupply();
                var bite = new BiteInfection();
                bite.ContractBite();
                bite.TryAdministerDose(supply[0], CompliantShelterContext());

                // Only 5 hours of sleep across the first 24 hours.
                bite.Step(5d * 3600d, CompliantShelterContext(asleep: true));
                bite.Step(19d * 3600d, CompliantShelterContext(asleep: false));
                Assert.That(bite.FailureReason, Is.EqualTo(AntifungalFailureReason.InsufficientSleep));
            }
        }

        [Test]
        public void ConditionCardDescribesBiteAndCourseWithoutAnyNumbers()
        {
            var bite = new BiteInfection();
            bite.ContractBite();
            var supply = AntifungalEconomy.CreateRegionSupply();
            bite.TryAdministerDose(supply[0], CompliantShelterContext());

            var report = ConditionCard.Build(
                new CoreTemperature(),
                new SurvivalNeeds(),
                Loadouts.Starting(),
                clock: null,
                new Body(),
                new Illnesses(),
                bite);

            Assert.That(report.MostUrgent, Is.EqualTo("resting through the antifungal course"));
            foreach (var line in report.Body)
            {
                foreach (var word in line.Words)
                {
                    Assert.That(word.Any(char.IsDigit), Is.False,
                        $"no digit may appear on the condition card: '{word}'");
                }
            }
        }
    }
}
