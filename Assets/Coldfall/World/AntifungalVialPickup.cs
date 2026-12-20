using Coldfall.Sim;
using UnityEngine;

namespace Coldfall.World
{
    /// <summary>
    /// One of the four fixed antifungal vials placed in Hallow Valley (docs/03-survival-systems.md,
    /// 3.6 and docs/09, 9.6).
    /// <para>
    /// Checks local room or outdoor temperature on every world tick via <see cref="ThermalWorld"/>:
    /// if the building housing it falls below -5 degC, the vial freezes and is permanently ruined
    /// before the player ever picks it up or after they cache it carelessly.
    /// </para>
    /// </summary>
    public sealed class AntifungalVialPickup : MonoBehaviour
    {
        [SerializeField] private AntifungalDoseLocation originLocation;

        private SimClock _clock;

        /// <summary>Underlying simulation dose vial.</summary>
        public AntifungalDose Dose { get; private set; }

        /// <summary>Fixed valley site this vial belongs to.</summary>
        public AntifungalDoseLocation OriginLocation => originLocation;

        /// <summary>Configures the pickup's authored valley origin.</summary>
        public void Configure(AntifungalDoseLocation location)
        {
            originLocation = location;
            Dose = new AntifungalDose(originLocation);
        }

        private void Awake()
        {
            Dose ??= new AntifungalDose(originLocation);
        }

        private void OnEnable()
        {
            Subscribe(SimClockHost.Current);
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Update()
        {
            if (_clock == null)
            {
                Subscribe(SimClockHost.Current);
            }
        }

        /// <summary>
        /// Takes and injects or collects the vial if it is still usable.
        /// </summary>
        public AntifungalDose Take()
        {
            if (Dose == null || Dose.IsConsumed)
            {
                return null;
            }

            gameObject.SetActive(false);
            return Dose;
        }

        private void Subscribe(SimClock clock)
        {
            if (clock == null || _clock != null)
            {
                return;
            }

            _clock = clock;
            _clock.WorldTick += OnWorldTick;
        }

        private void Unsubscribe()
        {
            if (_clock == null)
            {
                return;
            }

            _clock.WorldTick -= OnWorldTick;
            _clock = null;
        }

        private void OnWorldTick(double _)
        {
            if (Dose == null || Dose.IsConsumed)
            {
                return;
            }

            var thermal = ThermalWorld.Current;
            var ambient = thermal != null
                ? thermal.CelsiusAt(transform.position)
                : WeatherHost.Current?.AmbientCelsius ?? 8f;

            Dose.StepStorage(ambient);
        }
    }
}
