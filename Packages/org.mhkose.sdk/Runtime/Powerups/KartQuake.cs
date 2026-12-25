using MHK.Karts;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Makes the model of a kart hop. The kart itself does not move.</summary>
    public class KartQuake : MonoBehaviour
    {
        const float EdgeAmplitudeLoss = 0.7f;

        float duration, amplitude, frequency, startTime, decay;
        bool pinned;
        Vector3 applied;

        /// <summary>
        /// Shakes the karts within <paramref name="radius"/>. Karts closer than <paramref name="innerRadius"/> stay still and
        /// only their camera shakes. With a wave speed of 0 all karts shake at once.
        /// </summary>
        public static void Shake(Vector3 center, float radius, float duration, float amplitude, float frequency,
            float waveSpeed = 0f, float decay = 0.5f, AnimationCurve falloff = null, float innerRadius = 0f)
        {
            if (radius <= 0f || duration <= 0f || amplitude <= 0f) return;
            foreach (var k in Kart.All)
            {
                if (k == null || k.Visual == null) continue;
                var dist = Vector3.Distance(k.transform.position, center);
                if (dist > radius) continue;
                var pinned = dist < innerRadius;
                var height = amplitude * Falloff(falloff, pinned ? 0f : dist / radius);
                if (height <= 0f) continue;
                var go = k.Visual.gameObject;
                if (!go.TryGetComponent<KartQuake>(out var q)) q = go.AddComponent<KartQuake>();
                q.Begin(duration, height, frequency, waveSpeed > 0f && !pinned ? dist / waveSpeed : 0f, decay, pinned);
            }
        }

        static float Falloff(AnimationCurve falloff, float x) =>
            falloff != null && falloff.length > 0 ? Mathf.Max(0f, falloff.Evaluate(x)) : 1f - EdgeAmplitudeLoss * x;

        /// <summary>World space offset for the camera that follows the kart. Zero when the kart is not shaking.</summary>
        public static Vector3 CameraOffset(Kart kart)
        {
            if (kart == null || kart.Visual == null || !kart.Visual.TryGetComponent<KartQuake>(out var q) || !q.enabled) return Vector3.zero;
            return q.transform.parent != null ? q.transform.parent.TransformVector(q.Offset(Time.time)) : q.Offset(Time.time);
        }

        void Begin(float seconds, float height, float hz, float startDelay, float fade, bool keepVisual)
        {
            var remaining = enabled && duration > 0f ? amplitude * Mathf.Clamp01(1f - decay * (Time.time - startTime) / duration) : 0f;
            if (remaining > height) return;
            duration = seconds;
            amplitude = height;
            frequency = hz;
            decay = Mathf.Clamp01(fade);
            pinned = keepVisual;
            startTime = Time.time + Mathf.Max(0f, startDelay);
            enabled = true;
        }

        Vector3 Offset(float time)
        {
            var t = time - startTime;
            if (t < 0f || t >= duration) return Vector3.zero;
            var envelope = 1f - decay * t / duration;
            return new Vector3(0f, amplitude * envelope * Mathf.Abs(Mathf.Sin(t * frequency * Mathf.PI)), 0f);
        }

        void LateUpdate()
        {
            var offset = pinned ? Vector3.zero : Offset(Time.time);
            transform.localPosition += offset - applied;
            applied = offset;
            if (Time.time - startTime >= duration) enabled = false;
        }

        void OnDisable()
        {
            transform.localPosition -= applied;
            applied = Vector3.zero;
        }
    }
}
