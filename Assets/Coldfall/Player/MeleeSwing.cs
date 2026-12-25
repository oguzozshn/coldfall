using Coldfall.Player.Input;
using Coldfall.World;
using UnityEngine;

namespace Coldfall.Player
{
    /// <summary>
    /// The M0 placeholder melee: charge and release, with the blade swept through its arc and
    /// traced against the world.
    /// <para>
    /// This exists to answer M0 exit criterion 2 — a full-charge swing must visibly clip a
    /// doorframe and cancel, and the difference between a clipped and a clean swing must be
    /// legible without a debug readout. Two design commitments follow from that, and both
    /// outlive the placeholder:
    /// </para>
    /// <list type="number">
    /// <item>
    /// <b>The arc is traced, not hitscanned.</b> The blade is swept through its path in
    /// sub-steps and tested where it actually is, so a cramped room really does take the
    /// player's best option away (docs/04-zombies-and-combat.md, 4.7). A hitscan from the
    /// camera would make geometry irrelevant and quietly delete that design.
    /// </item>
    /// <item>
    /// <b>Clipping is a punishment, not a miss.</b> It cancels the swing, kicks the view hard
    /// and costs a longer recovery, because the whole point is that committing to a heavy
    /// swing in the wrong place is a decision the player regrets.
    /// </item>
    /// </list>
    /// <para>
    /// No stamina, no durability, no damage model: M1 and M2 own those. Nothing here should be
    /// read as final tuning.
    /// </para>
    /// </summary>
    public sealed class MeleeSwing : MonoBehaviour
    {
        /// <summary>What the swing is doing right now.</summary>
        public enum SwingState
        {
            /// <summary>Weapon at rest, ready to charge.</summary>
            Ready,

            /// <summary>Attack held, winding up. Releasing commits the swing.</summary>
            Charging,

            /// <summary>Blade travelling through its arc and being traced.</summary>
            Swinging,

            /// <summary>Returning to rest. Input is ignored until this ends.</summary>
            Recovering,
        }

        [Header("Rig")]
        [Tooltip("The weapon transform. Must be a child of the camera rig so it follows the view.")]
        [SerializeField] private Transform weapon;

        [SerializeField] private FirstPersonController controller;

        [Header("Blade, local space of the weapon")]
        [Tooltip("Where the blade starts. Roughly the hand.")]
        [SerializeField] private Vector3 bladeHilt = new Vector3(0f, 0f, -0.15f);

        [Tooltip("Where the blade ends. The distance between the two is the reach that matters.")]
        [SerializeField] private Vector3 bladeTip = new Vector3(0f, 0f, 0.55f);

        [SerializeField] private float bladeRadius = 0.06f;

        [Header("Charge")]
        [Tooltip("Seconds of holding to reach full charge.")]
        [SerializeField] private float fullChargeTime = 0.8f;

        [Tooltip("Below this charge the swing is a weak flick rather than a committed blow.")]
        [SerializeField] private float minimumCharge = 0.15f;

        [Header("Swing timing, seconds")]
        [SerializeField] private float swingTimeAtMinCharge = 0.20f;
        [SerializeField] private float swingTimeAtFullCharge = 0.42f;
        [SerializeField] private float recoveryAfterHit = 0.25f;
        [SerializeField] private float recoveryAfterMiss = 0.18f;

        [Tooltip("Deliberately the longest recovery in the class: clipping the world must hurt.")]
        [SerializeField] private float recoveryAfterClip = 0.55f;

        [Header("Poses, local to the camera rig")]
        [SerializeField] private Vector3 restPosition = new Vector3(0.28f, -0.26f, 0.42f);
        [SerializeField] private Vector3 restEuler = new Vector3(12f, -16f, 6f);
        [SerializeField] private Vector3 chargedPosition = new Vector3(0.42f, -0.12f, 0.20f);
        [SerializeField] private Vector3 chargedEuler = new Vector3(-28f, 38f, 24f);
        [SerializeField] private Vector3 followThroughPosition = new Vector3(-0.30f, -0.34f, 0.40f);
        [SerializeField] private Vector3 followThroughEuler = new Vector3(26f, -52f, -34f);

        [Header("Tracing")]
        [Tooltip("Sub-steps per physics step. Too few and a fast blade tunnels through a wall.")]
        [SerializeField] private int traceSubSteps = 5;

        [SerializeField] private LayerMask hittableLayers = ~0;

