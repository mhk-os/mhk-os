using UnityEngine;

namespace MHK.Lighting
{
    /// <summary>Makes a light flicker like a torch or a candle.</summary>
    [RequireComponent(typeof(Light))]
    [AddComponentMenu("MHK/Track/Light Flicker")]
    public class LightFlicker : MonoBehaviour
    {
        [Tooltip("How much the brightness changes. At 0.2 it varies by 20 percent up and down.")]
        [Range(0f, 1f)] [SerializeField] float amount = 0.2f;
        [Tooltip("How fast the light flickers, in changes per second.")]
        [SerializeField] float speed = 6f;

        const float SeedRange = 100f;

        Light lamp;
        float baseIntensity;
        float seed;

        void Awake()
        {
            lamp = GetComponent<Light>();
            baseIntensity = lamp.intensity;
            seed = Random.value * SeedRange;
        }

        void Update()
        {
            var noise = Mathf.PerlinNoise(seed, Time.time * speed);
            lamp.intensity = baseIntensity * (1f - amount + 2f * amount * noise);
        }
    }
}
