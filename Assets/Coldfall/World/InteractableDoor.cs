using Coldfall.Sim;
using UnityEngine;

namespace Coldfall.World
{
    /// <summary>
    /// Physical hinged door synced with a <see cref="ThermalPortalComponent"/>. Pressing <c>[E]</c>
    /// swings the door leaf smoothly open or closed, plays a wooden creak, updates thermal/audio
    /// portal state, and blocks player/zombie line-of-sight while shut.
    /// </summary>
    public sealed class InteractableDoor : MonoBehaviour
    {
        [SerializeField] private Transform hingePivot;
        [SerializeField] private ThermalPortalComponent linkedPortal;
        [SerializeField] private float openAngleDegrees = 95f;
        [SerializeField] private float swingSpeed = 240f;
        [SerializeField] private bool startsOpen;

        private bool _isOpen;
        private float _currentAngle;
        private AudioSource _audio;
        private AudioClip _creakOpen;
        private AudioClip _creakClose;

        public bool IsOpen => _isOpen;

        public void Configure(Transform pivot, ThermalPortalComponent portal, float angle = 95f, bool open = false)
        {
            hingePivot = pivot;
            linkedPortal = portal;
            openAngleDegrees = angle;
            startsOpen = open;
            _isOpen = open;
            _currentAngle = open ? openAngleDegrees : 0f;
            if (hingePivot != null)
            {
                hingePivot.localRotation = Quaternion.Euler(0f, _currentAngle, 0f);
            }
        }

        private void Awake()
        {
            _isOpen = startsOpen;
            _currentAngle = _isOpen ? openAngleDegrees : 0f;
            _audio = GetComponent<AudioSource>();
            if (_audio == null)
            {
                _audio = gameObject.AddComponent<AudioSource>();
                _audio.spatialBlend = 1f;
                _audio.maxDistance = 14f;
                _audio.playOnAwake = false;
            }

            _creakOpen = BuildCreakClip("DoorOpen", 180f, 340f);
            _creakClose = BuildCreakClip("DoorClose", 260f, 95f);
        }

        public void Toggle()
        {
            _isOpen = !_isOpen;
            if (linkedPortal != null && linkedPortal.State != PortalState.Boarded)
            {
                linkedPortal.State = _isOpen ? PortalState.Open : PortalState.Closed;
            }

            var clip = _isOpen ? _creakOpen : _creakClose;
            if (_audio != null && clip != null)
            {
                _audio.PlayOneShot(clip, 0.55f);
            }

            NoiseWorld.Current?.Emit(transform.position, _isOpen ? 4.5f : 5.5f, NoiseType.Impact);
        }

        private void Update()
        {
            if (hingePivot == null)
            {
                return;
            }

            var target = _isOpen ? openAngleDegrees : 0f;
            if (Mathf.Approximately(_currentAngle, target))
            {
                return;
            }

            _currentAngle = Mathf.MoveTowards(_currentAngle, target, swingSpeed * Time.deltaTime);
            hingePivot.localRotation = Quaternion.Euler(0f, _currentAngle, 0f);
        }

        private static AudioClip BuildCreakClip(string name, float startHz, float endHz)
        {
            const int sr = 22050;
            var count = (int)(sr * 0.24f);
            var data = new float[count];
            var phase = 0f;
            var rng = new System.Random(name.GetHashCode());
            for (var i = 0; i < count; i++)
            {
                var u = i / (float)count;
                var env = Mathf.Sin(u * Mathf.PI);
                var hz = Mathf.Lerp(startHz, endHz, u);
                phase += hz / sr * Mathf.PI * 2f;
                var tone = Mathf.Sin(phase) * 0.35f + Mathf.Sin(phase * 2.7f) * 0.12f;
                var rasp = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.10f;
                data[i] = Mathf.Clamp((tone + rasp) * env * 0.6f, -0.9f, 0.9f);
            }

            var clip = AudioClip.Create(name, count, 1, sr, stream: false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
