using System.IO;
using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;
using UnityEngine;

namespace Coldfall.Tests
{
    /// <summary>
    /// Guards the thermal-and-defensive coupling of window/door barricading (docs/03, 3.8 and
    /// docs/04, 4.9) and the assembly-isolation invariant of M2 exit criterion 2.
    /// </summary>
    [TestFixture]
    public sealed class BarricadeAndArchitectureTests
    {
        [Test]
        public void BoardingABrokenWindowEmitsWorkNoiseAndWarmsTheRoomUntilZombiesBreakItDown()
        {
            var buffer = new NoiseBuffer();
            var barricade = new PortalBarricade();
            var state = PortalState.Broken;

            var volumesBroken = new[]
            {
                new ThermalVolume { IsOutdoors = true, CubicMetres = 1_000_000f },
                new ThermalVolume { Celsius = 12f, Insulation = 0.80f, CubicMetres = 45f, HeatInput = 180f },
            };
            var volumesBoarded = (ThermalVolume[])volumesBroken.Clone();

            Assert.That(barricade.TryAddPlank(ref state, float3.zero, 10d, buffer), Is.True);
            Assert.That(barricade.TryAddPlank(ref state, float3.zero, 12d, buffer), Is.True);
            Assert.That(state, Is.EqualTo(PortalState.Boarded));
            Assert.That(buffer.Count, Is.EqualTo(2));
            Assert.That(buffer[0].Type, Is.EqualTo(NoiseType.Work));
            Assert.That(buffer[0].Radius, Is.EqualTo(NoiseRadius.ChopWood));

            var brokenPortals = new[]
            {
                new Portal { VolumeA = 1, VolumeB = 0, State = PortalState.Broken, AreaSquareMetres = 1.2f },
            };
            var boardedPortals = new[]
            {
                new Portal { VolumeA = 1, VolumeB = 0, State = state, AreaSquareMetres = 1.2f },
            };

            for (var minute = 0; minute < 30; minute++)
            {
                ThermalDiffusion.Step(volumesBroken, brokenPortals, outdoorCelsius: -8f, gameMinutes: 1f);
                ThermalDiffusion.Step(volumesBoarded, boardedPortals, outdoorCelsius: -8f, gameMinutes: 1f);
            }

            Assert.That(volumesBoarded[1].Celsius, Is.GreaterThan(volumesBroken[1].Celsius + 2.5f),
                "one verb, two systems: boarding a broken window measurably warms the heated room");

            // A zombie battering the planks makes warning impacts first, then breaks it open loudly.
            buffer.Clear();
            Assert.That(barricade.ApplyZombieAttack(30f, ref state, float3.zero, 100d, buffer), Is.False);
            Assert.That(state, Is.EqualTo(PortalState.Boarded));
            Assert.That(buffer[0].Type, Is.EqualTo(NoiseType.Impact));

            Assert.That(barricade.ApplyZombieAttack(50f, ref state, float3.zero, 104d, buffer), Is.True);
            Assert.That(state, Is.EqualTo(PortalState.Broken));
            Assert.That(buffer[1].Type, Is.EqualTo(NoiseType.Breaking));
            Assert.That(buffer[1].Radius, Is.EqualTo(NoiseRadius.BreakWindow));
        }

        [Test]
        public void AgentsAssemblyCannotReferencePlayerAndContainsNoDirectPlayerLookup()
        {
            var agentsDir = Path.Combine(Application.dataPath, "Coldfall", "Agents");
            var asmdefPath = Path.Combine(agentsDir, "Coldfall.Agents.asmdef");

            Assert.That(File.Exists(asmdefPath), Is.True);
            var asmdefJson = File.ReadAllText(asmdefPath);
            Assert.That(asmdefJson, Does.Not.Contain("Coldfall.Player"),
                "M2 exit criterion 2: Coldfall.Agents must never reference Coldfall.Player");

            var scripts = Directory.GetFiles(agentsDir, "*.cs", SearchOption.AllDirectories);
            Assert.That(scripts.Length, Is.GreaterThan(0));

            foreach (var script in scripts)
            {
                var source = File.ReadAllText(script);
                Assert.That(source, Does.Not.Contain("FindWithTag"), script);
                Assert.That(source, Does.Not.Contain("FindGameObjectWithTag"), script);
                Assert.That(source, Does.Not.Contain("Camera.main"), script);
            }
        }
    }
}
