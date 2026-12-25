using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Effects
{
    /// <summary>
    /// Freezes the driver's and kart's animations while a status effect lasts. Put it on the effect's attached effect
    /// prefab.
    /// </summary>
    [AddComponentMenu("MHK/Effects/Kart Animation Pause")]
    public class KartAnimationPause : MonoBehaviour
    {
        Kart kart;
        KartVisual visual;
        StatusEffectDefinition effect;
        bool paused;

        void Awake()
        {
            kart = GetComponentInParent<Kart>();
            if (kart == null) return;
            visual = kart.Visual;
            if (visual == null) return;
            visual.SetAnimationPaused(true);
            paused = true;
            kart.Effects.Ended += OnEnded;
        }

        /// <summary>The effect gets its visual only after it is instantiated, so this cannot be done in Awake.</summary>
        void Start()
        {
            if (kart == null) return;
            foreach (var e in kart.Effects.Active)
                if (e.Vfx == gameObject) effect = e.Definition;
        }

        void OnEnded(StatusEffectDefinition def)
        {
            if (effect == null || def == effect) Resume();
        }

        void OnDisable() => Resume();
        void OnDestroy() => Resume();

        void Resume()
        {
            if (!paused) return;
            paused = false;
            if (kart != null) kart.Effects.Ended -= OnEnded;
            if (visual != null) visual.SetAnimationPaused(false);
        }
    }
}
