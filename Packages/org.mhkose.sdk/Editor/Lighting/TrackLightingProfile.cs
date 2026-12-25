using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Lighting
{
    /// <summary>
    /// Lighting setup for one or more track scenes, with their ambient light, sun, lamps and glowing surfaces. It is
    /// applied every time a listed scene is prepared or baked.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Track Lighting Profile", fileName = "TrackLightingProfile")]
    public class TrackLightingProfile : ScriptableObject
    {
        [Tooltip("One entry for each track scene.")]
        public List<Track> tracks = new();

        /// <summary>Null when the profile does not list the scene.</summary>
        public Track Find(string scenePath)
        {
            foreach (var t in tracks)
                if (t.scene != null && AssetDatabase.GetAssetPath(t.scene) == scenePath)
                    return t;
            return null;
        }

        [Serializable]
        public class Track
        {
            [Tooltip("Track scene this entry applies to.")]
            public SceneAsset scene;

            [Header("Baked indirect light")]
            [Tooltip("Bakes the light of the sky and of lamps into the lightmaps, so roofed areas become dark. Turning it off removes the Baked Indirect Lighting component from the scene.")]
            public bool bakedIndirect = true;
            [Tooltip("Brightness of the baked light. You can change it without baking again.")]
            [Min(0f)] public float indirectIntensity = 1f;
            [Tooltip("Light level from 0 to 1 in places that no other light reaches.")]
            [Range(0f, 0.5f)] public float minimum = 0.1f;
            [Tooltip("Darkness of sun shadows. 1 keeps the sun out of roofed areas completely.")]
            [Range(0f, 1f)] public float sunShadowStrength = 1f;
            [Tooltip("Largest width and height of the colour lightmaps in texels.")]
            [Min(0)] public int lightmapMaxSize = 512;

            [Header("Environment")]
            [Tooltip("Replaces the scene's ambient light with Ambient Color. With baked indirect light, this is the colour of the sky light.")]
            public bool overrideAmbient;
            [Tooltip("Ambient colour used when Override Ambient is on.")]
            public Color ambientColor = new(0.3f, 0.3f, 0.3f);
            [Tooltip("Turns the sun to Sun Rotation.")]
            public bool overrideSunRotation;
            [Tooltip("Rotation of the sun in degrees when Override Sun Rotation is on.")]
            public Vector3 sunRotation;
            [Tooltip("Brightness of the sun. A negative value keeps the scene's own.")]
            public float sunIntensity = -1f;
            [Tooltip("Brightness of the other directional lights, which brighten the shaded sides. A negative value keeps the scene's own.")]
            public float fillIntensity = -1f;
            [Tooltip("Names of static objects that are not baked and cast no shadows, such as a skyline behind windows. It uses the same patterns as Object Pattern. Empty means none.")]
            public string unbakedObjects = "";

            [Header("Light sources")]
            [Tooltip("Surfaces that give off light, such as lamps and lit windows.")]
            public List<Emitter> emitters = new();
        }

        /// <summary>Kind of light placed at each glowing surface.</summary>
        public enum LightShape
        {
            /// <summary>No light. The surface can still glow.</summary>
            None,
            Point,
            Spot,
            /// <summary>A rectangle the size of the surface that gives off light.</summary>
            Area,
        }

        /// <summary>Direction the lights face and are moved in.</summary>
        public enum LightFacing
        {
            /// <summary>Away from the glowing surface. Closed shapes such as tubes shine straight down.</summary>
            SurfaceNormal,
            Down,
            Up,
        }

        /// <summary>
        /// A group of lamps, windows or other surfaces that give off light. Glow applies to a material everywhere on
        /// the track, while lights are only placed at the matching objects.
        /// </summary>
        [Serializable]
        public class Emitter
        {
            [Tooltip("Name of the lights that are created.")]
            public string label = "Lamp";
            [Tooltip("Object names to match, including the names of parent objects. * stands for any text, ? for one character and | separates several patterns. Empty matches every object.")]
            public string objectPattern = "";
            [Tooltip("Material names to match, with the same patterns as Object Pattern. Empty matches every material of the matching objects.")]
            public string materialPattern = "";

            [Header("Glow")]
            [Tooltip("Makes the matching materials glow, so they look bright and light up their surroundings in the bake.")]
            public bool glow = true;
            [Tooltip("Glow colour, which is added to the colour of the surface.")]
            [ColorUsage(false, true)] public Color glowColor = Color.white;
            [Tooltip("How much light the glow gives off in the bake. Large surfaces such as windows need less than small lamps.")]
            [Min(0f)] public float glowBake = 4f;
            [Tooltip("Texture whose white parts glow. Lights are only placed at those parts too. Empty makes the whole surface glow.")]
            public Texture2D glowMap;

            [Header("Baked lights")]
            [Tooltip("Kind of light placed at each glowing surface. Lights are only placed in scenes with Baked Indirect on.")]
            public LightShape lights = LightShape.None;
            [Tooltip("Colour of the lights.")]
            public Color lightColor = Color.white;
            [Tooltip("Brightness of the lights. It falls off with distance.")]
            [Min(0f)] public float lightIntensity = 2f;
            [Tooltip("Reach of the lights in metres.")]
            [Min(0.1f)] public float lightRange = 10f;
            [Tooltip("Cone angle of spot lights in degrees.")]
            [Range(1f, 179f)] public float spotAngle = 120f;
            [Tooltip("Direction the lights face and are moved in by Offset.")]
            public LightFacing facing = LightFacing.SurfaceNormal;
            [Tooltip("Distance in metres between a light and the glowing surface, so the light is outside the lamp itself.")]
            [Min(0f)] public float offset = 0.3f;
            [Tooltip("Surfaces whose centres are closer than this many metres share one light.")]
            [Min(0f)] public float mergeDistance = 1f;
            [Tooltip("Surfaces with less glowing area than this in square metres get no light.")]
            [Min(0f)] public float minArea;
            [Tooltip("Size of point and spot lights in metres. A larger value makes their shadows softer.")]
            [Min(0f)] public float shadowRadius = 0.1f;
        }
    }
}
