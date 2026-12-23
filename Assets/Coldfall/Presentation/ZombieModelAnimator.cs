using Coldfall.Agents;
using Coldfall.Sim;
using UnityEngine;

namespace Coldfall.Presentation
{
    /// <summary>Animation states available on the licensed rigged zombie model.</summary>
    public enum ZombieModelClip
    {
        Idle = 0,
        Walk = 1,
        Run = 2,
        Crawl = 3,
        Attack = 4,
        HitReact = 5,
        Death = 6,
    }

    /// <summary>
    /// Drives the rigged, animated CC0 zombie model (docs/07, 7.12 amended rule 5) from the
    /// authoritative <see cref="ZombieBrain"/>. The model's clips are sampled directly, so the same
    /// component works at runtime and inside editor capture tools. Clothing sets swap between four
    /// <c>ZombieFungalLit</c> material variants so <c>_FungalGrowth</c> and <c>_FrostStiffness</c>
    /// keep working through <see cref="ZombieVisualView"/>-style property blocks.
    /// </summary>
    public sealed class ZombieModelAnimator : MonoBehaviour
    {
        [SerializeField] private Transform modelRoot;
        [SerializeField] private AnimationClip[] clips = new AnimationClip[7];
        [SerializeField] private Renderer[] modelRenderers = new Renderer[0];
        [SerializeField] private Material[] clothingMaterials = new Material[4];

        private ZombieAgent _agent;
        private ZombieModelClip _current = ZombieModelClip.Idle;
        private float _clipTime;
        private bool _appliedClothing;
        private MaterialPropertyBlock _mpb;

        public Transform ModelRoot => modelRoot;

        /// <summary>Wires the imported model during prefab construction.</summary>
        public void Configure(Transform root, AnimationClip[] modelClips, Renderer[] renderers, Material[] clothMats)
        {
            modelRoot = root;
            clips = modelClips;
            modelRenderers = renderers;
            clothingMaterials = clothMats;
        }

        /// <summary>Applies one of the four clothing material variants (Work, Casual, Outdoor, Uniform).</summary>
        public void ApplyClothing(ZombieClothingSet set)
        {
            var index = Mathf.Clamp((int)set, 0, 3);
            if (clothingMaterials == null || index >= clothingMaterials.Length || clothingMaterials[index] == null)
            {
                return;
            }

            for (var i = 0; i < modelRenderers.Length; i++)
            {
                if (modelRenderers[i] == null)
                {
                    continue;
                }

                var mats = modelRenderers[i].sharedMaterials;
                for (var m = 0; m < mats.Length; m++)
                {
                    mats[m] = clothingMaterials[index];
                }

                modelRenderers[i].sharedMaterials = mats;
            }
        }

        /// <summary>Sets fungal growth and frost rime on the model's renderers.</summary>
        public void ApplySurface(float fungalGrowth, float frostStiffness)
        {
            _mpb ??= new MaterialPropertyBlock();
            for (var i = 0; i < modelRenderers.Length; i++)
            {
                if (modelRenderers[i] == null)
                {
                    continue;
                }

                modelRenderers[i].GetPropertyBlock(_mpb);
                _mpb.SetFloat("_FungalGrowth", fungalGrowth);
                _mpb.SetFloat("_FrostStiffness", frostStiffness);
                modelRenderers[i].SetPropertyBlock(_mpb);
            }
        }

        /// <summary>Samples a clip at an absolute time (seconds).</summary>
        public void Sample(ZombieModelClip clip, float time, bool loop = true)
        {
            var c = clips != null && (int)clip < clips.Length ? clips[(int)clip] : null;
            if (c == null || modelRoot == null)
            {
                return;
            }

            var len = Mathf.Max(0.05f, c.length);
            var t = loop ? Mathf.Repeat(time, len) : Mathf.Clamp(time, 0f, len);
            c.SampleAnimation(modelRoot.gameObject, t);
        }

        /// <summary>Length in seconds of a clip, or 1 when missing.</summary>
        public float ClipLength(ZombieModelClip clip)
        {
            var c = clips != null && (int)clip < clips.Length ? clips[(int)clip] : null;
            return c != null ? c.length : 1f;
        }

        private void Awake()
        {
            _agent = GetComponent<ZombieAgent>();
        }

        private void LateUpdate()
        {
            var brain = _agent != null ? _agent.Brain : null;
            if (brain == null)
            {
                Sample(ZombieModelClip.Idle, Time.time);
                return;
            }

            var vis = ZombieVisualParameters.Evaluate(brain);
            if (!_appliedClothing)
            {
                _appliedClothing = true;
                ApplyClothing(vis.Clothing);
                if (brain.Variant == ZombieVariantKind.Bloated && modelRoot != null)
                {
                    modelRoot.localScale = Vector3.Scale(modelRoot.localScale, new Vector3(1.18f, 1f, 1.18f));
                }
            }

            ApplySurface(vis.FungalGrowth, vis.FrostStiffness);

            var next = brain.IsDead ? ZombieModelClip.Death
                : brain.IsKnockedDown ? ZombieModelClip.HitReact
                : brain.IsProne ? ZombieModelClip.Crawl
                : brain.State == ZombieState.Attack || brain.TriggeredAttackThisStep ? ZombieModelClip.Attack
                : brain.DesiredSpeed > 2.4f ? ZombieModelClip.Run
                : brain.DesiredSpeed > 0.15f ? ZombieModelClip.Walk
                : ZombieModelClip.Idle;

            if (next != _current)
            {
                _current = next;
                _clipTime = 0f;
            }

            var speed = brain.IsDead ? 1f : Mathf.Max(0.2f, vis.PlaybackSpeed);
            _clipTime += Time.deltaTime * speed;
            Sample(_current, _clipTime, loop: _current != ZombieModelClip.Death);
        }
    }
}
