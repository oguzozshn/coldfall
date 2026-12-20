using Coldfall.Agents;
using Coldfall.Sim;
using Coldfall.World;
using UnityEngine;

namespace Coldfall.Presentation
{
    /// <summary>
    /// Drives the zombie's skinned mesh, two blendshapes (<c>BloatedSwelling</c>,
    /// <c>CorpseSlump</c>), four swappable clothing sets, <c>_FungalGrowth</c> and
    /// <c>_FrostStiffness</c> material properties, pre-authored limb stump cap, persistent blood
    /// decals and Bloated spore bursts from <see cref="ZombieAgent.Brain"/> (docs/07, 7.9).
    /// </summary>
    [RequireComponent(typeof(ZombieAgent))]
    public sealed class ZombieVisualView : MonoBehaviour
    {
        private static readonly int FungalGrowthId = Shader.PropertyToID("_FungalGrowth");
        private static readonly int FrostStiffnessId = Shader.PropertyToID("_FrostStiffness");
        private static readonly int LocomotionModeHash = Animator.StringToHash("LocomotionMode");
        private static readonly int MoveSpeedHash = Animator.StringToHash("MoveSpeed");
        private static readonly int IsAlertHash = Animator.StringToHash("IsAlert");
        private static readonly int IsKnockedDownHash = Animator.StringToHash("IsKnockedDown");
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
        private static readonly int AttackTriggerHash = Animator.StringToHash("Attack");

        [SerializeField] private Animator animator;
        [SerializeField] private SkinnedMeshRenderer bodyRenderer;
        [SerializeField] private SkinnedMeshRenderer clothingRenderer;
        [SerializeField] private Mesh[] clothingMeshes = new Mesh[4];
        [SerializeField] private Material[] clothingMaterials = new Material[4];
        [SerializeField] private GameObject brokenLegStumpCap;
        [SerializeField] private GameObject bloodDecalPrefab;
        [SerializeField] private GameObject bloatedSporeCloudPrefab;

        private ZombieAgent _agent;
        private MaterialPropertyBlock _propertyBlock;
        private bool _appliedStaticSeedLook;
        private bool _spawnedDeathArtifacts;
        private bool _spawnedCrippleDecal;
        private double _deathGameSeconds = -1d;

        /// <summary>Wires authored asset references during prefab construction.</summary>
        public void Configure(
            Animator anim,
            SkinnedMeshRenderer body,
            SkinnedMeshRenderer cloth,
            Mesh[] clothMeshes,
            Material[] clothMats,
            GameObject stumpCap,
            GameObject bloodPrefab,
            GameObject sporePrefab)
        {
            animator = anim;
            bodyRenderer = body;
            clothingRenderer = cloth;
            clothingMeshes = clothMeshes;
            clothingMaterials = clothMats;
            brokenLegStumpCap = stumpCap;
            bloodDecalPrefab = bloodPrefab;
            bloatedSporeCloudPrefab = sporePrefab;
        }

        private void Awake()
        {
            _agent = GetComponent<ZombieAgent>();
            _propertyBlock = new MaterialPropertyBlock();
            animator ??= GetComponentInChildren<Animator>();
        }

        private void Update()
        {
            var brain = _agent != null ? _agent.Brain : null;
            if (brain == null)
            {
                return;
            }

            var now = SimClockHost.Current?.ElapsedGameSeconds ?? Time.timeAsDouble;
            if (brain.IsDead && _deathGameSeconds < 0d)
            {
                _deathGameSeconds = now;
            }

            var corpseDays = brain.IsDead && _deathGameSeconds >= 0d
                ? (float)((now - _deathGameSeconds) / 86400d)
                : 0f;

            var vis = ZombieVisualParameters.Evaluate(brain, corpseDays);

            if (!_appliedStaticSeedLook)
            {
                _appliedStaticSeedLook = true;
                transform.localScale = Vector3.one * vis.ProportionScale;
                ApplyClothingSet(vis.Clothing);
            }

            ApplyBlendShapesAndShader(vis);
            ApplyBreakAndGoreStates(brain);
            ApplyAnimator(brain, vis);
        }

        private void ApplyClothingSet(ZombieClothingSet set)
        {
            if (clothingRenderer == null)
            {
                return;
            }

            var index = Mathf.Clamp((int)set, 0, 3);
            if (clothingMeshes != null && index < clothingMeshes.Length && clothingMeshes[index] != null)
            {
                clothingRenderer.sharedMesh = clothingMeshes[index];
            }

            if (clothingMaterials != null && index < clothingMaterials.Length && clothingMaterials[index] != null)
            {
                clothingRenderer.sharedMaterial = clothingMaterials[index];
            }
        }

