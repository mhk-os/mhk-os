using UnityEngine;

namespace MHK.Effects
{
    /// <summary>Grows the object in and then makes it pulse in size.</summary>
    [AddComponentMenu("MHK/Effects/Pulse")]
    public class Pulse : MonoBehaviour
    {
        [Tooltip("Size the pulse swings around, as a multiple of the object's own scale.")]
        [SerializeField] float baseScale = 1.2f;
        [Tooltip("How far the size swings up and down from Base Scale.")]
        [SerializeField] float amplitude = 0.05f;
        [Tooltip("Speed of the pulse in radians per second. About 6.3 gives one pulse per second.")]
        [SerializeField] float frequency = 14f;
        [Tooltip("Seconds to grow from nothing to full size.")]
        [SerializeField] float growIn = 0.3f;
        [Tooltip("How much each local axis swings in size on its own, as a share of the size. 0 turns it off.")]
        [SerializeField] Vector3 axisWobble;
        [Tooltip("Swings per second of the wobble along each local axis.")]
        [SerializeField] Vector3 axisFrequency = Vector3.one;

        float t;
        Vector3 initial;

        void Awake() => initial = transform.localScale;

        void OnEnable() => t = 0f;

        void Update()
        {
            t += Time.deltaTime;
            var grow = growIn > 0f ? Mathf.Clamp01(t / growIn) : 1f;
            var pulse = (baseScale + amplitude * Mathf.Sin(frequency * t)) * grow;
            transform.localScale = Vector3.Scale(initial, Wobble()) * pulse;
        }

        Vector3 Wobble()
        {
            var w = 2f * Mathf.PI * t;
            return new Vector3(1f + axisWobble.x * Mathf.Sin(w * axisFrequency.x), 1f + axisWobble.y * Mathf.Sin(w * axisFrequency.y),
                1f + axisWobble.z * Mathf.Sin(w * axisFrequency.z));
        }
    }
}
