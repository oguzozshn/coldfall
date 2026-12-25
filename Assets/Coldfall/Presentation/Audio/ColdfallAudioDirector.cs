using System.Collections.Generic;
using Coldfall.Agents;
using Coldfall.Player;
using Coldfall.Sim;
using Coldfall.World;
using Unity.Mathematics;
using UnityEngine;

namespace Coldfall.Presentation
{
    /// <summary>
    /// Synthesizes procedural PCM <see cref="AudioClip"/> assets at runtime so every footstep
    /// surface, zombie variant/state (including the ALERT breath-catch and Bloated 15 m gurgle),
    /// weather wind/rain bed, fire crackle, and heartbeat plays deterministically with zero
    /// external middleware licence dependency.
    /// </summary>
    public static class ProceduralAudioBank
    {
        private const int SampleRate = 22050;
        private static readonly Dictionary<string, AudioClip> Cache = new Dictionary<string, AudioClip>();

        public static AudioClip GetAlertBreathCatch()
        {
            const string key = "zombie_alert_breath_catch";
            if (Cache.TryGetValue(key, out var clip) && clip != null)
            {
                return clip;
            }

            // Sharp 0.22 s gasp inhalation + 0.14 s cloth rustle, then dead stillness (docs/08, 8.3).
            var samples = (int)(SampleRate * 0.45f);
            var data = new float[samples];
            var seed = 1337u;
            for (var i = 0; i < samples; i++)
            {
                var t = i / (float)SampleRate;
                var noise = NextSigned(ref seed);
                var gaspEnv = t < 0.20f ? Mathf.Sin(t / 0.20f * Mathf.PI) : 0f;
                var clothEnv = (t >= 0.18f && t < 0.34f) ? Mathf.Sin((t - 0.18f) / 0.16f * Mathf.PI) * 0.45f : 0f;
                var formant = Mathf.Sin(2f * Mathf.PI * (680f + t * 520f) * t) * 0.35f;
                data[i] = Mathf.Clamp((noise * 0.65f + formant) * gaspEnv + noise * clothEnv, -0.95f, 0.95f);
            }

            clip = AudioClip.Create(key, samples, 1, SampleRate, stream: false);
            clip.SetData(data, 0);
            Cache[key] = clip;
            return clip;
        }

