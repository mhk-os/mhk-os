using MHK.Karts;
using UnityEngine;

namespace MHK.Effects
{
    /// <summary>Rings of stars that circle the head of a dazed driver.</summary>
    [AddComponentMenu("MHK/Effects/Dizzy Stars")]
    public class DizzyStars : MonoBehaviour
    {
        [SerializeField, Tooltip("Rings of stars. Each one spins around its own up axis.")]
        Transform[] rings = System.Array.Empty<Transform>();
        [SerializeField, Tooltip("Spin of each ring in degrees per second, in the same order as Rings. Negative values turn the other way.")]
        float[] spins = { 320f, -260f };
        [SerializeField, Tooltip("Height in metres of the stars above the top of the driver's head. Negative values lower them.")]
        float lift = -0.05f;
        [SerializeField, Tooltip("Height in metres above the kart when it has no visible driver.")]
        float fallbackHeight = 1.1f;
        [SerializeField, Tooltip("Seconds the stars take to grow in and to shrink away.")]
        float growSeconds = 0.25f;
        [SerializeField, Tooltip("How far the stars tilt from side to side, in degrees.")]
        float sway = 10f;
        [SerializeField, Tooltip("Number of sways per second.")]
        float swayRate = 1.1f;

        KartVisual visual;
        Vector3 fullScale;
        float shown, phase;
        bool on;

        /// <summary>Starts the stars, or lets them shrink away and then disables the object.</summary>
        public void Show(bool show)
        {
            on = show;
            if (show) gameObject.SetActive(true);
        }

        void Awake()
        {
            visual = GetComponentInParent<KartVisual>();
            fullScale = transform.localScale;
            transform.localScale = Vector3.zero;
            phase = Random.value * 10f;
        }

        void LateUpdate()
        {
            var dt = Time.deltaTime;
            shown = Mathf.MoveTowards(shown, on ? 1f : 0f, growSeconds > 0f ? dt / growSeconds : 1f);
            if (shown <= 0f && !on)
            {
                gameObject.SetActive(false);
                return;
            }
            phase += dt;
            transform.localScale = fullScale * Mathf.SmoothStep(0f, 1f, shown);
            var top = visual != null && visual.TryGetDriverTop(out var head) ? head + Vector3.up * lift : Vector3.up * fallbackHeight;
            var tilt = sway * Mathf.Sin(phase * swayRate * 2f * Mathf.PI);
            transform.SetLocalPositionAndRotation(top, Quaternion.Euler(tilt * 0.6f, 0f, tilt));
            for (var i = 0; i < rings.Length && i < spins.Length; i++)
                if (rings[i] != null) rings[i].Rotate(0f, spins[i] * dt, 0f, Space.Self);
        }
    }
}
