using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Shakes the karts around a falling model when it hits its target. Put it on the Target Vfx prefab of a
    /// <see cref="TargetEffectPowerup"/>.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Impact Quake")]
    public class ImpactQuake : MonoBehaviour
    {
        [Tooltip("Distance in metres from the impact within which karts shake.")]
        [SerializeField] float radius = 30f;
        [Tooltip("Seconds the shaking lasts.")]
        [SerializeField] float duration = 1.6f;
        [Tooltip("Height in metres of the first hop of a kart right at the impact.")]
        [SerializeField] float amplitude = 0.35f;
        [Tooltip("Number of hops per second.")]
        [SerializeField] float frequency = 7f;
        [Tooltip("Speed in m/s at which the shaking spreads outwards. With 0 all karts shake at once.")]
        [SerializeField] float waveSpeed = 60f;
        [Tooltip("Share of the hop height lost by the end of the shaking.")]
        [SerializeField, Range(0f, 1f)] float decay = 0.5f;
        [Tooltip("How the hop height changes with distance. The curve runs from the impact at 0 to the Radius at 1. " +
                 "An empty curve fades to 30 % at the Radius.")]
        [SerializeField] AnimationCurve falloff = AnimationCurve.Linear(0f, 1f, 1f, 0f);
        [Tooltip("Distance in metres within which a kart counts as being under the model. It stays still and only its camera " +
                 "shakes. With 0 every kart hops.")]
        [SerializeField] float pinnedRadius;

        bool struck;

        /// <summary>Shakes the karts around this object. Only the first call does anything.</summary>
        public void Impact()
        {
            if (struck) return;
            struck = true;
            KartQuake.Shake(transform.position, radius, duration, amplitude, frequency, waveSpeed, decay, falloff, pinnedRadius);
        }

        /// <summary>Sets off the quake on an object or one of its children, if there is one.</summary>
        public static void Strike(GameObject visual)
        {
            if (visual == null) return;
            var quake = visual.GetComponentInChildren<ImpactQuake>();
            if (quake != null) quake.Impact();
        }
    }
}
