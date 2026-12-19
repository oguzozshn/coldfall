using System.Collections.Generic;
using Unity.Mathematics;

namespace Coldfall.Sim
{
    /// <summary>How a grapple ended.</summary>
    public enum GrappleResolution
    {
        /// <summary>Still locked in the struggle.</summary>
        Ongoing,

        /// <summary>Interrupted cleanly by a shove before teeth reached clothing.</summary>
        InterruptedByShove,

        /// <summary>Player broke free inside the 0.9 s / 2.2 s window.</summary>
        BrokenFree,

        /// <summary>Break-out failed, but clothing bite resistance downgraded the bite to a scratch.</summary>
        DowngradedToScratch,

        /// <summary>Break-out failed and skin broke: bite inflicted, fungal clock started.</summary>
        Bitten,
    }

    /// <summary>
    /// The grapple-and-bite resolution of docs/04-zombies-and-combat.md, 4.7.
    /// <para>
    /// Zombie attacks do not trade hit points: a zombie closes and grabs, locking movement and
    /// opening a 0.9 s break-out window (2.2 s against a Stiffened zombie). Arm health, stamina,
    /// and clothing bulk govern the struggle; a second zombie joining an active grapple makes
    /// escape effectively impossible, which is why one zombie is survivable, two in the open is
    /// usually fatal, and three is always fatal without any numeric difficulty scaling.
    /// </para>
    /// </summary>
    public sealed class GrappleEncounter
    {
        /// <summary>True while the character is currently held in a grapple.</summary>
        public bool IsActive { get; private set; }

        /// <summary>How many zombies are holding the character at once.</summary>
        public int GrapplerCount { get; private set; }

        /// <summary>Break-out window for the current grapple (0.9 s normal, 2.2 s stiffened).</summary>
        public float BreakOutWindowSeconds { get; private set; }

        /// <summary>Seconds elapsed since the grab landed.</summary>
        public float ElapsedSeconds { get; private set; }

        /// <summary>Struggle progress towards breaking free, 0 to 1.</summary>
        public float StruggleProgress { get; private set; }

        /// <summary>Body part threatened by this grab.</summary>
        public BodyPart ThreatenedPart { get; private set; }

        /// <summary>Outcome of the most recent grapple.</summary>
        public GrappleResolution LastResolution { get; private set; } = GrappleResolution.Ongoing;

        /// <summary>True once a second zombie latches on: escape is effectively unrecoverable.</summary>
        public bool IsPinnedByMultiple => IsActive && GrapplerCount >= 2;

        private float _grappleStrength = 1f;

        /// <summary>
        /// Starts a grapple, or adds another pair of hands if the character is already held.
        /// </summary>
        public void Begin(ZombieFreezing zombieFreezing, BodyPart threatenedPart = BodyPart.LeftArm)
        {
            if (IsActive)
            {
                GrapplerCount++;
                // A second zombie pinning the arms strips almost all leverage achieved so far.
                StruggleProgress *= 0.2f;
                return;
            }

            IsActive = true;
            GrapplerCount = 1;
            BreakOutWindowSeconds = zombieFreezing.BreakOutWindowSeconds;
            _grappleStrength = math.max(0.35f, zombieFreezing.GrappleStrength);
            ElapsedSeconds = 0f;
            StruggleProgress = 0f;
            ThreatenedPart = threatenedPart;
            LastResolution = GrappleResolution.Ongoing;
        }

        /// <summary>
        /// Interrupts an incoming or freshly started grab with a shove (docs/04, 4.7). Cannot
        /// unpin a character already held by two zombies at once.
        /// </summary>
        public bool TryInterruptWithShove(CombatStamina stamina)
        {
            if (!IsActive || IsPinnedByMultiple)
            {
                return false;
            }

            if (stamina != null && !stamina.TrySpendShove())
            {
                return false;
            }

            IsActive = false;
            GrapplerCount = 0;
            LastResolution = GrappleResolution.InterruptedByShove;
            return true;
        }

