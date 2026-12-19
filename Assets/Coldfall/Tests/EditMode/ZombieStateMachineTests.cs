using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Coldfall.Tests
{
    /// <summary>
    /// Guards the freezing threshold (docs/04, 4.2 and M2 criteria 5 and 6), the four variants
    /// (4.6) and the individual state machine and vocalisation cascade (4.4).
    /// </summary>
    [TestFixture]
    public sealed class ZombieStateMachineTests
    {
        // --- M2 Exit Criterion 6: Warming a building changes zombie behaviour in no way ----

        [Test]
        public void WarmingABuildingChangesZombieBehaviourInNoWayWhatsoever()
        {
            var inColdDrizzle = new ZombieBrain(float3.zero, ZombieVariantKind.Walker, seed: 11u);
            var inHeatedRoom = new ZombieBrain(float3.zero, ZombieVariantKind.Walker, seed: 11u);

            for (var second = 0; second < 300; second++)
            {
                inColdDrizzle.Step(1d, new ZombieBrainInput
                {
                    Position = float3.zero,
                    GameTime = second,
                    AmbientCelsius = 4f,
                    Weather = WeatherState.Drizzle,
                    IsIndoors = false,
                });

                inHeatedRoom.Step(1d, new ZombieBrainInput
                {
                    Position = float3.zero,
                    GameTime = second,
                    AmbientCelsius = 24f,
                    Weather = WeatherState.Drizzle,
                    IsIndoors = true,
                });
            }

            Assert.That(inHeatedRoom.Freezing.Stiffness, Is.EqualTo(0f));
            Assert.That(inHeatedRoom.EffectivePursuitSpeed, Is.EqualTo(inColdDrizzle.EffectivePursuitSpeed));
            Assert.That(inHeatedRoom.EffectiveHearingMultiplier, Is.EqualTo(inColdDrizzle.EffectiveHearingMultiplier));
            Assert.That(inHeatedRoom.EffectiveReactionDelay, Is.EqualTo(inColdDrizzle.EffectiveReactionDelay));
            Assert.That(inHeatedRoom.Freezing.BreakOutWindowSeconds,
                Is.EqualTo(inColdDrizzle.Freezing.BreakOutWindowSeconds));
        }

        // --- M2 Exit Criterion 5: Freezing threshold, 60s transition, blizzard override ----

        [Test]
        public void BelowMinusFifteenOrInBlizzardStiffensOverSixtySeconds()
        {
            var freezing = new ZombieFreezing();
            Assert.That(freezing.BreakOutWindowSeconds, Is.EqualTo(0.9f).Within(1e-4f));
            Assert.That(freezing.PursuitSpeed, Is.EqualTo(3.2f).Within(1e-4f));

            // Half-way after 30 s in -18 C.
            freezing.Step(30d, ambientCelsius: -18f, WeatherState.ClearCold, isIndoors: false);
            Assert.That(freezing.Stiffness, Is.EqualTo(0.5f).Within(1e-4f));

            // Complete at 60 s: speed 1.8, hearing 0.5, reaction 1.4 s, break-out window 2.2 s.
            freezing.Step(30d, ambientCelsius: -18f, WeatherState.ClearCold, isIndoors: false);
            Assert.That(freezing.Stiffness, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(freezing.PursuitSpeed, Is.EqualTo(1.8f).Within(1e-4f));
            Assert.That(freezing.HearingMultiplier, Is.EqualTo(0.5f).Within(1e-4f));
            Assert.That(freezing.ReactionDelaySeconds, Is.EqualTo(1.4f).Within(1e-4f));
            Assert.That(freezing.GrappleStrength, Is.EqualTo(0.7f).Within(1e-4f));
            Assert.That(freezing.BreakOutWindowSeconds, Is.EqualTo(2.2f).Within(1e-4f));
        }

        [Test]
        public void BlizzardOverridesMildSubzeroOutdoorsAndLiftsIndoorsOnlyAboveThreshold()
        {
            var freezing = new ZombieFreezing();

            // Blizzard at -6 C outdoors still stiffens them.
            freezing.Step(60d, ambientCelsius: -6f, WeatherState.Blizzard, isIndoors: false);
            Assert.That(freezing.Stiffness, Is.EqualTo(1f).Within(1e-4f));

            // Following the player into an unheated -18 C building does NOT lift stiffening.
            freezing.Step(60d, ambientCelsius: -18f, WeatherState.Blizzard, isIndoors: true);
            Assert.That(freezing.Stiffness, Is.EqualTo(1f).Within(1e-4f),
                "docs/04, 4.2: indoors alone does not lift Stiffened if the room is below -15 C");

            // Entering a building at -4 C lifts it over 60 seconds.
            freezing.Step(60d, ambientCelsius: -4f, WeatherState.Blizzard, isIndoors: true);
            Assert.That(freezing.Stiffness, Is.EqualTo(0f).Within(1e-4f));
        }

        [Test]
        public void FreshVariantIgnoresStiffeningOnlyForItsFirstDays()
        {
            var fresh = new ZombieBrain(
                float3.zero, ZombieVariantKind.Fresh, seed: 3u, daysSinceTurned: 0.5f);

            fresh.Step(60d, new ZombieBrainInput
            {
                AmbientCelsius = -22f,
                Weather = WeatherState.Blizzard,
                IsIndoors = false,
            });

            Assert.That(fresh.Freezing.Stiffness, Is.EqualTo(0f),
                "a recently turned Fresh zombie ignores the freezing threshold");

            fresh.DaysSinceTurned = 5f;
            fresh.Step(60d, new ZombieBrainInput
            {
                AmbientCelsius = -22f,
                Weather = WeatherState.Blizzard,
                IsIndoors = false,
            });

            Assert.That(fresh.Freezing.Stiffness, Is.EqualTo(1f).Within(1e-4f));
        }

        // --- State machine and vocalisation cascade ----------------------------------------

        [Test]
        public void VocalisationPropagatesThroughTheNoiseBufferAlone()
        {
            var buffer = new NoiseBuffer();
            var front = new ZombieBrain(new float3(0f, 0f, 0f), seed: 1u);
            var neighbour = new ZombieBrain(new float3(18f, 0f, 0f), seed: 2u);
            var distant = new ZombieBrain(new float3(45f, 0f, 0f), seed: 3u);

            // Front zombie glimpses the target at t = 10 s and vocalises (25 m radius).
            front.Step(0.1d, new ZombieBrainInput
            {
                Position = front.OriginPosition,
                GameTime = 10d,
                AmbientCelsius = 6f,
                Weather = WeatherState.Overcast,
                TargetVisible = true,
                VisibleTargetPosition = new float3(0f, 0f, 8f),
            }, buffer);

            Assert.That(front.State, Is.EqualTo(ZombieState.Alert));
            Assert.That(buffer.Count, Is.EqualTo(1));
            Assert.That(buffer[0].Type, Is.EqualTo(NoiseType.Vocalisation));
            Assert.That(buffer[0].Radius, Is.EqualTo(NoiseRadius.Vocalisation));

            // Run Burst perception for the other two zombies against that vocalisation.
            var listeners = new[]
            {
                new PerceptionListener { Position = neighbour.OriginPosition, HearingMultiplier = 1f, RandomSeed = 20u },
                new PerceptionListener { Position = distant.OriginPosition, HearingMultiplier = 1f, RandomSeed = 30u },
            };
            var heard = new HeardStimulus[2];
            ZombiePerception.Step(buffer, listeners, null, 1f, 10d, heard);

            neighbour.Step(0.1d, new ZombieBrainInput
            {
                Position = neighbour.OriginPosition,
                GameTime = 10.1d,
                AmbientCelsius = 6f,
                Weather = WeatherState.Overcast,
                Heard = heard[0],
            }, buffer);

            distant.Step(0.1d, new ZombieBrainInput
            {
                Position = distant.OriginPosition,
                GameTime = 10.1d,
                AmbientCelsius = 6f,
                Weather = WeatherState.Overcast,
                Heard = heard[1],
            }, buffer);

            Assert.That(neighbour.State, Is.EqualTo(ZombieState.Alert), "18 m neighbour hears the 25 m shout");
            Assert.That(distant.State, Is.EqualTo(ZombieState.Dormant), "45 m zombie stays dormant");
        }

        [Test]
        public void BreakingLineOfSightDuringAlertReactionWindowDropsToLost()
        {
            var brain = new ZombieBrain(float3.zero, seed: 5u);

            brain.Step(0.1d, new ZombieBrainInput
            {
                GameTime = 1d,
                AmbientCelsius = 8f,
                Weather = WeatherState.ClearCool,
                TargetVisible = true,
                VisibleTargetPosition = new float3(0f, 0f, 15f),
            });
            Assert.That(brain.State, Is.EqualTo(ZombieState.Alert));

            // Target ducks behind a corner before the 0.4 s reaction delay expires.
            brain.Step(0.5d, new ZombieBrainInput
            {
                GameTime = 1.5d,
                AmbientCelsius = 8f,
                Weather = WeatherState.ClearCool,
                TargetVisible = false,
            });

            Assert.That(brain.State, Is.EqualTo(ZombieState.Lost),
                "the reaction delay is the player's window to break line of sight");

            // After 90 s of quiet in Lost, it returns to Dormant.
            brain.Step(91d, new ZombieBrainInput
            {
                GameTime = 92.5d,
                AmbientCelsius = 8f,
                Weather = WeatherState.ClearCool,
            });
            Assert.That(brain.State, Is.EqualTo(ZombieState.Dormant));
        }

        [Test]
        public void NoiseConfirmsToInvestigateThenPursueOnSightThenSearchOnLoss()
        {
            var brain = new ZombieBrain(float3.zero, seed: 9u);
            var heard = new HeardStimulus
            {
                Heard = 1,
                EstimatedPosition = new float3(10f, 0f, 0f),
                Type = NoiseType.Footstep,
                MarginMetres = 4f,
                EventGameTime = 5d,
            };

            brain.Step(0.1d, new ZombieBrainInput { GameTime = 5d, AmbientCelsius = 8f, Heard = heard });
            Assert.That(brain.State, Is.EqualTo(ZombieState.Alert));

            brain.Step(0.5d, new ZombieBrainInput { GameTime = 5.5d, AmbientCelsius = 8f });
            Assert.That(brain.State, Is.EqualTo(ZombieState.Investigate));

            // Spots target at 6 m -> Pursue.
            brain.Step(0.2d, new ZombieBrainInput
            {
                GameTime = 5.7d,
                AmbientCelsius = 8f,
                TargetVisible = true,
                VisibleTargetPosition = new float3(6f, 0f, 0f),
            });
            Assert.That(brain.State, Is.EqualTo(ZombieState.Pursue));

            // Closes within 1.25 m -> Attack.
            brain.Step(0.2d, new ZombieBrainInput
            {
                Position = new float3(5f, 0f, 0f),
                GameTime = 5.9d,
                AmbientCelsius = 8f,
                TargetVisible = true,
                VisibleTargetPosition = new float3(5.9f, 0f, 0f),
            });
            Assert.That(brain.State, Is.EqualTo(ZombieState.Attack));
            Assert.That(brain.TriggeredAttackThisStep, Is.True);

            // Target breaks sight -> Search, where scent gradient steers it.
            brain.Step(0.2d, new ZombieBrainInput
            {
                Position = new float3(5f, 0f, 0f),
                GameTime = 6.1d,
                AmbientCelsius = 8f,
                TargetVisible = false,
                ScentDirection = new float3(0f, 0f, 1f),
            });
            Assert.That(brain.State, Is.EqualTo(ZombieState.Search));

            brain.Step(0.5d, new ZombieBrainInput
            {
                Position = new float3(5f, 0f, 0f),
                GameTime = 6.6d,
                AmbientCelsius = 8f,
                ScentDirection = new float3(0f, 0f, 1f),
            });
            Assert.That(brain.TargetPosition.z, Is.GreaterThan(3f), "follows the uphill scent direction");
        }

        [Test]
        public void ShoveKnocksDownStiffenedAndBloatedBurstsOnHeavyHit()
        {
            var stiff = new ZombieBrain(float3.zero, ZombieVariantKind.Walker);
            stiff.SetStiffnessImmediate(1f);
            stiff.ApplyShove();

            Assert.That(stiff.IsKnockedDown, Is.True);

            var buffer = new NoiseBuffer();
            var bloated = new ZombieBrain(float3.zero, ZombieVariantKind.Bloated);
            var hit = bloated.ApplyMeleeHit(40f, ZombieHitZone.Torso, new float3(2f, 0f, 3f), 20d, buffer);

            Assert.That(hit.BloatedBurst, Is.True);
            Assert.That(hit.Killed, Is.True);
            Assert.That(buffer.Count, Is.EqualTo(1));
            Assert.That(buffer[0].Radius, Is.EqualTo(ZombieVariantTable.BloatedBurstNoiseRadius));
        }
    }
}
