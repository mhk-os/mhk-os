using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Question mark above a remote kart whose character or kart is not installed here.</summary>
    [AddComponentMenu("")]
    public class UnknownContentMarker : MonoBehaviour
    {
        [SerializeField, Tooltip("Height in metres of the sign above the driver's head.")]
        float lift = 0.75f;
        [SerializeField, Tooltip("Height in metres of the sign above a kart without a visible driver.")]
        float fallbackHeight = 2f;
        [SerializeField, Tooltip("How far the sign bobs up and down, in metres.")]
        float bobAmplitude = 0.08f;
        [SerializeField, Tooltip("Seconds per bob.")]
        float bobPeriod = 1.6f;

        KartVisual visual;
        float phase;

        void Awake()
        {
            visual = GetComponentInParent<KartVisual>();
            phase = Random.value * bobPeriod;
        }

        void LateUpdate()
        {
            var top = visual != null && visual.TryGetDriverTop(out var head) ? head + Vector3.up * lift : Vector3.up * fallbackHeight;
            var bob = bobPeriod > 0f ? Mathf.Sin((Time.time + phase) * (2f * Mathf.PI / bobPeriod)) * bobAmplitude : 0f;
            transform.localPosition = top + Vector3.up * bob;
            var cam = Camera.main;
            if (cam == null) return;
            var away = transform.position - cam.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(away, Vector3.up);
        }
    }
}