        private void ApplyBlendShapesAndShader(ZombieVisualParameters vis)
        {
            _propertyBlock ??= new MaterialPropertyBlock();

            if (bodyRenderer != null)
            {
                if (bodyRenderer.sharedMesh != null && bodyRenderer.sharedMesh.blendShapeCount >= 2)
                {
                    bodyRenderer.SetBlendShapeWeight(0, vis.SwellingBlendWeight);
                    bodyRenderer.SetBlendShapeWeight(1, vis.CorpseSlumpBlendWeight);
                }

                bodyRenderer.GetPropertyBlock(_propertyBlock);
                _propertyBlock.SetFloat(FungalGrowthId, vis.FungalGrowth);
                _propertyBlock.SetFloat(FrostStiffnessId, vis.FrostStiffness);
                bodyRenderer.SetPropertyBlock(_propertyBlock);
            }

            if (clothingRenderer != null)
            {
                if (clothingRenderer.sharedMesh != null && clothingRenderer.sharedMesh.blendShapeCount >= 2)
                {
                    clothingRenderer.SetBlendShapeWeight(0, vis.SwellingBlendWeight);
                    clothingRenderer.SetBlendShapeWeight(1, vis.CorpseSlumpBlendWeight);
                }

                clothingRenderer.GetPropertyBlock(_propertyBlock);
                _propertyBlock.SetFloat(FungalGrowthId, vis.FungalGrowth * 0.85f);
                _propertyBlock.SetFloat(FrostStiffnessId, vis.FrostStiffness);
                clothingRenderer.SetPropertyBlock(_propertyBlock);
            }
        }

        private void ApplyBreakAndGoreStates(ZombieBrain brain)
        {
            if (brain.IsProne && !_spawnedCrippleDecal && brokenLegStumpCap != null)
            {
                _spawnedCrippleDecal = true;
                brokenLegStumpCap.SetActive(true);
                SpawnFloorDecal(bloodDecalPrefab, 0.9f);
            }

            if (!brain.IsDead || _spawnedDeathArtifacts)
            {
                return;
            }

            _spawnedDeathArtifacts = true;
            SpawnFloorDecal(bloodDecalPrefab, 1.35f);

            if (brain.Variant == ZombieVariantKind.Bloated && bloatedSporeCloudPrefab != null)
            {
                Instantiate(
                    bloatedSporeCloudPrefab,
                    transform.position + Vector3.up * 0.9f,
                    Quaternion.identity);
            }
        }

        private void ApplyAnimator(ZombieBrain brain, ZombieVisualParameters vis)
        {
            if (animator == null || animator.runtimeAnimatorController == null)
            {
                return;
            }

            animator.speed = brain.IsDead ? 1f : vis.PlaybackSpeed;
            animator.SetInteger(LocomotionModeHash, (int)vis.Locomotion);
            animator.SetFloat(MoveSpeedHash, brain.DesiredSpeed);
            animator.SetBool(IsAlertHash, brain.State == ZombieState.Alert);
            animator.SetBool(IsKnockedDownHash, brain.IsKnockedDown);
            animator.SetBool(IsDeadHash, brain.IsDead);

            if (brain.TriggeredAttackThisStep)
            {
                animator.SetTrigger(AttackTriggerHash);
            }
        }

        private void SpawnFloorDecal(GameObject prefab, float scale)
        {
            if (prefab == null)
            {
                return;
            }

            var pos = transform.position + Vector3.up * 0.025f;
            var decal = Instantiate(prefab, pos, Quaternion.Euler(90f, (brainSeedAngle()), 0f));
            decal.transform.localScale = new Vector3(scale, scale, 1f);
        }

        private float brainSeedAngle() =>
            _agent != null && _agent.Brain != null ? (_agent.Brain.Seed % 360u) : 0f;
    }

    /// <summary>
    /// Authored realtime firelight flicker for the reserved <c>#E08A2E</c> warm human accent
    /// (docs/07-art-direction.md, 7.1 Law 2 and 7.5). Turns off automatically when fuel runs out.
    /// </summary>
    public sealed class FireLightFlicker : MonoBehaviour
    {
        [SerializeField] private FireComponent fire;
        [SerializeField] private Light pointLight;
        [SerializeField] private ParticleSystem flames;
        [SerializeField] private float baseIntensity = 2.4f;
        [SerializeField] private float flickerAmplitude = 0.45f;

        private void Awake()
        {
            fire ??= GetComponentInParent<FireComponent>();
            pointLight ??= GetComponentInChildren<Light>();
            flames ??= GetComponentInChildren<ParticleSystem>();
        }

        private void Update()
        {
            var lit = fire == null || fire.IsLit;
            if (pointLight != null)
            {
                pointLight.enabled = lit;
                if (lit)
                {
                    var noise = Mathf.PerlinNoise(Time.time * 7.5f, transform.position.x * 0.37f);
                    pointLight.intensity = baseIntensity + (noise - 0.5f) * 2f * flickerAmplitude;
                }
            }

            if (flames != null)
            {
                if (lit && !flames.isPlaying)
                {
                    flames.Play();
                }
                else if (!lit && flames.isPlaying)
                {
                    flames.Stop();
                }
            }
        }
    }
}
