using Coldfall.Sim;
using Coldfall.World;
using UnityEngine;

namespace Coldfall.Presentation
{
    /// <summary>
    /// Diegetic barricade readout on a door or window: shows one physical timber plank across the
    /// opening per <see cref="PortalBarricade.PlankCount"/> (0 to 4), so the player reads how many
    /// boards are left by looking at the window rather than at a health bar (docs/08, 8.5).
    /// </summary>
    [RequireComponent(typeof(ThermalPortalComponent))]
    public sealed class PortalBarricadeView : MonoBehaviour
    {
        [SerializeField] private GameObject[] plankVisuals = new GameObject[PortalBarricade.MaxPlanks];

        private ThermalPortalComponent _portal;
        private int _lastShownCount = -1;

        /// <summary>Assigns the four pre-placed plank objects during scene/prefab setup.</summary>
        public void Configure(GameObject[] planks)
        {
            plankVisuals = planks;
        }

        private void Awake()
        {
            _portal = GetComponent<ThermalPortalComponent>();
            Refresh();
        }

        private void Update()
        {
            if (_portal == null)
            {
                return;
            }

            var count = _portal.State == PortalState.Boarded
                ? Mathf.Max(1, _portal.Barricade.PlankCount)
                : 0;

            if (count != _lastShownCount)
            {
                Refresh(count);
            }
        }

        private void Refresh(int count = -1)
        {
            if (_portal == null)
            {
                return;
            }

            if (count < 0)
            {
                count = _portal.State == PortalState.Boarded
                    ? Mathf.Max(1, _portal.Barricade.PlankCount)
                    : 0;
            }

            _lastShownCount = count;
            if (plankVisuals == null)
            {
                return;
            }

            for (var i = 0; i < plankVisuals.Length; i++)
            {
                if (plankVisuals[i] != null)
                {
                    plankVisuals[i].SetActive(i < count);
                }
            }
        }
    }
}
