using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Coldfall.Tests
{
    /// <summary>
    /// Guards the Burst hearing job of docs/09-technical-architecture.md, 9.2 and the sight rules
    /// of docs/04-zombies-and-combat.md, 4.3.
    /// </summary>
    [TestFixture]
    public sealed class ZombiePerceptionTests
    {
        [Test]
        public void TwentyTwoMetreRunThroughOneWallAttenuatesAndAppliesErrorRadius()
        {
            // M2 exit criterion 1: a 22 m noise through one wall carries 22 * 0.4 = 8.8 m.
            var buffer = new NoiseBuffer();
            var source = new float3(0f, 0f, 0f);
            buffer.Emit(source, NoiseRadius.Run, NoiseType.Footstep, 50d);

            var wall = OccluderBox.FromCentreAndSize(new float3(4f, 1.4f, 0f), new float3(0.25f, 2.8f, 12f));

            var listeners = new[]
            {
                new PerceptionListener
                {
                    Position = new float3(7.5f, 0f, 0f),
                    HearingMultiplier = 1f,
                    RandomSeed = 42u,
                },
                new PerceptionListener
                {
                    Position = new float3(10.5f, 0f, 0f),
                    HearingMultiplier = 1f,
                    RandomSeed = 43u,
                },
            };

            var results = new HeardStimulus[listeners.Length];
            ZombiePerception.Step(buffer, listeners, new[] { wall }, weatherModifier: 1f, now: 50d, results);

            Assert.That(results[0].WasHeard, Is.True, "7.5 m is inside the 8.8 m one-wall radius");
            Assert.That(results[1].WasHeard, Is.False, "10.5 m is outside the 8.8 m one-wall radius");

            var maxAllowedError = 7.5f * ZombiePerception.DefaultErrorPerMetre;
            var actualError = math.distance(results[0].EstimatedPosition, source);

            Assert.That(actualError, Is.GreaterThan(0.01f), "never a perfect fix");
            Assert.That(actualError, Is.LessThanOrEqualTo(maxAllowedError + 1e-4f),
                "error stays bounded by distance * errorPerMetre");
            Assert.That(results[0].EstimatedPosition.y, Is.EqualTo(source.y).Within(1e-4f));
        }

        [Test]
        public void ParallelPerceptionAcrossOneHundredAndTwentyAgentsIsDeterministic()
        {
            var buffer = new NoiseBuffer();
            buffer.Emit(new float3(-20f, 0f, 15f), NoiseRadius.BreakWindow, NoiseType.Breaking, 12d);
            buffer.Emit(new float3(35f, 0f, -10f), NoiseRadius.Pistol, NoiseType.Gunshot, 13d);

            var listeners = new PerceptionListener[120];
            for (var i = 0; i < listeners.Length; i++)
            {
                listeners[i] = new PerceptionListener
                {
                    Position = new float3((i % 12) * 8f - 40f, 0f, (i / 12) * 8f - 40f),
                    HearingMultiplier = i % 3 == 0 ? 0.5f : 1f,
                    RandomSeed = (uint)(1000 + i),
                };
            }

            var first = new HeardStimulus[120];
            var second = new HeardStimulus[120];

            ZombiePerception.Step(buffer, listeners, null, 0.85f, 14d, first);
            ZombiePerception.Step(buffer, listeners, null, 0.85f, 14d, second);

            var heardAny = 0;
            for (var i = 0; i < listeners.Length; i++)
            {
                Assert.That(second[i].Heard, Is.EqualTo(first[i].Heard));
                Assert.That(second[i].EstimatedPosition, Is.EqualTo(first[i].EstimatedPosition));
                Assert.That(second[i].Type, Is.EqualTo(first[i].Type));
                if (first[i].WasHeard)
                {
                    heardAny++;
                }
            }

            Assert.That(heardAny, Is.GreaterThan(50));
        }

        [Test]
        public void BlizzardAndStiffenedStackToNearlyDeafenListeners()
        {
            var buffer = new NoiseBuffer();
            // Running is 22 m; in a blizzard (0.35) against a Stiffened listener (0.5) it drops to 3.85 m.
            buffer.Emit(float3.zero, NoiseRadius.Run, NoiseType.Footstep, 10d);

            var listeners = new[]
            {
                new PerceptionListener { Position = new float3(3.2f, 0f, 0f), HearingMultiplier = 0.5f, RandomSeed = 1u },
                new PerceptionListener { Position = new float3(5.0f, 0f, 0f), HearingMultiplier = 0.5f, RandomSeed = 2u },
            };

            var results = new HeardStimulus[2];
            ZombiePerception.Step(
                buffer, listeners, null, WeatherTable.HearingModifier(WeatherState.Blizzard), 10d, results);

            Assert.That(results[0].WasHeard, Is.True);
            Assert.That(results[1].WasHeard, Is.False,
                "running five metres past a blizzard-stiffened zombie goes unheard");
        }

        // --- Sight ------------------------------------------------------------------------

        [Test]
        public void StillCrouchedInDarknessIsInvisibleBeyondSixMetres()
        {
            var stimulus = new SightStimulus
            {
                Position = new float3(0f, 0f, 6.2f),
                LightLevel = 0f,
                SpeedMetresPerSecond = 0f,
                IsCrouching = true,
                FlashlightOn = false,
            };

            Assert.That(
                SightPerception.EffectiveRange(stimulus, weatherVisibilityMetres: 400f),
                Is.LessThanOrEqualTo(6f),
                "docs/04, 4.3 explicitly fixes still + crouched + dark at <= 6 m");

            Assert.That(
                SightPerception.CanSee(float3.zero, new float3(0f, 0f, 1f), stimulus, 400f),
                Is.False);

            stimulus.Position = new float3(0f, 0f, 4.0f);
            Assert.That(
                SightPerception.CanSee(float3.zero, new float3(0f, 0f, 1f), stimulus, 400f),
                Is.True);
        }

        [Test]
        public void SightObeysTheOneHundredAndThirtyDegreeHorizontalCone()
        {
            var forward = new float3(0f, 0f, 1f);

            // 60 degrees off forward is inside the 65-degree half-cone.
            var insideDir = new float3(math.sin(math.radians(60f)), 0f, math.cos(math.radians(60f)));
            var inside = new SightStimulus { Position = insideDir * 12f, LightLevel = 1f };

            // 75 degrees off forward is outside the 65-degree half-cone.
            var outsideDir = new float3(math.sin(math.radians(75f)), 0f, math.cos(math.radians(75f)));
            var outside = new SightStimulus { Position = outsideDir * 12f, LightLevel = 1f };

            Assert.That(SightPerception.CanSee(float3.zero, forward, inside, 400f), Is.True);
            Assert.That(SightPerception.CanSee(float3.zero, forward, outside, 400f), Is.False);
        }

        [Test]
        public void FlashlightGivesAwayACrouchedCharacterInTheDark()
        {
            var unlit = new SightStimulus
            {
                Position = new float3(0f, 0f, 25f),
                LightLevel = 0f,
                IsCrouching = true,
                FlashlightOn = false,
            };

            var lit = unlit;
            lit.FlashlightOn = true;

            Assert.That(SightPerception.CanSee(float3.zero, new float3(0f, 0f, 1f), unlit, 400f), Is.False);
            Assert.That(SightPerception.CanSee(float3.zero, new float3(0f, 0f, 1f), lit, 400f), Is.True,
                "flashlights are a hard trade: they extend the zombie's sight much further");
        }

        [Test]
        public void WallsAndBlizzardWhiteoutBlockSight()
        {
            var target = new SightStimulus
            {
                Position = new float3(0f, 1.5f, 22f),
                LightLevel = 1f,
                SpeedMetresPerSecond = 3f,
            };

            var blizzardVisibility = WeatherTable.For(WeatherState.Blizzard).VisibilityMetres;
            Assert.That(
                SightPerception.CanSee(new float3(0f, 1.5f, 0f), new float3(0f, 0f, 1f), target, blizzardVisibility),
                Is.False,
                "15 m blizzard whiteout hides a runner at 22 m even in daylight");

            var wall = OccluderBox.FromCentreAndSize(new float3(0f, 1.5f, 10f), new float3(4f, 3f, 0.3f));
            Assert.That(
                SightPerception.CanSee(
                    new float3(0f, 1.5f, 0f), new float3(0f, 0f, 1f), target, 400f, new[] { wall }),
                Is.False);
        }
    }
}
