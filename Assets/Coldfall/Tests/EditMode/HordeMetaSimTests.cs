using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Coldfall.Tests
{
    /// <summary>
    /// Guards the Burst horde meta-simulation of docs/04-zombies-and-combat.md, 4.5, M2 exit
    /// criterion 4, and the population conservation invariant of docs/09, 9.10.
    /// </summary>
    [TestFixture]
    public sealed class HordeMetaSimTests
    {
        [Test]
        public void FiringAShotgunInCrossStreetDrawsNeighboursOverEightToTwentyHoursAndConservesPopulation()
        {
            // Cross Street surrounded by three neighbouring residential/spoke districts.
            var nodes = new[]
            {
                new DistrictNode { Centre = new float3(0f, 0f, 0f), RadiusMetres = 90f, Population = 18 },
                new DistrictNode { Centre = new float3(260f, 0f, 0f), RadiusMetres = 90f, Population = 20 },
                new DistrictNode { Centre = new float3(-260f, 0f, 0f), RadiusMetres = 90f, Population = 20 },
                new DistrictNode { Centre = new float3(0f, 0f, 260f), RadiusMetres = 90f, Population = 20 },
            };

            var edges = new[]
            {
                new DistrictEdge { NodeA = 1, NodeB = 0, LengthMetres = 260f },
                new DistrictEdge { NodeA = 2, NodeB = 0, LengthMetres = 260f },
                new DistrictEdge { NodeA = 3, NodeB = 0, LengthMetres = 260f },
            };

            var initialTotal = HordeMetaSim.TotalPopulation(nodes);
            var initialCrossStreet = nodes[0].Population;

            // Fire a shotgun in Cross Street.
            var shot = new NoiseEvent(float3.zero, NoiseRadius.Shotgun, NoiseType.Gunshot, 0d);
            HordeMetaSim.ApplyNoiseAttraction(nodes, shot);

            Assert.That(nodes[0].Attraction, Is.GreaterThan(nodes[1].Attraction + 30f),
                "the district where the shot rang out gets the strongest attraction spike");

            // Step 14 game hours (840 one-minute world ticks), checking conservation on every tick.
            for (var minute = 1u; minute <= 840u; minute++)
            {
                HordeMetaSim.Step(
                    nodes, edges, gameMinutes: 1f, valleyAmbientCelsius: 7f,
                    WeatherState.Overcast, currentDay: 5, tickSeed: minute * 7919u);

                Assert.That(HordeMetaSim.TotalPopulation(nodes), Is.EqualTo(initialTotal),
                    $"population must be strictly conserved on tick {minute}");
            }

            Assert.That(nodes[0].Population, Is.GreaterThanOrEqualTo(initialCrossStreet + 10),
                "M2 exit criterion 4: a measurably larger population arrives 8-20 game hours later");
        }

        [Test]
        public void TenThousandWorldTicksAcrossFortyNodesNeverCreateOrDestroyAZombie()
        {
            var nodes = new DistrictNode[40];
            var random = new Random(2026u);

            for (var i = 0; i < nodes.Length; i++)
            {
                nodes[i] = new DistrictNode
                {
                    Centre = new float3((i % 8) * 180f, 0f, (i / 8) * 180f),
                    RadiusMetres = 80f,
                    Population = random.NextInt(2, 35),
                    AltitudeOffsetCelsius = (i / 8) * -0.8f,
                    IsConsolidationSink = (byte)(i == 18 || i == 19 ? 1 : 0),
                };
            }

            var edgeList = new System.Collections.Generic.List<DistrictEdge>();
            for (var i = 0; i < nodes.Length; i++)
            {
                if (i % 8 < 7)
                {
                    edgeList.Add(new DistrictEdge { NodeA = i, NodeB = i + 1, LengthMetres = 180f });
                }

                if (i + 8 < nodes.Length)
                {
                    edgeList.Add(new DistrictEdge { NodeA = i, NodeB = i + 8, LengthMetres = 180f });
                }
            }

            var edges = edgeList.ToArray();
            var expectedTotal = HordeMetaSim.TotalPopulation(nodes);

            for (var tick = 1u; tick <= 10_000u; tick++)
            {
                if (tick % 1440u == 100u)
                {
                    var noisyNode = (int)(tick % (uint)nodes.Length);
                    HordeMetaSim.ApplyNoiseAttraction(
                        nodes,
                        new NoiseEvent(nodes[noisyNode].Centre, NoiseRadius.Pistol, NoiseType.Gunshot, tick * 60d));
                }

                var day = 1 + (int)(tick / 1440u);
                var weather = day >= 20 ? WeatherState.ClearCold : WeatherState.Drizzle;
                var celsius = day >= 20 ? -10f : 6f;

                HordeMetaSim.Step(nodes, edges, 1f, celsius, weather, day, tick * 31u);
            }

            Assert.That(HordeMetaSim.TotalPopulation(nodes), Is.EqualTo(expectedTotal),
                "docs/09, 9.10: no zombie is ever created or destroyed by migration");
        }

        [Test]
        public void DayTwentyEightConsolidationAccumulatesInTownCentreAndPacksHordes()
        {
            var nodes = new[]
            {
                new DistrictNode { Centre = float3.zero, Population = 14, IsConsolidationSink = 1 },
                new DistrictNode { Centre = new float3(200f, 0f, 0f), Population = 14, IsConsolidationSink = 0 },
                new DistrictNode { Centre = new float3(-200f, 0f, 0f), Population = 14, IsConsolidationSink = 0 },
            };

            var edges = new[]
            {
                new DistrictEdge { NodeA = 1, NodeB = 0, LengthMetres = 200f },
                new DistrictEdge { NodeA = 2, NodeB = 0, LengthMetres = 200f },
            };

            // Run two days after day 28 with no player noise at all.
            for (var minute = 1u; minute <= 2880u; minute++)
            {
                HordeMetaSim.Step(nodes, edges, 1f, -8f, WeatherState.OvercastCold, currentDay: 29, tickSeed: minute);
            }

            Assert.That(nodes[0].Population, Is.GreaterThan(22),
                "winter consolidation pulls rural fringes into the town centre");
            Assert.That(nodes[0].Aggregation, Is.EqualTo(AggregationLevel.Packed));
        }

        [Test]
        public void MaterializationObeysFrustumMinimumDistanceCapAndTenMinuteAlertRetention()
        {
            var playerPos = float3.zero;
            var forward = new float3(0f, 0f, 1f);

            Assert.That(
                HordeMetaSim.CanMaterializeAnchor(new float3(0f, 0f, -15f), playerPos, forward),
                Is.False,
                "behind the player, but closer than 25 m: forbidden");

            Assert.That(
                HordeMetaSim.CanMaterializeAnchor(new float3(0f, 0f, 40f), playerPos, forward),
                Is.False,
                "40 m away, but inside the forward camera frustum: forbidden");

            Assert.That(
                HordeMetaSim.CanMaterializeAnchor(new float3(0f, 0f, -35f), playerPos, forward),
                Is.True,
                "35 m behind the player: valid spawn anchor");

            var crowded = new DistrictNode { Population = 80 };
            Assert.That(HordeMetaSim.MaterializeBudget(crowded, alreadyLiveCount: 70), Is.EqualTo(50),
                "never exceeds the 120 live-agent hard cap");

            HordeMetaSim.Dematerialize(ref crowded, survivingLiveAgents: 76, anyWasAlerted: true);
            Assert.That(crowded.HasPreservedAlert, Is.True);

            var single = new[] { crowded };
            HordeMetaSim.Step(single, null, gameMinutes: 5f, 5f, WeatherState.Overcast, 3);
            Assert.That(single[0].HasPreservedAlert, Is.True, "still alerted after 5 minutes");

            HordeMetaSim.Step(single, null, gameMinutes: 6f, 5f, WeatherState.Overcast, 3);
            Assert.That(single[0].HasPreservedAlert, Is.False, "decays after 10 game-minutes");
        }
    }
}
