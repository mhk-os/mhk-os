using UnityEngine;

namespace MHK.Core
{
    /// <summary>Smoothing that works the same at every frame rate.</summary>
    public static class Smoothing
    {
        /// <summary>Lerp factor for one step of <paramref name="dt"/> seconds.</summary>
        public static float Factor(float rate, float dt) => 1f - Mathf.Exp(-rate * dt);
    }
}
