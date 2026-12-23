using Coldfall.World;
using UnityEngine;

namespace Coldfall.Presentation
{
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