        /// <summary>
        /// Applies one struggle effort from the player, modulated by arm health, stamina,
        /// clothing bulk, and the zombie's grapple strength.
        /// </summary>
        /// <param name="effort">Raw input effort (e.g. ~0.40 per mash press or continuous push).</param>
        /// <param name="armHealthMultiplier">From <see cref="Body.MeleeMultiplier"/>, 0 to 1.</param>
        /// <param name="staminaNormalized">From <see cref="CombatStamina.Normalized"/>, 0 to 1.</param>
        /// <param name="totalClothingBulk">From <see cref="ClothingInsulation.TotalBulk"/>.</param>
        public GrappleResolution ApplyStruggle(
            float effort,
            float armHealthMultiplier = 1f,
            float staminaNormalized = 1f,
            float totalClothingBulk = 0f)
        {
            if (!IsActive || effort <= 0f)
            {
                return LastResolution;
            }

            // Docs/04, 4.7: being grappled by a second zombie while already held is effectively unrecoverable.
            if (IsPinnedByMultiple)
            {
                return GrappleResolution.Ongoing;
            }

            var armScale = math.clamp(armHealthMultiplier, 0.20f, 1f);
            var windScale = math.lerp(0.40f, 1f, math.clamp(staminaNormalized, 0f, 1f));
            var bulkScale = 1f / (1f + math.clamp(totalClothingBulk, 0f, 1.5f) * 0.35f);

            var gain = effort * armScale * windScale * bulkScale / _grappleStrength;
            StruggleProgress += gain;

            if (StruggleProgress < 1f)
            {
                return GrappleResolution.Ongoing;
            }

            IsActive = false;
            GrapplerCount = 0;
            StruggleProgress = 1f;
            LastResolution = GrappleResolution.BrokenFree;
            return LastResolution;
        }

        /// <summary>
        /// Advances the break-out timer. If it expires before <see cref="StruggleProgress"/>
        /// reaches 1, rolls against clothing bite resistance and inflicts either a scratch or a
        /// guaranteed fungal bite.
        /// </summary>
        public GrappleResolution Step(
            double gameSeconds,
            Body body,
            Illnesses illnesses,
            BiteInfection biteClock,
            IReadOnlyList<Garment> garments,
            ref Random random)
        {
            if (!IsActive || gameSeconds <= 0d)
            {
                return LastResolution;
            }

            ElapsedSeconds += (float)gameSeconds;
            if (ElapsedSeconds < BreakOutWindowSeconds)
            {
                return GrappleResolution.Ongoing;
            }

            // Window expired without breaking out: teeth reach the threatened limb.
            IsActive = false;
            GrapplerCount = 0;

            var resistance = ClothingInsulation.BiteResistanceFor(garments, ThreatenedPart);
            var roll = random.NextFloat(0f, 1f);

            DegradeCoveringGarments(garments, ThreatenedPart, 0.08f);

            if (roll < resistance)
            {
                body?.Inflict(WoundType.Scratch, ThreatenedPart);
                LastResolution = GrappleResolution.DowngradedToScratch;
                return LastResolution;
            }

            body?.Inflict(WoundType.Bite, ThreatenedPart);
            illnesses?.Catch(IllnessKind.FungalInfection);
            biteClock?.ContractBite();

            LastResolution = GrappleResolution.Bitten;
            return LastResolution;
        }

        private static void DegradeCoveringGarments(IReadOnlyList<Garment> garments, BodyPart part, float loss)
        {
            if (garments == null)
            {
                return;
            }

            var zone = ClothingInsulation.ZoneForPart(part);
            for (var i = 0; i < garments.Count; i++)
            {
                var garment = garments[i];
                if (garment != null && garment.Covers(zone))
                {
                    garment.Condition = math.max(0f, garment.Condition - loss);
                }
            }
        }
    }
}
