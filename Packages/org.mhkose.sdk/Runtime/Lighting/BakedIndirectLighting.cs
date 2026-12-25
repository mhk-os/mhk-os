using MHK.Rendering;
using UnityEngine;

namespace MHK.Lighting
{
    /// <summary>
    /// Lights a track scene with baked indirect light. Add one to the scene and bake it from the MHK Lighting menu.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [AddComponentMenu("MHK/Track/Baked Indirect Lighting")]
    public class BakedIndirectLighting : MonoBehaviour
    {
        [Tooltip("Multiplies the baked indirect light. You don't need to bake again after changing it.")]
        [Min(0f)] public float intensity = 1f;
        [Tooltip("Brightness of places that no baked light reaches. 0 is black. You don't need to bake again after changing it.")]
        [Range(0f, 0.5f)] public float minimum;

        [Header("Bake")]
        [Tooltip("How dark the shadows of the sun are in this scene. 1 keeps sunlight out of buildings completely.")]
        [Range(0f, 1f)] public float sunShadowStrength = 1f;
        [Tooltip("Largest width and height of the baked lightmaps, in pixels. 0 keeps their full size.")]
        [Min(0)] public int lightmapMaxSize = 512;

        void OnEnable() => Apply();

        void OnDisable() => Shader.SetGlobalVector(MHKLitIds.BakedIndirect, Vector4.zero);

        void OnValidate()
        {
            if (isActiveAndEnabled) Apply();
        }

        /// <summary>Sends the settings to the shaders. Call it after changing them from code.</summary>
        public void Apply() => Shader.SetGlobalVector(MHKLitIds.BakedIndirect, new Vector4(1f, intensity, minimum, 0f));
    }
}
