using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>How an overlay changes a value of the track scene.</summary>
    public enum OverrideMode
    {
        [Tooltip("Leave the value as it is.")]
        Keep,
        [Tooltip("Replace the value.")]
        Set,
        [Tooltip("Multiply the value. Colours are multiplied per channel.")]
        Multiply,
    }

    /// <summary>A colour change of an overlay. The alpha value stays as it was.</summary>
    [Serializable]
    public struct ColorOverride
    {
        [Tooltip("Whether to keep, replace or multiply the colour.")]
        public OverrideMode mode;
        [Tooltip("Colour to set or multiply by.")]
        public Color value;

        public ColorOverride(OverrideMode mode, Color value)
        {
            this.mode = mode;
            this.value = value;
        }

        public Color Apply(Color color) => mode switch
        {
            OverrideMode.Set => new Color(value.r, value.g, value.b, color.a),
            OverrideMode.Multiply => new Color(color.r * value.r, color.g * value.g, color.b * value.b, color.a),
            _ => color,
        };
    }

    /// <summary>A number change of an overlay.</summary>
    [Serializable]
    public struct FloatOverride
    {
        [Tooltip("Whether to keep, replace or multiply the number.")]
        public OverrideMode mode;
        [Tooltip("Number to set or multiply by.")]
        public float value;

        public FloatOverride(OverrideMode mode, float value)
        {
            this.mode = mode;
            this.value = value;
        }

        public float Apply(float x) => mode switch
        {
            OverrideMode.Set => value,
            OverrideMode.Multiply => x * value,
            _ => x,
        };
    }

    /// <summary>Changes or hides one sky material of the track scene. A material with the same name counts as the same one.</summary>
    [Serializable]
    public class SkyTexture
    {
        [Tooltip("Sky material of the track scene to change.")]
        public Material material;
        [Tooltip("New texture. Leave empty to keep the material's own.")]
        public Texture2D texture;
        [Tooltip("Multiplies the material's colour.")]
        public Color tint = Color.white;
        [Tooltip("Hides the sky parts that use this material.")]
        public bool hide;
        [Tooltip("ID of a track option that must be selected too. Such an entry wins over one without. Leave empty to use it always.")]
        public string requiresOption = "";
    }

    /// <summary>
    /// Root object of an overlay scene, which is loaded on top of a track scene while its option is selected. Its settings
    /// change the light, fog and sky of the track scene.
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("MHK/Track/Track Overlay")]
    public class TrackOverlay : MonoBehaviour
    {
        public const string RootName = "Overlay";

        [Header("Sun")]
        [Tooltip("Colour of the sun.")]
        public ColorOverride sunColor;
        [Tooltip("Brightness of the sun.")]
        public FloatOverride sunIntensity;

        [Header("Fill lights")]
        [Tooltip("Colour of the fill lights.")]
        public ColorOverride fillColor;
        [Tooltip("Brightness of the fill lights.")]
        public FloatOverride fillIntensity;

        [Header("Ambient light")]
        [Tooltip("Colour of the ambient light.")]
        public ColorOverride ambient;

        [Header("Fog")]
        [Tooltip("Adds fog to a track scene that has none. Tracks with fog keep their own.")]
        public bool enableFog;
        [Tooltip("Distance in metres where the added fog begins.")]
        [Min(0f)] public float fogStart = 30f;
        [Tooltip("Distance in metres where the added fog hides everything.")]
        [Min(0f)] public float fogEnd = 400f;
        [Tooltip("Colour of the fog.")]
        public ColorOverride fogColor;
        [Tooltip("Factor for how far one can see through the fog. Values below 1 make it thicker.")]
        public FloatOverride fogDistance;

        [Header("Camera background")]
        [Tooltip("Background colour of the race camera.")]
        public ColorOverride background;

        [Header("Baked light")]
        [Tooltip("Brightness of the light baked into the track.")]
        public FloatOverride bakedIndirect;

        [Header("Sky")]
        [Tooltip("Sky materials to change or hide.")]
        public List<SkyTexture> skyTextures = new();

        [Header("Turned textures")]
        [Tooltip("Materials of the track scene whose texture is turned by 180 degrees. Use it for speed pad arrows on a reversed track.")]
        public List<Material> flipTextures = new();

        [Header("Weather")]
        [Tooltip("Map of the roofs and tunnels that keep the ground dry in rain. If empty, rain falls everywhere.")]
        public TrackCoverMap cover;
    }
}
