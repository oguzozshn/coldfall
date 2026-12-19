using System;
using Coldfall.Sim;
using UnityEngine;

namespace Coldfall.World
{
    /// <summary>
    /// Marks a collider as a legitimate melee target rather than as scenery.
    /// <para>
    /// The distinction is the whole point of the M0 melee test: a swing that lands on one of
    /// these is a clean hit, and a swing that lands on anything else has clipped the
    /// environment and is cancelled. Nothing else in the greybox carries this component, so
    /// every wall, doorframe and step is automatically scenery.
    /// </para>
    /// <para>
    /// In M2, zombie hit-zone colliders also carry a <see cref="ZombieHitZone"/> and listen to
    /// <see cref="Struck"/> and <see cref="Shoved"/>, keeping <c>Coldfall.Player</c> and
    /// <c>Coldfall.Agents</c> completely decoupled.
    /// </para>
    /// </summary>
    public sealed class MeleeTarget : MonoBehaviour
    {
        [Tooltip("Which anatomical hit zone this collider represents on an agent.")]
        [SerializeField] private ZombieHitZone hitZone = ZombieHitZone.Torso;

        [Tooltip("How long the struck colour lasts, in seconds.")]
        [SerializeField] private float flashDuration = 0.35f;

        [Tooltip("Colour shown on a clean hit. Inside the 20-70% luminance band of docs/07, 7.1.")]
        [SerializeField] private Color struckColour = new Color(0.58f, 0.25f, 0.21f);

        private MeshRenderer _renderer;
        private MaterialPropertyBlock _properties;
        private Color _restColour;
        private float _flashRemaining;

        /// <summary>Anatomical hit zone represented by this target.</summary>
        public ZombieHitZone HitZone
        {
            get => hitZone;
            set => hitZone = value;
        }

        /// <summary>Number of clean hits this target has taken since the scene loaded.</summary>
        public int HitCount { get; private set; }

        /// <summary>Number of shoves landed on this target.</summary>
        public int ShoveCount { get; private set; }

        /// <summary>Raised when a melee swing lands cleanly: (charge01, hitZone, contactPoint).</summary>
        public event Action<float, ZombieHitZone, Vector3> Struck;

        /// <summary>Raised when the player shoves this target.</summary>
        public event Action<Vector3> Shoved;

        private void Awake()
        {
            _renderer = GetComponentInChildren<MeshRenderer>();
            if (_renderer == null)
            {
                return;
            }

            _properties = new MaterialPropertyBlock();
            _restColour = _renderer.sharedMaterial != null
                ? _renderer.sharedMaterial.GetColor(BaseColour)
                : Color.grey;
        }

        private static readonly int BaseColour = Shader.PropertyToID("_BaseColor");

        /// <summary>
        /// Called by the swing when the blade reaches this target.
        /// </summary>
        /// <param name="charge">Swing charge, 0 to 1, for scaling the reaction.</param>
        /// <param name="point">World position of the contact.</param>
        public void ReceiveHit(float charge, Vector3 point)
        {
            HitCount++;
            _flashRemaining = flashDuration;
            Apply(Color.Lerp(_restColour, struckColour, Mathf.Clamp01(0.35f + charge * 0.65f)));
            Struck?.Invoke(charge, hitZone, point);
        }

        /// <summary>
        /// Called when the player shoves this target: creates distance, staggers or knocks down,
        /// and interrupts grapple attempts without dealing damage (docs/04, 4.7).
        /// </summary>
        public void ReceiveShove(Vector3 point)
        {
            ShoveCount++;
            _flashRemaining = flashDuration * 0.6f;
            Apply(Color.Lerp(_restColour, struckColour, 0.25f));
            Shoved?.Invoke(point);
        }

        private void Update()
        {
            if (_flashRemaining <= 0f || _renderer == null)
            {
                return;
            }

            _flashRemaining -= Time.deltaTime;
            if (_flashRemaining > 0f)
            {
                return;
            }

            Apply(_restColour);
        }

        private void Apply(Color colour)
        {
            if (_renderer == null)
            {
                return;
            }

            // A property block rather than a material instance, so striking a target does not
            // break batching or leak a material per object.
            _renderer.GetPropertyBlock(_properties);
            _properties.SetColor(BaseColour, colour);
            _renderer.SetPropertyBlock(_properties);
        }
    }
}
