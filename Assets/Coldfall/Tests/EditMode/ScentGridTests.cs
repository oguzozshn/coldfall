using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Coldfall.Tests
{
    /// <summary>
    /// Guards the 4 m Burst scent grid of docs/04-zombies-and-combat.md, 4.3 and docs/09, 9.2/9.10.
    /// </summary>
    [TestFixture]
    public sealed class ScentGridTests
    {
        [Test]
        public void SeparableBlurConservesMassWhenRetentionIsOne()
        {
            using var grid = new ScentGrid(width: 25, height: 25, cellSizeMetres: 4f);
            grid.Deposit(float3.zero, baseAmount: 4f);

            var before = grid.TotalMass();

            for (var i = 0; i < 6; i++)
            {
                grid.StepOnce(retention: 1f, spread: 0.15f);
            }

            var after = grid.TotalMass();

            // Half-precision storage introduces tiny rounding (~1%), never drift or amplification.
            Assert.That(after, Is.EqualTo(before).Within(before * 0.03f),
                "docs/09, 9.10: scent diffusion must conserve mass before decay");
            Assert.That(grid.Sample(new float3(4f, 0f, 0f)), Is.GreaterThan(0f),
                "scent spreads into neighbouring 4 m cells");
        }

        [Test]
        public void BleedingAndCookingAmplifyTheTrail()
        {
            using var healthy = new ScentGrid(11, 11);
            using var bleeding = new ScentGrid(11, 11);
            using var cooking = new ScentGrid(11, 11);

            healthy.Deposit(float3.zero, baseAmount: 0.3f);
            bleeding.Deposit(float3.zero, baseAmount: 0.3f, bleedPerHour: 45f);
            cooking.Deposit(float3.zero, baseAmount: 0.3f, isCooking: true);

            Assert.That(bleeding.Sample(float3.zero), Is.GreaterThan(healthy.Sample(float3.zero) * 2.5f));
            Assert.That(cooking.Sample(float3.zero), Is.GreaterThan(healthy.Sample(float3.zero) * 4f));
        }

        [Test]
        public void RainWashesScentQuicklyAndFrozenGroundHoldsItLonger()
        {
            using var downpour = new ScentGrid(15, 15);
            using var clearAutumn = new ScentGrid(15, 15);
            using var deepFreeze = new ScentGrid(15, 15);

            downpour.Deposit(float3.zero, 3f);
            clearAutumn.Deposit(float3.zero, 3f);
            deepFreeze.Deposit(float3.zero, 3f);

            downpour.AdvanceMinutes(30f, WeatherState.Downpour, ambientCelsius: 5f);
            clearAutumn.AdvanceMinutes(30f, WeatherState.ClearCool, ambientCelsius: 8f);
            deepFreeze.AdvanceMinutes(30f, WeatherState.ClearCold, ambientCelsius: -12f);

            Assert.That(downpour.TotalMass(), Is.LessThan(clearAutumn.TotalMass() * 0.25f),
                "downpour strips a scent trail within half an hour");
            Assert.That(deepFreeze.TotalMass(), Is.GreaterThan(clearAutumn.TotalMass() * 1.25f),
                "frozen winter ground preserves scent longer than autumn air");
        }

        [Test]
        public void GradientPointsUphillTowardsSourceWithoutDirectLock()
        {
            using var grid = new ScentGrid(21, 21, cellSizeMetres: 4f);
            var source = new float3(12f, 0f, -8f);
            grid.Deposit(source, baseAmount: 1f, bleedPerHour: 60f);

            grid.StepOnce(retention: 0.95f, spread: 0.20f);
            grid.StepOnce(retention: 0.95f, spread: 0.20f);

            var searcher = new float3(4f, 0f, -8f);
            var gradient = grid.SampleGradient(searcher);

            Assert.That(math.length(gradient), Is.EqualTo(1f).Within(1e-3f));
            Assert.That(gradient.x, Is.GreaterThan(0.8f), "points east towards the bleeding target");
            Assert.That(gradient.y, Is.EqualTo(0f));

            // Far away where no plume has reached, smell reports nothing.
            Assert.That(grid.SampleGradient(new float3(-32f, 0f, 32f)), Is.EqualTo(float3.zero));
        }
    }
}