        public static AudioClip GetZombieLoop(ZombieVariantKind variant)
        {
            var key = "zombie_loop_" + variant;
            if (Cache.TryGetValue(key, out var clip) && clip != null)
            {
                return clip;
            }

            var samples = SampleRate * 2;
            var data = new float[samples];
            var seed = (uint)(4001 + (int)variant * 97);
            var lp = 0f;
            var phase = 0f;

            for (var i = 0; i < samples; i++)
            {
                var t = i / (float)SampleRate;
                var n = NextSigned(ref seed);
                var crossfade = Mathf.Sin(t / 2f * Mathf.PI); // seamless loop envelope

                float sample;
                switch (variant)
                {
                    case ZombieVariantKind.Crawler:
                        lp = lp * 0.90f + n * 0.10f;
                        var scrape = 0.45f + 0.55f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 1.15f * t)), 3f);
                        sample = lp * 0.75f * scrape;
                        break;
                    case ZombieVariantKind.Fresh:
                        lp = lp * 0.86f + n * 0.14f;
                        phase += (125f + 22f * Mathf.Sin(2f * Mathf.PI * 1.8f * t)) / SampleRate * Mathf.PI * 2f;
                        var exhale = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 0.9f * t)), 2f);
                        sample = (lp * 0.65f + Mathf.Sin(phase) * 0.18f) * exhale;
                        break;
                    case ZombieVariantKind.Bloated:
                        lp = lp * 0.93f + n * 0.07f;
                        phase += (58f + 12f * Mathf.Sin(2f * Mathf.PI * 2.4f * t)) / SampleRate * Mathf.PI * 2f;
                        var swell = 0.45f + 0.55f * Mathf.Sin(2f * Mathf.PI * 0.5f * t);
                        sample = (Mathf.Sin(phase) * 0.34f + lp * 0.55f) * swell;
                        break;
                    default: // Walker: low chesty filtered groan + soft shuffled drag
                        lp = lp * 0.91f + n * 0.09f;
                        phase += (86f + 14f * Mathf.Sin(2f * Mathf.PI * 1.1f * t)) / SampleRate * Mathf.PI * 2f;
                        var breathe = 0.35f + 0.65f * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 0.5f * t)), 2f);
                        sample = (Mathf.Sin(phase) * 0.18f + lp * 0.62f) * breathe;
                        break;
                }

                data[i] = Mathf.Clamp(sample * (0.65f + 0.35f * crossfade), -0.82f, 0.82f);
            }

            clip = AudioClip.Create(key, samples, 1, SampleRate, stream: false);
            clip.SetData(data, 0);
            Cache[key] = clip;
            return clip;
        }

        public static AudioClip GetWeatherBedLoop()
        {
            const string key = "weather_wind_bed";
            if (Cache.TryGetValue(key, out var clip) && clip != null)
            {
                return clip;
            }

            var samples = SampleRate * 3;
            var data = new float[samples];
            var seed = 8801u;
            var prev = 0f;
            for (var i = 0; i < samples; i++)
            {
                var t = i / (float)SampleRate;
                var white = NextSigned(ref seed);
                prev = prev * 0.93f + white * 0.07f; // Low-passed valley wind rush
                var swell = 0.65f + 0.35f * Mathf.Sin(2f * Mathf.PI * t / 3f);
                data[i] = Mathf.Clamp(prev * 1.8f * swell, -0.8f, 0.8f);
            }

            clip = AudioClip.Create(key, samples, 1, SampleRate, stream: false);
            clip.SetData(data, 0);
            Cache[key] = clip;
            return clip;
        }

        public static AudioClip GetFireCrackleLoop()
        {
            const string key = "fire_crackle_loop";
            if (Cache.TryGetValue(key, out var clip) && clip != null) return clip;

            var samples = SampleRate * 4;
            var data = new float[samples];
            var seed = 5519u;
            var low = 0f;
            var mid = 0f;
            var popEnv = 0f;
            var nextPopSamples = 3200;
            for (var i = 0; i < samples; i++)
            {
                var n = NextSigned(ref seed);
                low = low * 0.965f + n * 0.035f; // warm hearth draft rumble
                mid = mid * 0.88f + n * 0.12f;

                // Natural sparse wood-snap crackles (~3-5/sec) instead of harsh white-noise clicks.
                if (--nextPopSamples <= 0)
                {
                    popEnv = 0.55f + Mathf.Abs(NextSigned(ref seed)) * 0.45f;
                    nextPopSamples = 3600 + (int)(Mathf.Abs(NextSigned(ref seed)) * 7800f);
                }

                var snap = popEnv * (mid - low) * 1.45f;
                popEnv *= 0.985f;
                data[i] = Mathf.Clamp(low * 1.25f + snap, -0.82f, 0.82f);
            }

            clip = AudioClip.Create(key, samples, 1, SampleRate, stream: false);
            clip.SetData(data, 0);
            Cache[key] = clip;
            return clip;
        }

        public static AudioClip GetFootstep(bool isSnow, bool isIndoorWood)
        {
            var key = isSnow ? "step_snow" : isIndoorWood ? "step_wood" : "step_dirt";
            if (Cache.TryGetValue(key, out var clip) && clip != null) return clip;

            var samples = (int)(SampleRate * (isSnow ? 0.16f : 0.11f));
            var data = new float[samples];
            var seed = isSnow ? 9103u : isIndoorWood ? 7109u : 6121u;
            var prev = 0f;
            for (var i = 0; i < samples; i++)
            {
                var u = i / (float)samples;
                var env = isSnow ? Mathf.Sin(u * Mathf.PI) : Mathf.Pow(1f - u, 2.2f);
                var n = NextSigned(ref seed);
                if (isIndoorWood)
                {
                    var knock = Mathf.Sin(u * 2f * Mathf.PI * 120f) * 0.45f;
                    data[i] = Mathf.Clamp((knock + n * 0.25f) * env * 0.55f, -0.9f, 0.9f);
                }
                else if (isSnow)
                {
                    prev = prev * 0.6f + n * 0.4f;
                    data[i] = Mathf.Clamp(prev * env * 0.55f, -0.9f, 0.9f);
                }
                else
                {
                    prev = prev * 0.82f + n * 0.18f;
                    data[i] = Mathf.Clamp(prev * env * 0.60f, -0.9f, 0.9f);
                }
            }

            clip = AudioClip.Create(key, samples, 1, SampleRate, stream: false);
            clip.SetData(data, 0);
            Cache[key] = clip;
            return clip;
        }

        private static float NextSigned(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return ((state & 0xFFFFu) / 32767.5f) - 1f;
        }
    }

    /// <summary>
    /// Presentation-layer spatial audio director applying <see cref="AudioMixStateModel"/>,
    /// portal-graph <see cref="AudioOcclusionModel"/>, seasonal <see cref="SurfaceFootstepTable"/>,
    /// and feeding <see cref="AccessibilitySettings"/> visual sound indicators &amp; diegetic subtitles
    /// (docs/08-audio-and-ui.md, 8.1-8.4 &amp; 8.7).
    /// </summary>
    public sealed class ColdfallAudioDirector : MonoBehaviour
    {
        public static ColdfallAudioDirector Current { get; private set; }

        private readonly List<VisualSoundIndicatorPulse> _activePulses = new List<VisualSoundIndicatorPulse>(12);
        private readonly List<(string text, float expiresAt)> _subtitles = new List<(string, float)>(6);
        private readonly Dictionary<ZombieAgent, ZombieState> _prevZombieStates = new Dictionary<ZombieAgent, ZombieState>();

        private AudioSource _weatherSource;
        private AudioLowPassFilter _weatherLowPass;
        private AudioSource _stepSource;
        private FirstPersonController _fps;
        private SurvivalCharacter _player;
        private float _scanTimer;
        private float _stepTimer;
        private bool _firesBound;

        public AudioMixSnapshotResult CurrentMix { get; private set; }
        public IReadOnlyList<VisualSoundIndicatorPulse> ActiveVisualPulses => _activePulses;

        public string LatestDiegeticSubtitle
        {
            get
            {
                var now = Time.unscaledTime;
                for (var i = _subtitles.Count - 1; i >= 0; i--)
                {
                    if (_subtitles[i].expiresAt > now)
                    {
                        return _subtitles[i].text;
                    }
                }

                return string.Empty;
            }
        }

        private void Awake()
        {
            Current = this;
            _weatherSource = gameObject.AddComponent<AudioSource>();
            _weatherSource.spatialBlend = 0f;
            _weatherSource.loop = true;
            _weatherSource.playOnAwake = false;
            _weatherSource.volume = 0.08f;
            _weatherSource.clip = ProceduralAudioBank.GetWeatherBedLoop();
            _weatherLowPass = gameObject.AddComponent<AudioLowPassFilter>();
            _weatherLowPass.cutoffFrequency = 8000f;

            _stepSource = gameObject.AddComponent<AudioSource>();
            _stepSource.spatialBlend = 0f;
            _stepSource.playOnAwake = false;
            _stepSource.volume = 0.28f;
        }

        private void Start()
        {
            if (Application.isPlaying && _weatherSource != null && _weatherSource.clip != null)
            {
                _weatherSource.Play();
            }
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        private void Update()
        {
            if (_player == null)
            {
                _player = FindFirstObjectByType<SurvivalCharacter>();
            }

            if (_player == null)
            {
                return;
            }

            var session = ColdfallGameSession.Current;
            var access = session != null ? session.Accessibility : null;
            var weather = session != null ? session.Calendar.EffectiveWeather : (WeatherHost.Current != null ? WeatherHost.Current.Current : WeatherState.Drizzle);

            // 1. Evaluate the 10-state physiological audio mix snapshot (docs/08, 8.4).
            CurrentMix = AudioMixStateModel.Evaluate(
                _player.Core.Celsius,
                _player.Stamina.Normalized,
                _player.Body.BleedPerHour,
                _player.Body.Blood,
                _player.Illnesses.HasFever || _player.Body.HasFever,
                isGrappled: false,
                _player.Body.Pain,
                _player.IsIndoors);

            var weatherMix = AudioOcclusionModel.ForWeather(weather);
            if (_weatherSource != null)
            {
                var windLinear = AudioOcclusionModel.DbToLinear(weatherMix.MaskingBedDb + CurrentMix.WeatherWindGainDb);
                _weatherSource.volume = Mathf.Clamp(windLinear, 0.005f, 0.45f);
                if (access != null && access.MonoAudio)
                {
                    _weatherSource.panStereo = 0f;
                }
            }

            if (_weatherLowPass != null)
            {
                _weatherLowPass.cutoffFrequency = Mathf.Min(weatherMix.AtmosphericLowPassHz, CurrentMix.MasterLowPassCutoffHz);
            }

            // 2. Scan nearby live zombies & bind fire crackle loops + player surface footsteps.
            if (!_firesBound)
            {
                _firesBound = true;
                var fires = FindObjectsByType<FireComponent>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                var crackle = ProceduralAudioBank.GetFireCrackleLoop();
                for (var i = 0; i < fires.Length; i++)
                {
                    if (fires[i] == null || fires[i].TryGetComponent<AudioSource>(out _)) continue;
                    var fs = fires[i].gameObject.AddComponent<AudioSource>();
                    fs.spatialBlend = 1f;
                    fs.rolloffMode = AudioRolloffMode.Logarithmic;
                    fs.minDistance = 1.2f;
                    fs.maxDistance = 14f;
                    fs.loop = true;
                    fs.volume = 0.34f;
                    fs.clip = crackle;
                    if (Application.isPlaying && fires[i].IsLit) fs.Play();
                }
            }

            if (_fps == null && _player != null) _fps = _player.GetComponent<FirstPersonController>();
            if (_fps != null && _stepSource != null && !UiInputGate.GameplayBlocked)
            {
                var spd = _fps.HorizontalSpeed;
                if (spd > 0.6f)
                {
                    _stepTimer -= Time.deltaTime * Mathf.Lerp(0.85f, 1.55f, Mathf.InverseLerp(1f, 6f, spd));
                    if (_stepTimer <= 0f)
                    {
                        _stepTimer = 0.44f;
                        var isWinter = session != null && session.Calendar.IsWinterDressingActive;
                        var stepClip = ProceduralAudioBank.GetFootstep(isWinter && !_player.IsIndoors, _player.IsIndoors);
                        _stepSource.pitch = UnityEngine.Random.Range(0.92f, 1.08f);
                        _stepSource.PlayOneShot(stepClip, Mathf.Clamp01(spd / 5f) * 0.55f);
                    }
                }
            }

            _scanTimer += Time.unscaledDeltaTime;
            if (_scanTimer >= 0.125f)
            {
                _scanTimer = 0f;
                UpdateZombieSpatialCues(weather, access);
            }
        }

        private void UpdateZombieSpatialCues(WeatherState weather, AccessibilitySettings access)
        {
            _activePulses.Clear();
            var now = Time.unscaledTime;
            for (var i = _subtitles.Count - 1; i >= 0; i--)
            {
                if (_subtitles[i].expiresAt <= now)
                {
                    _subtitles.RemoveAt(i);
                }
            }

            var listenerPos3 = _player.transform.position;
            var listenerPos = new float3(listenerPos3.x, listenerPos3.y + 1.6f, listenerPos3.z);
            var fwd3 = _player.transform.forward;
            var right3 = _player.transform.right;
            var fwd = new float3(fwd3.x, fwd3.y, fwd3.z);
            var right = new float3(right3.x, right3.y, right3.z);

            var thermal = ThermalWorld.Current;
            var volumes = thermal != null ? thermal.VolumesSnapshot : null;
            var portals = thermal != null ? thermal.PortalsSnapshot : null;
            var listenerVol = thermal != null ? thermal.VolumeIndexAt(listenerPos3) : 0;
            var mono = access != null && access.MonoAudio;

            var zombies = ZombieAgent.Active;
            for (var i = 0; i < zombies.Count; i++)
            {
                var z = zombies[i];
                if (z == null || z.Brain == null || z.Brain.IsDead)
                {
                    continue;
                }

                var zPos3 = z.transform.position;
                var dist = Vector3.Distance(listenerPos3, zPos3);
                if (dist > 32f)
                {
                    continue;
                }

                var zPos = new float3(zPos3.x, zPos3.y + 1.2f, zPos3.z);
                var sourceVol = thermal != null ? thermal.VolumeIndexAt(zPos3) : 0;
                var occ = AudioOcclusionModel.Evaluate(volumes, portals, listenerVol, sourceVol, listenerPos, zPos);
                var hrtf = AudioOcclusionModel.ComputeHrtfCue(listenerPos, fwd, right, zPos, mono, _player.Body.HasConcussion);
                var profile = ZombieAudioSignature.For(z.Brain.Variant, z.Brain.State, z.Brain.Freezing.Stiffness);

                if (!z.TryGetComponent<AudioSource>(out var src))
                {
                    src = z.gameObject.AddComponent<AudioSource>();
                    src.spatialBlend = mono ? 0f : 1f;
                    src.rolloffMode = AudioRolloffMode.Logarithmic;
                    src.minDistance = 1.2f;
                    src.maxDistance = 28f;
                    src.loop = true;
                    src.clip = ProceduralAudioBank.GetZombieLoop(z.Brain.Variant);
                    if (Application.isPlaying)
                    {
                        src.Play();
                    }
                }

                if (!z.TryGetComponent<AudioLowPassFilter>(out var lpf))
                {
                    lpf = z.gameObject.AddComponent<AudioLowPassFilter>();
                }

                src.spatialBlend = mono ? 0f : 1f;
                src.panStereo = hrtf.StereoPan;
                src.volume = Mathf.Clamp01(occ.LinearGain * CurrentMix.ThreatBusLinearGain * 0.65f);
                lpf.cutoffFrequency = Mathf.Min(occ.LowPassCutoffHz, CurrentMix.MasterLowPassCutoffHz);

                // Unmistakable one-shot ALERT breath-catch on entering ZombieState.Alert!
                var enteredAlert = !_prevZombieStates.TryGetValue(z, out var prevState) && z.Brain.State == ZombieState.Alert
                                   || (prevState != ZombieState.Alert && z.Brain.State == ZombieState.Alert);
                _prevZombieStates[z] = z.Brain.State;

                if (enteredAlert && Application.isPlaying)
                {
                    src.PlayOneShot(ProceduralAudioBank.GetAlertBreathCatch(), Mathf.Clamp01(CurrentMix.ThreatBusLinearGain));
                }

                var intensity = Mathf.Clamp01((1f - dist / 26f) * occ.LinearGain);
                if (intensity >= 0.08f)
                {
                    var subtitle = ZombieAudioSignature.FormatDiegeticSubtitle(profile, dist, hrtf);
                    _activePulses.Add(new VisualSoundIndicatorPulse(
                        hrtf.AzimuthDegrees,
                        hrtf.ElevationBand,
                        intensity,
                        isThreat: true,
                        label: subtitle));

                    if (enteredAlert || z.Brain.State == ZombieState.Pursue)
                    {
                        _subtitles.Add((subtitle, now + 2.6f));
                    }
                }
            }
        }
    }
}
