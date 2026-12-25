using Coldfall.Sim;
using Coldfall.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Coldfall.Player
{
    /// <summary>
    /// Handles first-person grapple struggles, emergency-exit firearm shots with cold/injury aim
    /// sway (docs/04-zombies-and-combat.md, 4.7 and 4.8), and the 2.5 m contextual interaction
    /// prompt for boarding windows and administering antifungal doses (docs/08-audio-and-ui.md, 8.5).
    /// </summary>
    [RequireComponent(typeof(SurvivalCharacter))]
    [RequireComponent(typeof(FirstPersonController))]
    public sealed class PlayerCombatAndInteraction : MonoBehaviour, IGrabbableTarget
    {
        [Header("Contextual interaction (docs/08, 8.5)")]
        [SerializeField] private Transform viewTransform;
        [SerializeField] private float interactionReachMetres = 2.5f;

        [Header("Emergency firearm (docs/04, 4.8: rare, single-digit ammo, 320 m noise)")]
        [SerializeField] private int shotgunShellsRemaining = 2;
        [SerializeField] private float shotgunDamage = 95f;
        [SerializeField] private float shotgunEffectiveRange = 28f;

        private SurvivalCharacter _character;
        private FirstPersonController _controller;
        private Unity.Mathematics.Random _random = new Unity.Mathematics.Random(0xC01DFA11u);
        private string _promptLine = string.Empty;
        private ThermalPortalComponent _hoveredPortal;
        private AntifungalVialPickup _hoveredVial;
        private GUIStyle _promptStyle;
        private float _shotgunCooldown;
        private float _muzzleFlashTimer;
        private float _pumpRackTimer;
        private Light _muzzleLight;
        private System.Func<int> _ammoCountProvider;
        private System.Func<bool> _consumeShellCallback;

        /// <summary>Active grapple encounter state.</summary>
        public GrappleEncounter Grapple { get; } = new GrappleEncounter();

        /// <summary>Remaining shotgun shells (reads from Inventory when bound by <c>WeaponSwitcher</c>).</summary>
        public int ShotgunShellsRemaining => _ammoCountProvider != null ? _ammoCountProvider() : shotgunShellsRemaining;

        /// <summary>Binds shotgun ammo directly to the player's inventory so no hidden ammo exists.</summary>
        public void BindInventoryAmmo(System.Func<int> getCount, System.Func<bool> consumeOne)
        {
            _ammoCountProvider = getCount;
            _consumeShellCallback = consumeOne;
        }

        /// <inheritdoc />
        public Vector3 Position => transform.position;

        /// <summary>Assigns the camera transform during scene generation.</summary>
        public void Configure(Transform cameraTransform, int initialShells = 2)
        {
            viewTransform = cameraTransform;
            shotgunShellsRemaining = initialShells;
        }

        private void Awake()
        {
            _character = GetComponent<SurvivalCharacter>();
            _controller = GetComponent<FirstPersonController>();
            if (viewTransform == null && Camera.main != null)
            {
                viewTransform = Camera.main.transform;
            }
        }

        private void OnEnable()
        {
            GrappleWorldRegistry.Register(this);
        }

        private void OnDisable()
        {
            GrappleWorldRegistry.Unregister(this);
        }

        /// <inheritdoc />
        public bool TryReceiveGrab(ZombieFreezing freezing, bool isProneCrawler, out bool shovedOff)
        {
            shovedOff = false;
            if (UiInputGate.OnMainMenu || _character == null || _character.Body.HasBledOut)
            {
                return false;
            }

            var part = isProneCrawler ? BodyPart.LeftLeg : BodyPart.LeftArm;
            Grapple.Begin(freezing, part);

            // Immediate physical swipe/grab damage so zombie attacks unmistakably hurt!
            var dmg = isProneCrawler ? 9f : 13f;
            _character.Body.ApplyImpactBloodLoss(dmg);
            if (_random.NextFloat(0f, 1f) < 0.35f)
            {
                _character.Body.Inflict(WoundType.Scratch, part);
            }

            CombatFeedbackState.ReportPlayerDamaged(dmg);
            PlayOneShotProcedural("ZombieHitPlayer", 0.20f, 115f, 48f, noiseMix: 0.65f, gain: 0.90f);

            // Firm close-range view kick so the grab reads clearly without twisting the screen.
            _controller.AddViewPunch(4.2f, -4.8f);
            return true;
        }

        private void Update()
        {
            if (_shotgunCooldown > 0f) _shotgunCooldown -= Time.deltaTime;
            if (_muzzleFlashTimer > 0f)
            {
                _muzzleFlashTimer -= Time.deltaTime;
                if (_muzzleFlashTimer <= 0f && _muzzleLight != null) _muzzleLight.enabled = false;
            }
            if (_pumpRackTimer > 0f)
            {
                _pumpRackTimer -= Time.deltaTime;
                if (_pumpRackTimer <= 0f)
                {
                    PlayOneShotProcedural("ShotgunRack", 0.16f, 640f, 380f, noiseMix: 0.55f, gain: 0.55f);
                }
            }

            if (UiInputGate.GameplayBlocked)
            {
                _promptLine = string.Empty;
                return;
            }

            if (Grapple.IsActive)
            {
                StepActiveGrapple(Time.deltaTime);
                _promptLine = "[RMB] Shove off   /   [LMB] Struggle free";
                return;
            }

            UpdateContextualInteraction();
        }

        private void StepActiveGrapple(float dt)
        {
            _controller.SpeedMultiplier = 0f;

            var mouse = Mouse.current;
            var kb = Keyboard.current;

            if (mouse != null && mouse.rightButton.wasPressedThisFrame)
            {
                if (Grapple.TryInterruptWithShove(_character.Stamina))
                {
                    _controller.AddViewPunch(-5f, 4f);
                    RestoreMovementSpeed();
                    return;
                }
            }

            if ((mouse != null && mouse.leftButton.wasPressedThisFrame)
                || (kb != null && kb.spaceKey.wasPressedThisFrame))
            {
                var bulk = ClothingInsulation.TotalBulk(_character.Garments);
                var res = Grapple.ApplyStruggle(
                    0.46f,
                    _character.Body.MeleeMultiplier,
                    _character.Stamina.Normalized,
                    bulk);

                _controller.AddViewPunch(-2.2f, 2.8f);
                if (res == GrappleResolution.BrokenFree)
                {
                    RestoreMovementSpeed();
                    return;
                }
            }

            var stepOutcome = Grapple.Step(
                dt,
                _character.Body,
                _character.Illnesses,
                _character.Bite,
                _character.Garments,
                ref _random);

            if (!Grapple.IsActive)
            {
                if (stepOutcome == GrappleResolution.Bitten)
                {
                    _controller.AddViewPunch(14f, -9f);
                }

                RestoreMovementSpeed();
            }
        }

        private void RestoreMovementSpeed()
        {
            _controller.SpeedMultiplier = _character.Body.MovementMultiplier * (_character.Bite.CanRun ? 1f : 0.45f);
        }

        private void UpdateContextualInteraction()
        {
            _promptLine = string.Empty;
            _hoveredPortal = null;
            _hoveredVial = null;

            if (viewTransform == null)
            {
                return;
            }

            if (!Physics.Raycast(viewTransform.position, viewTransform.forward, out var hit, interactionReachMetres, ~0, QueryTriggerInteraction.Collide))
            {
                return;
            }

            _hoveredVial = hit.collider.GetComponentInParent<AntifungalVialPickup>();
            if (_hoveredVial != null && _hoveredVial.Dose != null && !_hoveredVial.Dose.IsConsumed)
            {
                _promptLine = _hoveredVial.Dose.IsRuined
                    ? "Antifungal vial (frozen solid — ruined)"
                    : _character.Bite.IsInfected
                        ? "[E] Inject antifungal dose"
                        : "Antifungal vial (intact — keep above -5 C)";

                if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame
                    && !_hoveredVial.Dose.IsRuined && _character.Bite.IsInfected)
                {
                    var vial = _hoveredVial.Take();
                    if (vial != null)
                    {
                        var room = ThermalWorld.Current?.RoomAt(transform.position);
                        _character.Bite.TryAdministerDose(vial, new AntifungalMonitorContext
                        {
                            IsIndoors = _character.IsIndoors,
                            BuildingId = room != null ? room.GetInstanceID() : 0,
                            HydrationPercent = _character.Needs.HydrationPercent,
                            Calories = _character.Needs.Calories,
                            CoreCelsius = _character.Core.Celsius + _character.Bite.FeverCelsiusOffset,
                        });
                    }
                }

                return;
            }

            _hoveredPortal = hit.collider.GetComponentInParent<ThermalPortalComponent>();
            if (_hoveredPortal != null && _hoveredPortal.Barricade.PlankCount < PortalBarricade.MaxPlanks)
            {
                _promptLine = $"[E] Board opening ({_hoveredPortal.Barricade.PlankCount}/{PortalBarricade.MaxPlanks})";
                if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                {
                    _hoveredPortal.TryBoardUp();
                }
            }
        }

        /// <summary>Public entry point for Left-Click firing when the shotgun is held in slot 4.</summary>
        public void TryFireShotgunFromClick()
        {
            if (ShotgunShellsRemaining > 0 && _shotgunCooldown <= 0f && !Grapple.IsActive && !UiInputGate.GameplayBlocked)
            {
                FireEmergencyShotgun();
            }
        }

        private void FireEmergencyShotgun()
        {
            if (_consumeShellCallback != null)
            {
                if (!_consumeShellCallback())
                {
                    return;
                }
            }
            else
            {
                shotgunShellsRemaining--;
            }

            _shotgunCooldown = 0.78f;
            _pumpRackTimer = 0.34f;
            NoiseWorld.Current?.Emit(transform.position, NoiseRadius.Shotgun, NoiseType.Gunshot);
            _controller.AddViewPunch(-6.5f, 2.2f);
            PlayShotgunBlastAudio();
            TriggerMuzzleFlashAndSmoke();

            if (viewTransform == null)
            {
                return;
            }

            // Docs/04, 4.8: a shivering, exhausted or arm-injured character cannot shoot straight.
            var steadiness = _character.Body.AimSteadiness * _character.Bite.AimSteadinessMultiplier;
            if (_character.Core.LastBalance.Shivering > 0f) steadiness *= 0.45f;
            if (_character.Stamina.IsGasping) steadiness *= 0.60f;

            // True 7-pellet buckshot spread cone instead of a single rifle raycast!
            var coneDegrees = Mathf.Lerp(10.5f, 4.2f, Mathf.Clamp01(steadiness));
            const int pellets = 7;
            var perPelletCharge = (shotgunDamage / pellets) / 22f;
            var hits = 0;

            for (var p = 0; p < pellets; p++)
            {
                var yawJitter = (UnityEngine.Random.value - 0.5f) * 2f * coneDegrees;
                var pitchJitter = (UnityEngine.Random.value - 0.5f) * 2f * coneDegrees;
                var shotDir = Quaternion.Euler(pitchJitter, yawJitter, 0f) * viewTransform.forward;

                if (Physics.Raycast(viewTransform.position, shotDir, out var hit, shotgunEffectiveRange, ~0, QueryTriggerInteraction.Ignore))
                {
                    var target = hit.collider.GetComponentInParent<MeleeTarget>();
                    if (target != null)
                    {
                        hits++;
                        target.ReceiveHit(perPelletCharge, hit.point);
                    }
                }
            }

            if (hits == 0)
            {
                CombatFeedbackState.ReportShotMiss();
            }
        }

        private void TriggerMuzzleFlashAndSmoke()
        {
            if (viewTransform == null) return;

            if (_muzzleLight == null)
            {
                var lg = new GameObject("ShotgunMuzzleFlash");
                lg.transform.SetParent(viewTransform, false);
                lg.transform.localPosition = new Vector3(0.18f, -0.10f, 0.72f);
                _muzzleLight = lg.AddComponent<Light>();
                _muzzleLight.type = LightType.Point;
                _muzzleLight.color = new Color(1.0f, 0.74f, 0.35f, 1f);
                _muzzleLight.range = 10f;
                _muzzleLight.intensity = 5.5f;
            }

            _muzzleLight.enabled = true;
            _muzzleFlashTimer = 0.085f;

            var shader = Shader.Find("Coldfall/SoftMistParticle");
            if (shader == null) return;
            var sg = new GameObject("ShotgunSmokeFX");
            sg.transform.position = viewTransform.position + viewTransform.forward * 0.85f + viewTransform.right * 0.16f - viewTransform.up * 0.10f;
            var ps = sg.AddComponent<ParticleSystem>();
            var m = ps.main;
            m.loop = false; m.playOnAwake = false;
            m.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 2.2f);
            m.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.48f);
            m.startColor = new Color(0.84f, 0.85f, 0.86f, 0.55f);
            var em = ps.emission; em.enabled = false;
            var r = sg.GetComponent<ParticleSystemRenderer>();
            var mat = new Material(shader) { hideFlags = HideFlags.DontSave };
            mat.SetColor("_BaseColor", new Color(0.82f, 0.83f, 0.84f, 0.50f));
            r.sharedMaterial = mat;
            ps.Emit(12);
            Destroy(sg, 1.1f);
            Destroy(mat, 1.15f);
        }

        private void PlayOneShotProcedural(string name, float duration, float startHz, float endHz, float noiseMix, float gain)
        {
            var src = GetComponent<AudioSource>() ?? gameObject.AddComponent<AudioSource>();
            src.spatialBlend = 0f;
            const int sr = 22050;
            var count = Mathf.Max(64, (int)(sr * duration));
            var data = new float[count];
            var phase = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (var i = 0; i < count; i++)
            {
                var u = i / (float)count;
                var env = Mathf.Pow(1f - u, 1.9f);
                var hz = Mathf.Lerp(startHz, endHz, u);
                phase += hz / sr * Mathf.PI * 2f;
                data[i] = Mathf.Clamp((Mathf.Sin(phase) * (1f - noiseMix) + (float)(rng.NextDouble() * 2.0 - 1.0) * noiseMix) * env * gain, -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, sr, stream: false);
            clip.SetData(data, 0);
            src.PlayOneShot(clip, gain);
            Destroy(clip, duration + 0.5f);
        }

        private void PlayShotgunBlastAudio()
        {
            var src = GetComponent<AudioSource>();
            if (src == null)
            {
                src = gameObject.AddComponent<AudioSource>();
                src.spatialBlend = 0f;
            }

            const int sr = 22050;
            const int count = (int)(sr * 0.42f);
            var data = new float[count];
            var rng = new System.Random(4409);
            for (var i = 0; i < count; i++)
            {
                var u = i / (float)count;
                var env = Mathf.Pow(1f - u, 1.85f);
                var boom = Mathf.Sin(u * 2f * Mathf.PI * 62f * (1f - u * 0.4f)) * 0.7f;
                var blast = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.9f;
                data[i] = Mathf.Clamp((boom + blast) * env, -1f, 1f);
            }

            var clip = AudioClip.Create("ShotgunBlast", count, 1, sr, stream: false);
            clip.SetData(data, 0);
            src.PlayOneShot(clip, 0.95f);
            Destroy(clip, 1.0f);
        }

        private void OnGUI()
        {
            // Docs/08, 8.5: single-line bottom-centre contextual prompt inside 2.5 m, hidden behind menus.
            if (UiInputGate.GameplayBlocked || string.IsNullOrEmpty(_promptLine))
            {
                return;
            }

            _promptStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15,
                normal = { textColor = new Color(0.88f, 0.86f, 0.81f, 0.92f) },
            };

            var rect = new Rect((Screen.width - 480f) * 0.5f, Screen.height - 130f, 480f, 28f);
            GUI.Label(rect, _promptLine, _promptStyle);
        }
    }
}
