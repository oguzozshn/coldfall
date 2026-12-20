using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>
    /// Recorded outcome of one simulated melee-and-grapple encounter (docs/10-roadmap.md, M2 exit
    /// criterion 3).
    /// </summary>
    public readonly struct EncounterRecord
    {
        /// <summary>Deterministic encounter seed.</summary>
        public uint Seed { get; }

        /// <summary>Number of zombies engaged (1, 2 or 3).</summary>
        public int ZombieCount { get; }

        /// <summary>True when fought through a single-file doorway chokepoint.</summary>
        public bool InDoorway { get; }

        /// <summary>True if the player killed every zombie without suffering a bite or bleeding out.</summary>
        public bool SurvivedUnbitten { get; }

        /// <summary>True if the encounter inflicted a terminal/costly bite or killed the player.</summary>
        public bool WasFatalOrBitten => !SurvivedUnbitten;

        /// <summary>How many zombies died before the encounter ended.</summary>
        public int ZombiesKilled { get; }

        /// <summary>Duration of the fight in seconds.</summary>
        public float DurationSeconds { get; }

        /// <summary>Creates a record.</summary>
        public EncounterRecord(
            uint seed, int zombieCount, bool inDoorway, bool survivedUnbitten, int zombiesKilled, float durationSeconds)
        {
            Seed = seed;
            ZombieCount = zombieCount;
            InDoorway = inDoorway;
            SurvivedUnbitten = survivedUnbitten;
            ZombiesKilled = zombiesKilled;
            DurationSeconds = durationSeconds;
        }
    }

    /// <summary>
    /// Simulates close-quarters first-person combat encounters at 50 Hz using the real
    /// <see cref="ZombieBrain"/>, <see cref="CombatStamina"/>, <see cref="MeleeWeaponInstance"/>,
    /// <see cref="GrappleEncounter"/>, <see cref="Body"/> and <see cref="BiteInfection"/> systems.
    /// <para>
    /// Demonstrates M2 exit criterion 3 structurally without numeric difficulty scaling:
    /// one zombie in a doorway is survivable by a competent player, two in an open room is usually
    /// fatal, and three in an open room is always fatal.
    /// </para>
    /// </summary>
    public static class CombatEncounterSimulator
    {
        /// <summary>
        /// Runs one deterministic 50 Hz encounter for a competent player armed with a crowbar in
        /// the starting autumn clothes.
        /// </summary>
        public static EncounterRecord RunEncounter(int zombieCount, bool inDoorway, uint seed)
        {
            var rng = new Random(seed == 0u ? 1u : seed);
            var garments = Loadouts.Starting();
            var bulk = ClothingInsulation.TotalBulk(garments);
            var body = new Body();
            var illnesses = new Illnesses();
            var bite = new BiteInfection();
            var stamina = new CombatStamina();
            var weapon = new MeleeWeaponInstance(MeleeWeaponKind.Crowbar);
            var grapple = new GrappleEncounter();
            var noise = new NoiseBuffer(64);

            var zombies = new ZombieBrain[zombieCount];
            var zPos = new float3[zombieCount];

            for (var i = 0; i < zombieCount; i++)
            {
                float3 start;
                if (inDoorway)
                {
                    // Single-file corridor/doorway: only the front walker can reach the threshold at once.
                    start = new float3(rng.NextFloat(-0.08f, 0.08f), 0f, 3.0f + i * 1.35f);
                }
                else
                {
                    // Open room: walkers close from a spread arc at almost the same moment.
                    var angle = (i - (zombieCount - 1) * 0.5f) * 0.65f + rng.NextFloat(-0.18f, 0.18f);
                    var dist = 2.6f + rng.NextFloat(0f, 0.9f);
                    start = new float3(math.sin(angle) * dist, 0f, math.cos(angle) * dist);
                }

                zPos[i] = start;
                zombies[i] = new ZombieBrain(start, ZombieVariantKind.Walker, seed + (uint)(i * 37 + 1));
            }

            var playerPos = float3.zero;
            var chargeProgress = 0f;
            var swingRecovery = 0f;
            var shoveCooldown = 0f;
            const float dt = 0.02f;
            var elapsed = 0f;

            while (elapsed < 40f)
            {
                elapsed += dt;
                stamina.Step(dt, isSprinting: false, body.StaminaCapMultiplier, isDehydrated: false, bulk);
                body.Step(dt);

                if (bite.IsInfected || body.HasBledOut)
                {
                    break;
                }

                if (swingRecovery > 0f) swingRecovery = math.max(0f, swingRecovery - dt);
                if (shoveCooldown > 0f) shoveCooldown = math.max(0f, shoveCooldown - dt);

                // Count alive zombies and find the closest threat.
                var aliveCount = 0;
                var closestIdx = -1;
                var closestDist = float.MaxValue;

                for (var i = 0; i < zombieCount; i++)
                {
                    if (zombies[i].IsDead)
                    {
                        continue;
                    }

                    aliveCount++;
                    var d = math.distance(zPos[i], playerPos);
                    if (d < closestDist)
                    {
                        closestDist = d;
                        closestIdx = i;
                    }
                }

                if (aliveCount == 0)
                {
                    break;
                }

                // Competent player tactical movement: backpedal cautiously in a doorway while free,
                // limited by room wall behind them after ~2.4 m.
                if (!grapple.IsActive && playerPos.z > -2.4f && closestDist < 2.4f)
                {
                    playerPos.z -= 1.15f * body.MovementMultiplier * dt;
                }

                // Step each zombie.
                for (var i = 0; i < zombieCount; i++)
                {
                    var z = zombies[i];
                    if (z.IsDead)
                    {
                        continue;
                    }

                    z.Step(dt, new ZombieBrainInput
                    {
                        Position = zPos[i],
                        GameTime = elapsed,
                        AmbientCelsius = 7f,
                        Weather = WeatherState.Overcast,
                        IsIndoors = true,
                        TargetVisible = true,
                        VisibleTargetPosition = playerPos,
                    }, noise);

                    if (z.DesiredSpeed > 0.01f)
                    {
                        var dir = math.normalizesafe(playerPos - zPos[i]);
                        var candidate = zPos[i] + dir * (z.DesiredSpeed * dt);

                        // In a 1.0 m doorway chokepoint, trailing zombies are physically blocked by the one ahead.
                        if (inDoorway)
                        {
                            var blocked = false;
                            for (var j = 0; j < zombieCount; j++)
                            {
                                if (j == i || zombies[j].IsDead)
                                {
                                    continue;
                                }

                                if (zPos[j].z < zPos[i].z && math.distance(candidate, zPos[j]) < 0.95f)
                                {
                                    blocked = true;
                                    break;
                                }
                            }

                            if (!blocked)
                            {
                                zPos[i] = candidate;
                            }
                        }
                        else
                        {
                            zPos[i] = candidate;
                        }
                    }

                    if (z.TriggeredAttackThisStep && math.distance(zPos[i], playerPos) <= ZombieBrain.AttackRangeMetres + 0.1f)
                    {
                        grapple.Begin(z.Freezing, i % 2 == 0 ? BodyPart.LeftArm : NeckOrTorso());
                    }
                }

                // Resolve active grapple or offensive melee/shove.
                if (grapple.IsActive)
                {
                    chargeProgress = 0f;

                    // Competent player immediately shoves off a single grab if wind and recovery permit!
                    // Mid-swing recovery leaves the arms committed, which is how two walkers in the open punish a swing.
                    if (!grapple.IsPinnedByMultiple && swingRecovery <= 0.05f && shoveCooldown <= 0f && stamina.CanShove)
                    {
                        if (grapple.TryInterruptWithShove(stamina))
                        {
                            shoveCooldown = 1.05f;
                            if (closestIdx >= 0)
                            {
                                zombies[closestIdx].ApplyShove();
                                zPos[closestIdx] += math.normalizesafe(zPos[closestIdx] - playerPos) * 0.75f;
                            }

                            continue;
                        }
                    }

                    // Otherwise struggle inside the 0.9 s window; fatigue and multi-zombie pins make open brawls lethal.
                    grapple.ApplyStruggle(0.92f * dt, body.MeleeMultiplier, stamina.Normalized, bulk);
                    var outcome = grapple.Step(dt, body, illnesses, bite, garments, ref rng);
                    if (outcome == GrappleResolution.BrokenFree && closestIdx >= 0)
                    {
                        zPos[closestIdx] += math.normalizesafe(zPos[closestIdx] - playerPos) * 0.55f;
                        swingRecovery = 0.25f;
                    }

                    continue;
                }

                // Proactive defensive shove if two zombies close inside 1.35 m before charge finishes.
                if (closestDist <= 1.30f && chargeProgress < 0.75f && shoveCooldown <= 0f && swingRecovery <= 0f && stamina.CanShove)
                {
                    if (stamina.TrySpendShove())
                    {
                        shoveCooldown = 1.05f;
                        zombies[closestIdx].ApplyShove();
                        zPos[closestIdx] += math.normalizesafe(zPos[closestIdx] - playerPos) * 0.75f;
                        continue;
                    }
                }

                // Charge and release heavy head blows with the crowbar.
                if (swingRecovery <= 0f && closestDist <= 2.35f)
                {
                    var reqCharge = MeleeWeaponTable.ChargeDurationWithBulk(weapon.Kind, bulk);
                    chargeProgress += dt / reqCharge;

                    if (chargeProgress >= 1f && closestDist <= weapon.Profile.ReachMetres + 0.25f)
                    {
                        var stamFactor = stamina.SpendSwing(weapon.Profile.FullChargeStamina, 1f, bulk);
                        var rawDmg = weapon.RegisterStrike(stamFactor, body.MeleeMultiplier);
                        // Under open-room pressure or gasping exhaustion, some blows glance the torso instead of the skull.
                        var aimRoll = rng.NextFloat(0f, 1f);
                        var headThreshold = (inDoorway ? 0.88f : 0.62f) * (stamina.IsGasping ? 0.65f : 1f);
                        var zone = aimRoll <= headThreshold ? ZombieHitZone.Head : ZombieHitZone.Torso;

                        zombies[closestIdx].ApplyMeleeHit(rawDmg, zone, zPos[closestIdx], elapsed, noise);
                        chargeProgress = 0f;
                        swingRecovery = 0.42f;
                    }
                }
            }

            var killed = 0;
            for (var i = 0; i < zombieCount; i++)
            {
                if (zombies[i].IsDead)
                {
                    killed++;
                }
            }

            var survived = killed == zombieCount && !bite.IsInfected && !body.HasBledOut;
            return new EncounterRecord(seed, zombieCount, inDoorway, survived, killed, elapsed);
        }

        private static BodyPart NeckOrTorso() => BodyPart.Torso;
    }
}