        [Header("Feedback")]
        [SerializeField] private float cleanHitPunch = 1.6f;
        [SerializeField] private float clipPunch = 3.5f;
        [SerializeField] private float shoveReach = 1.45f;
        [SerializeField] private float shoveRadius = 0.42f;
        [SerializeField] private float shoveCooldown = 0.45f;

        private IPlayerInput _input;
        private SurvivalCharacter _survival;
        private ConditionCardView _card;
        private HandsView _hands;
        private SwingState _state = SwingState.Ready;
        private float _charge;
        private float _swingElapsed;
        private float _swingDuration;
        private float _recoveryRemaining;
        private float _shoveCooldownRemaining;
        private float _committedCharge;
        private float _damageMultiplier = 1f;
        private float _swingSpeedScale = 1f;
        private float _recoveryScale = 1f;
        private float _hitstopRemaining;
        private bool _hitstopActive;
        private float _savedTimeScale = 1f;
        private Vector3 _previousHilt;
        private Vector3 _previousTip;
        private bool _hasPreviousBlade;

        private readonly Collider[] _overlapBuffer = new Collider[16];
        private AudioSource _audio;
        private AudioClip _sndHit;
        private AudioClip _sndKill;
        private AudioClip _sndClip;
        private AudioClip _sndShove;

        /// <summary>Current state, for debug overlays and later for animation.</summary>
        public SwingState State => _state;

        /// <summary>Charge built so far, 0 to 1. Zero unless charging.</summary>
        public float Charge => _state == SwingState.Charging ? _charge : 0f;

        /// <summary>True if the last completed swing was cancelled by hitting the environment.</summary>
        public bool LastSwingClipped { get; private set; }

        /// <summary>When true (e.g., shotgun equipped), Left-Click does not start a melee swing.</summary>
        public bool SuppressSwing { get; set; }

        /// <summary>Replaces the input source. Mirrors <see cref="FirstPersonController.SetInput"/>.</summary>
        public void SetInput(IPlayerInput input)
        {
            _input = input;
        }

        /// <summary>Switches the active held 3D weapon transform and melee damage multiplier.</summary>
        /// <summary>Switches the active held 3D weapon transform and full combat feel profile.</summary>
        public void ConfigureWeaponProfile(
            Transform newWeapon,
            float damageMultiplier,
            float tipReach,
            float chargeSeconds,
            float swingSpeedScale,
            float recoveryScale,
            Vector3 restPos,
            Vector3 restRot,
            Vector3 chargePos,
            Vector3 chargeRot)
        {
            if (newWeapon == null) return;
            weapon = newWeapon;
            _damageMultiplier = Mathf.Clamp(damageMultiplier, 0.2f, 3f);
            bladeTip = new Vector3(0f, 0f, Mathf.Clamp(tipReach, 0.28f, 0.95f));
            fullChargeTime = Mathf.Clamp(chargeSeconds, 0.25f, 1.5f);
            _swingSpeedScale = Mathf.Clamp(swingSpeedScale, 0.5f, 1.8f);
            _recoveryScale = Mathf.Clamp(recoveryScale, 0.45f, 1.8f);
            restPosition = restPos;
            restEuler = restRot;
            chargedPosition = chargePos;
            chargedEuler = chargeRot;
            if (_state == SwingState.Ready)
            {
                ApplyPose(0f);
            }
        }

        public void SetActiveWeapon(Transform newWeapon, float damageMultiplier)
        {
            if (newWeapon == null)
            {
                return;
            }

            weapon = newWeapon;
            _damageMultiplier = Mathf.Clamp(damageMultiplier, 0.2f, 3f);
            if (_state == SwingState.Ready)
            {
                ApplyPose(0f);
            }
        }

        private void Awake()
        {
            _input ??= new DeviceInput();
            controller ??= GetComponent<FirstPersonController>();
            _survival = GetComponent<SurvivalCharacter>();
            _card = GetComponent<ConditionCardView>();
            _hands = GetComponent<HandsView>();

            if (weapon != null)
            {
                ApplyPose(0f);
            }

            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 0f;
                _audio.playOnAwake = false;
            }

