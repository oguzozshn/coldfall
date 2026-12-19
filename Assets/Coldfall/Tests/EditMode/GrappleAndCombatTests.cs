using Coldfall.Sim;
using NUnit.Framework;
using Unity.Mathematics;

namespace Coldfall.Tests
{
    /// <summary>
    /// Guards the grapple, shove, melee weapon durability and clothing bite-resistance rules of
    /// docs/04-zombies-and-combat.md, 4.7 and M2 exit criteria 3 and 5.
    /// </summary>
    [TestFixture]
    public sealed class GrappleAndCombatTests
    {
        [Test]
        public void BreakOutWindowMeasuresNineTenthsNormalAndTwoPointTwoStiffened()
        {
            var normal = new ZombieFreezing();
            var stiffened = new ZombieFreezing();
            stiffened.SetImmediate(1f);

            var grapple = new GrappleEncounter();
            grapple.Begin(normal);
            Assert.That(grapple.BreakOutWindowSeconds, Is.EqualTo(0.9f).Within(1e-4f));

            var stamina = new CombatStamina();
            Assert.That(grapple.TryInterruptWithShove(stamina), Is.True);
            Assert.That(stamina.Current, Is.EqualTo(94f).Within(1e-4f), "shove costs 6 stamina");

            grapple.Begin(stiffened);
            Assert.That(grapple.BreakOutWindowSeconds, Is.EqualTo(2.2f).Within(1e-4f),
                "M2 exit criterion 5: break-out window is measurably 2.2 s when Stiffened");
        }

        [Test]
        public void HealthyPlayerCanBreakSingleGrappleWhileSecondGrapplerIsUnrecoverable()
        {
            var normal = new ZombieFreezing();
            var grapple = new GrappleEncounter();

            grapple.Begin(normal);
            grapple.ApplyStruggle(0.45f, armHealthMultiplier: 1f, staminaNormalized: 1f, totalClothingBulk: 0.2f);
            grapple.ApplyStruggle(0.45f, armHealthMultiplier: 1f, staminaNormalized: 1f, totalClothingBulk: 0.2f);
            var res = grapple.ApplyStruggle(0.45f, armHealthMultiplier: 1f, staminaNormalized: 1f, totalClothingBulk: 0.2f);

            Assert.That(res, Is.EqualTo(GrappleResolution.BrokenFree));
            Assert.That(grapple.IsActive, Is.False);

            // Second zombie joining pins the player so neither shove nor struggle escapes.
            var body = new Body();
            var illnesses = new Illnesses();
            var bite = new BiteInfection();
            var random = new Random(77u);

            grapple.Begin(normal, BodyPart.LeftArm);
            grapple.Begin(normal, BodyPart.RightArm);
            Assert.That(grapple.IsPinnedByMultiple, Is.True);

            Assert.That(grapple.TryInterruptWithShove(new CombatStamina()), Is.False);
            Assert.That(grapple.ApplyStruggle(5f), Is.EqualTo(GrappleResolution.Ongoing));

            var expired = grapple.Step(1.0d, body, illnesses, bite, garments: null, ref random);
            Assert.That(expired, Is.EqualTo(GrappleResolution.Bitten));
            Assert.That(body.HasBite, Is.True);
            Assert.That(bite.IsInfected, Is.True);
            Assert.That(bite.HasUnacknowledgedBiteNotification, Is.True);
        }

        [Test]
        public void FightKitBiteResistanceConvertsMostBitesIntoScratchesAndWornGearProtectsLess()
        {
            var fightKit = Loadouts.FightKit();
            var starting = Loadouts.Starting();

            var kitResistance = ClothingInsulation.BiteResistanceFor(fightKit, BodyPart.LeftArm);
            var startResistance = ClothingInsulation.BiteResistanceFor(starting, BodyPart.LeftArm);

            Assert.That(kitResistance, Is.GreaterThan(0.60f));
            Assert.That(kitResistance, Is.LessThanOrEqualTo(ClothingInsulation.MaxBiteResistance));
            Assert.That(kitResistance, Is.GreaterThan(startResistance * 4f));

            var scratches = 0;
            var bites = 0;
            var random = new Random(12345u);
            var normal = new ZombieFreezing();

            for (var trial = 0; trial < 50; trial++)
            {
                var freshKit = Loadouts.FightKit();
                var body = new Body();
                var grapple = new GrappleEncounter();
                grapple.Begin(normal, BodyPart.LeftArm);

                var outcome = grapple.Step(1.0d, body, null, null, freshKit, ref random);
                if (outcome == GrappleResolution.DowngradedToScratch)
                {
                    scratches++;
                }
                else if (outcome == GrappleResolution.Bitten)
                {
                    bites++;
                }
            }

            Assert.That(scratches, Is.GreaterThan(bites),
                "thick leather sleeves convert the majority of failed grapples into scratches");
        }

        [Test]
        public void FourHeavySwingsLeaveTheCharacterGaspingAndRepairLowersConditionCeiling()
        {
            var stamina = new CombatStamina();
            var axe = new MeleeWeaponInstance(MeleeWeaponKind.Sledgehammer);
            var winterBulk = ClothingInsulation.TotalBulk(Loadouts.Winter());

            for (var i = 0; i < 4; i++)
            {
                stamina.SpendSwing(axe.Profile.FullChargeStamina, charge01: 1f, winterBulk);
            }

            Assert.That(stamina.IsGasping, Is.True,
                "docs/04, 4.7: four heavy swings and the player is gasping");

            var spear = new MeleeWeaponInstance(MeleeWeaponKind.Spear);
            while (!spear.IsBroken)
            {
                spear.RegisterStrike(charge01: 1f);
            }

            Assert.That(spear.Condition, Is.EqualTo(0f));
            spear.Repair(1f);

            Assert.That(spear.ConditionCeiling, Is.LessThan(1f),
                "docs/04, 4.7: repair is partial and leaves a permanent condition ceiling");
            Assert.That(spear.Condition, Is.EqualTo(spear.ConditionCeiling));
        }

        [Test]
        public void FullChargeFireAxeToTheHeadKillsInOneHitWhileTorsoNeedsAttrition()
        {
            var axe = new MeleeWeaponInstance(MeleeWeaponKind.FireAxe);
            var raw = axe.RegisterStrike(charge01: 1f);

            var headTarget = new ZombieBrain(float3.zero);
            var torsoTarget = new ZombieBrain(float3.zero);

            var headResult = headTarget.ApplyMeleeHit(raw, ZombieHitZone.Head, float3.zero, 0d);
            var torsoResult = torsoTarget.ApplyMeleeHit(raw, ZombieHitZone.Torso, float3.zero, 0d);

            Assert.That(headResult.Killed, Is.True, "docs/04, 4.7: full-charge heavy blow to the head kills in one hit");
            Assert.That(torsoResult.Killed, Is.False, "everything else is attrition");
        }
    }
}
