using MHK.Core;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>
    /// Shakes the engine part of a kart model and sizes it for the engine class. The game adds it to the engine set
    /// in Kart Model.
    /// </summary>
    [AddComponentMenu("")]
    public class KartEngine : MonoBehaviour
    {
        const float IdleHz = 11f, RevHz = 23f;
        const float Lift = 0.005f, Sway = 0.0025f, Rock = 1.4f;
        const float RevBoost = 0.8f;
        const float MinScale = 0.05f;

        Vector3 restPosition;
        Quaternion restRotation;
        float size = 1f, phase, seed;
        bool sparks;

        /// <summary>From 0 at idle to 1 at full revs.</summary>
        public float Revs { get; set; }

        /// <summary>Returns null when the model has no engine part.</summary>
        public static KartEngine Attach(KartModel model, DifficultySettings engineClass)
        {
            if (model == null || model.engine == null) return null;
            var part = model.engine;
            var engine = part.gameObject.AddComponent<KartEngine>();
            engine.size = Mathf.Max(MinScale, engineClass != null ? engineClass.engineModelScale : 1f);
            engine.sparks = engineClass != null && engineClass.engineSparks;
            engine.restPosition = part.localPosition + (engine.size > 1f ? GrowthShift(model, part, engine.size) : Vector3.zero);
            engine.restRotation = part.localRotation;
            engine.seed = Random.value * 100f;
            part.localScale *= engine.size;
            part.localPosition = engine.restPosition;
            return engine;
        }

        /// <summary>Moves a bigger engine back, so it does not grow into the driver.</summary>
        static Vector3 GrowthShift(KartModel model, Transform part, float size)
        {
            if (model.seat == null || !part.TryGetComponent<MeshFilter>(out var filter) || filter.sharedMesh == null) return Vector3.zero;
            var forward = model.transform.forward;
            var ahead = Vector3.Dot(model.seat.position - part.position, forward);
            if (Mathf.Approximately(ahead, 0f)) return Vector3.zero;
            var towardSeat = part.InverseTransformDirection(forward * Mathf.Sign(ahead));
            var b = filter.sharedMesh.bounds;
            var reach = Vector3.Dot(b.center, towardSeat) + Mathf.Abs(b.extents.x * towardSeat.x) + Mathf.Abs(b.extents.y * towardSeat.y)
                        + Mathf.Abs(b.extents.z * towardSeat.z);
            if (reach <= 0f) return Vector3.zero;
            return part.localRotation * Vector3.Scale(part.localScale, -towardSeat * ((size - 1f) * reach));
        }

        /// <summary>
        /// The sparks have to be added after the kart visual has collected its renderers, or the see-through effect
        /// would pick them up.
        /// </summary>
        void Start()
        {
            if (sparks) gameObject.AddComponent<KartEngineSparks>().Setup(this, GetComponentInParent<IKartView>());
        }

        void LateUpdate()
        {
            var revs = Mathf.Clamp01(Revs);
            phase += Time.deltaTime * 2f * Mathf.PI * Mathf.Lerp(IdleHz, RevHz, revs);
            phase %= 2f * Mathf.PI * 1000f;
            var strength = size * (1f + RevBoost * revs);
            var lift = Mathf.Sin(phase) + 0.5f * Mathf.Sin(phase * 1.71f + seed);
            var sway = Mathf.Sin(phase * 1.37f + seed * 2f);
            var rock = Mathf.Sin(phase * 0.83f + seed * 3f);
            transform.localPosition = restPosition + strength * new Vector3(Sway * sway, Lift * lift, 0f);
            transform.localRotation = restRotation * Quaternion.Euler(Rock * strength * rock * 0.5f, 0f, Rock * strength * rock);
        }
    }
}
