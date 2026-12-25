using UnityEngine;

namespace MHK.Race
{
    /// <summary>Height map of the roofs, tunnels and bridges over a track, baked in the editor. Rain only wets ground that nothing covers.</summary>
    [CreateAssetMenu(menuName = "MHK/Track Cover Map", fileName = "TrackCoverMap")]
    public class TrackCoverMap : ScriptableObject
    {
        [Tooltip("World X and Z of the map's corner with the lowest coordinates.")]
        public Vector2 min;
        [Tooltip("Size of the map in metres along the world X and Z axes.")]
        public Vector2 size = Vector2.one;
        [Tooltip("World height in metres that the darkest value of the map stands for.")]
        public float minY;
        [Tooltip("Height difference in metres between the darkest and the brightest value.")]
        public float range = 1f;
        [Tooltip("Texture with the heights. It must be readable and in R16 format. Black means nothing covers that spot.")]
        public Texture2D heights;

        ushort[] data;
        int width, height;

        public bool IsValid => heights != null && size.x > 0f && size.y > 0f;

        public void Assign(Vector2 corner, Vector2 extent, float lowest, float heightRange, Texture2D map)
        {
            min = corner;
            size = extent;
            minY = lowest;
            range = heightRange;
            heights = map;
            data = null;
        }

        /// <summary>Reads the heights once. Returns false when the texture is unreadable, and then nothing counts as covered.</summary>
        public bool Prepare()
        {
            if (data != null) return true;
            if (!IsValid || !heights.isReadable || heights.format != TextureFormat.R16) return false;
            width = heights.width;
            height = heights.height;
            data = heights.GetPixelData<ushort>(0).ToArray();
            return true;
        }

        /// <summary>Whether something lies more than <paramref name="bias"/> metres above a point. It is false outside the map.</summary>
        public bool Covered(Vector3 position, float bias)
        {
            if (!Prepare()) return false;
            var u = (position.x - min.x) / size.x;
            var v = (position.z - min.y) / size.y;
            if (u < 0f || v < 0f || u >= 1f || v >= 1f) return false;
            var x = Mathf.Min(width - 1, (int)(u * width));
            var y = Mathf.Min(height - 1, (int)(v * height));
            var value = data[y * width + x];
            return value != 0 && minY + value * (range / ushort.MaxValue) > position.y + bias;
        }

        void OnDisable() => data = null;
    }
}
