using Coldfall.Sim;
using Unity.Mathematics;
using UnityEngine;

namespace Coldfall.World
{
    /// <summary>
    /// Scene representation of the Hallow Dam auxiliary diesel generator puzzle
    /// (docs/05-world-and-map.md, 5.5 and M4 exit criterion 8).
    /// </summary>
    public sealed class DamGeneratorComponent : MonoBehaviour
    {
        public static DamGeneratorComponent Current { get; private set; }

        [SerializeField] private ThermalVolumeComponent damControlRoom;
        [SerializeField] private Light[] poweredLights = System.Array.Empty<Light>();

        public DamGeneratorSim Simulation { get; private set; }

        public void Configure(ThermalVolumeComponent controlRoom, Light[] lights = null)
        {
            damControlRoom = controlRoom;
            if (lights != null)
            {
                poweredLights = lights;
            }
        }

        private void Awake()
        {
            var p = transform.position;
            Simulation = new DamGeneratorSim(new float3(p.x, p.y, p.z));
            Current = this;
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
            }
        }

        public void SyncRoomPower(WorldDecayCalendar calendar)
        {
            if (Simulation == null)
            {
                return;
            }

            var hasPower = Simulation.DoesDamControlBuildingHavePower(calendar);
            if (damControlRoom != null)
            {
                damControlRoom.HeatInput = hasPower
                    ? HeatSourceTable.For(HeatSourceKind.ElectricHeater).RoomPower
                    : 0f;
            }

            if (poweredLights != null)
            {
                for (var i = 0; i < poweredLights.Length; i++)
                {
                    if (poweredLights[i] != null)
                    {
                        poweredLights[i].enabled = hasPower;
                    }
                }
            }
        }
    }
}