            _sndHit = BuildToneClip("HitThud", 0.14f, 130f, 52f, noiseMix: 0.55f, gain: 0.72f);
            _sndKill = BuildToneClip("KillCrunch", 0.24f, 110f, 34f, noiseMix: 0.75f, gain: 0.85f);
            _sndClip = BuildToneClip("WallClang", 0.16f, 540f, 220f, noiseMix: 0.30f, gain: 0.55f);
            _sndShove = BuildToneClip("ShoveThump", 0.11f, 95f, 48f, noiseMix: 0.45f, gain: 0.55f);
        }

        private static void SpawnBloodBurst(Vector3 point)
        {
            var shader = Shader.Find("Coldfall/SoftMistParticle");
            if (shader == null)
            {
                return;
            }

            var go = new GameObject("BloodBurstFX");
            go.transform.position = point;
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.30f);
            main.gravityModifier = 1.6f;
            main.startColor = new Color(0.55f, 0.14f, 0.11f, 0.85f);
            main.maxParticles = 14;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.08f;

            var r = go.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(shader) { hideFlags = HideFlags.DontSave };
            mat.SetColor("_BaseColor", new Color(0.58f, 0.15f, 0.12f, 0.82f));
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            ps.Emit(10);
            Object.Destroy(go, 0.9f);
            Object.Destroy(mat, 0.95f);
        }

        private static AudioClip BuildToneClip(string name, float duration, float startHz, float endHz, float noiseMix, float gain)
        {
            const int sr = 22050;
            var count = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            var data = new float[count];
            var phase = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (var i = 0; i < count; i++)
            {
                var u = i / (float)count;
                var env = Mathf.Pow(1f - u, 2.1f);
                var hz = Mathf.Lerp(startHz, endHz, u);
                phase += hz / sr * Mathf.PI * 2f;
                var tone = Mathf.Sin(phase);
                var noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp((tone * (1f - noiseMix) + noise * noiseMix) * env * gain, -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, sr, stream: false);
            clip.SetData(data, 0);
            return clip;
        }

        private void Update()
        {
            if (_input == null || weapon == null || UiInputGate.GameplayBlocked)
            {
                CombatFeedbackState.IsCharging = false;
                return;
            }

            if (_hitstopRemaining > 0f)
            {
                _hitstopRemaining -= Time.unscaledDeltaTime;
                if (_hitstopRemaining <= 0f && _hitstopActive)
                {
                    Time.timeScale = _savedTimeScale;
                    _hitstopActive = false;
                }
                return;
            }

            if (_shoveCooldownRemaining > 0f)
            {
                _shoveCooldownRemaining -= Time.deltaTime;
            }

            if (_input.ShovePressed && _shoveCooldownRemaining <= 0f && !IsBlocked())
            {
                TryShove();
            }

            var bulk = _survival != null
                ? Sim.ClothingInsulation.TotalBulk(_survival.Garments)
                : 0f;
            var effectiveChargeTime = Mathf.Max(0.05f, fullChargeTime * (1f + bulk * 0.25f));

            switch (_state)
            {
                case SwingState.Ready:
                    if (!SuppressSwing && _input.AttackHeld && !IsBlocked())
                    {
                        _state = SwingState.Charging;
                        _charge = 0f;
                    }

                    break;

                case SwingState.Charging:
                    _charge = Mathf.Clamp01(_charge + Time.deltaTime / effectiveChargeTime);

                    if (IsBlocked())
                    {
                        _state = SwingState.Ready;
                        _charge = 0f;
                        break;
                    }

                    if (!_input.AttackHeld)
                    {
                        BeginSwing();
                    }

                    break;

                case SwingState.Recovering:
                    _recoveryRemaining -= Time.deltaTime;
                    if (_recoveryRemaining <= 0f)
                    {
                        _state = SwingState.Ready;
                    }

                    break;
            }

            UpdatePose();
            CombatFeedbackState.IsCharging = _state == SwingState.Charging;
            CombatFeedbackState.Charge01 = _state == SwingState.Charging ? _charge : 0f;
        }

        private void FixedUpdate()
        {
            if (_state != SwingState.Swinging || weapon == null)
            {
                _hasPreviousBlade = false;
                return;
            }

            StepSwing(Time.fixedDeltaTime);
        }

        private bool IsBlocked()
        {
            if (controller != null && controller.IsVaulting)
            {
                return true;
            }

            // Reading the condition card or looking at your hands occupies them. Docs/08, 8.5
            // makes that the whole reason the card can be an explicit status screen without
            // spoiling anything: neither can be used mid-fight.
            if (_card != null && _card.OccupiesHands)
            {
                return true;
            }

            return _hands != null && _hands.OccupiesHands;
        }

        private void BeginSwing()
        {
            var staminaScale = 1f;
            if (_survival != null)
            {
                var bulk = Sim.ClothingInsulation.TotalBulk(_survival.Garments);
                staminaScale = _survival.Stamina.SpendSwing(16f, _charge, bulk);
            }

            _committedCharge = Mathf.Max(minimumCharge, _charge) * staminaScale;
            _swingDuration = Mathf.Lerp(swingTimeAtMinCharge, swingTimeAtFullCharge, _committedCharge) * _swingSpeedScale;
            _swingElapsed = 0f;
            _charge = 0f;
            _hasPreviousBlade = false;
            LastSwingClipped = false;
            _state = SwingState.Swinging;
        }

        private void TryShove()
        {
            if (_survival != null && !_survival.Stamina.TrySpendShove())
            {
                return;
            }

            _shoveCooldownRemaining = shoveCooldown;
            _state = SwingState.Ready;
            _charge = 0f;

            var origin = weapon.parent != null ? weapon.parent.position : transform.position + Vector3.up * 1.5f;
            var forward = weapon.parent != null ? weapon.parent.forward : transform.forward;
            var end = origin + forward * shoveReach;

            var count = Physics.OverlapCapsuleNonAlloc(
                origin, end, shoveRadius, _overlapBuffer, hittableLayers, QueryTriggerInteraction.Ignore);

            for (var i = 0; i < count; i++)
            {
                var col = _overlapBuffer[i];
                if (col == null || col.transform.IsChildOf(transform))
                {
                    continue;
                }

                var target = col.GetComponentInParent<MeleeTarget>();
                if (target != null)
                {
                    target.ReceiveShove(origin);
                    CombatFeedbackState.ReportShove();
                    if (_audio != null && _sndShove != null) _audio.PlayOneShot(_sndShove, 0.85f);
                    controller?.AddViewPunch(1.8f, 0f);
                    NoiseWorld.Current?.Emit(end, Sim.NoiseRadius.MeleeOnFlesh * 0.5f, Sim.NoiseType.Impact);
                    return;
                }
            }

            controller?.AddViewPunch(0.9f, 0f);
        }

        /// <summary>
        /// Advances the arc and traces the blade along it. The arc is sub-stepped: at full
        /// charge the tip covers more than a metre in a single physics step, which is wider
        /// than a doorframe, so testing only at the step boundaries would let the blade pass
        /// straight through the thing it is supposed to clip.
        /// </summary>
        private void StepSwing(float delta)
        {
            var steps = Mathf.Max(1, traceSubSteps);
            var startT = Mathf.Clamp01(_swingElapsed / _swingDuration);
            _swingElapsed += delta;
            var endT = Mathf.Clamp01(_swingElapsed / _swingDuration);

            for (var i = 1; i <= steps; i++)
            {
                var t = Mathf.Lerp(startT, endT, i / (float)steps);
                ApplySwingPose(t);

                var hilt = weapon.TransformPoint(bladeHilt);
                var tip = weapon.TransformPoint(bladeTip);

                if (_hasPreviousBlade && Trace(hilt, tip))
                {
                    return;
                }

                _previousHilt = hilt;
                _previousTip = tip;
                _hasPreviousBlade = true;
            }

            if (endT < 1f)
            {
                return;
            }

            EndSwing(recoveryAfterMiss);
        }

        /// <summary>
        /// Tests the blade where it is now. A target anywhere in the overlap wins over scenery,
        /// so a zombie standing in a doorway can be hit even though the doorframe is also in
        /// range: the player aimed at the zombie, and the frame is not what they meant.
        /// </summary>
        private bool Trace(Vector3 hilt, Vector3 tip)
        {
            var count = Physics.OverlapCapsuleNonAlloc(
                hilt, tip, bladeRadius, _overlapBuffer, hittableLayers, QueryTriggerInteraction.Ignore);

            if (count == 0)
            {
                return false;
            }

            Collider scenery = null;

            for (var i = 0; i < count; i++)
            {
                var collider = _overlapBuffer[i];
                if (collider == null || collider.transform.IsChildOf(transform))
                {
                    continue;
                }

                var target = collider.GetComponentInParent<MeleeTarget>();
                if (target != null)
                {
                    var point = collider.ClosestPoint(tip);
                    target.ReceiveHit(_committedCharge * _damageMultiplier, point);
                    _hitstopRemaining = 0.042f;
                    if (!_hitstopActive && Time.timeScale > 0.2f)
                    {
                        _savedTimeScale = Time.timeScale;
                        Time.timeScale = 0.08f;
                        _hitstopActive = true;
                    }
                    SpawnBloodBurst(point);
                    if (_audio != null)
                    {
                        var isKill = CombatFeedbackState.LastKind == CombatFeedbackKind.ZombieKill;
                        var clip = isKill ? _sndKill : _sndHit;
                        if (clip != null) _audio.PlayOneShot(clip, Mathf.Lerp(0.65f, 1.0f, _committedCharge));
                    }
                    NoiseWorld.Current?.Emit(point, Sim.NoiseRadius.MeleeOnFlesh, Sim.NoiseType.Impact);
                    controller?.AddViewPunch(cleanHitPunch * _committedCharge, -cleanHitPunch * 0.4f * _committedCharge);
                    EndSwing(recoveryAfterHit);
                    return true;
                }

                scenery ??= collider;
            }

            if (scenery == null)
            {
                return false;
            }

            // Clipped the world. Cancel hard: the swing is spent, the view is kicked the other
            // way, and the recovery is the longest in the class.
            LastSwingClipped = true;
            CombatFeedbackState.ReportWallClip();
            if (_audio != null && _sndClip != null) _audio.PlayOneShot(_sndClip, 0.85f);
            NoiseWorld.Current?.Emit(scenery.ClosestPoint(tip), Sim.NoiseRadius.MeleeOnHard, Sim.NoiseType.Impact);
            controller?.AddViewPunch(-clipPunch * _committedCharge, clipPunch * 0.6f * _committedCharge);
            EndSwing(recoveryAfterClip);
            return true;
        }

        private void EndSwing(float recovery)
        {
            _recoveryRemaining = recovery * _recoveryScale;
            _hasPreviousBlade = false;
            _state = SwingState.Recovering;
        }

        private void OnDisable()
        {
            if (_hitstopActive)
            {
                Time.timeScale = _savedTimeScale;
                _hitstopActive = false;
            }
        }

        private void UpdatePose()
        {
            switch (_state)
            {
                case SwingState.Ready:
                    ApplyPose(0f);
                    break;

                case SwingState.Charging:
                    // Ease so the last of the wind-up is slow: the player can see the swing is
                    // nearly ready without a charge meter.
                    ApplyPose(Mathf.SmoothStep(0f, 1f, _charge));
                    break;

                case SwingState.Recovering:
                    var back = 1f - Mathf.Clamp01(_recoveryRemaining / Mathf.Max(0.01f, recoveryAfterClip));
                    weapon.localPosition = Vector3.Lerp(weapon.localPosition, restPosition, back * 0.35f);
                    weapon.localRotation = Quaternion.Slerp(
                        weapon.localRotation, Quaternion.Euler(restEuler), back * 0.35f);
                    break;
            }
        }

        /// <summary>Rest pose to fully charged, by <paramref name="t"/> from 0 to 1.</summary>
        private void ApplyPose(float t)
        {
            weapon.localPosition = Vector3.Lerp(restPosition, chargedPosition, t);
            weapon.localRotation = Quaternion.Slerp(
                Quaternion.Euler(restEuler), Quaternion.Euler(chargedEuler), t);
        }

        /// <summary>Charged pose through to follow-through, by <paramref name="t"/> from 0 to 1.</summary>
        private void ApplySwingPose(float t)
        {
            // Fast through the middle of the arc, slower at both ends: the blade should look
            // like it is being thrown rather than driven at a constant rate.
            var eased = t * t * (3f - 2f * t);
            weapon.localPosition = Vector3.Lerp(chargedPosition, followThroughPosition, eased);
            weapon.localRotation = Quaternion.Slerp(
                Quaternion.Euler(chargedEuler), Quaternion.Euler(followThroughEuler), eased);
        }

        private void OnDrawGizmosSelected()
        {
            if (weapon == null)
            {
                return;
            }

            Gizmos.color = _state == SwingState.Swinging ? Color.red : Color.yellow;
            var hilt = weapon.TransformPoint(bladeHilt);
            var tip = weapon.TransformPoint(bladeTip);
            Gizmos.DrawLine(hilt, tip);
            Gizmos.DrawWireSphere(tip, bladeRadius);
        }
    }
}
