using UnityEngine;

namespace MHK.Core
{
    /// <summary>Helpers for bounds of models.</summary>
    public static class BoundsUtil
    {
        /// <summary>Corner 0 to 7. Bits 0, 1 and 2 of the number select the positive x, y and z side.</summary>
        public static Vector3 Corner(Bounds b, int i) =>
            b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));

        /// <summary>Gives the space of a renderer's local bounds. False for renderers that aren't meshes, such as particles.</summary>
        public static bool ModelSpace(Renderer r, out Matrix4x4 space)
        {
            switch (r)
            {
                case MeshRenderer:
                    space = r.localToWorldMatrix;
                    return true;
                case SkinnedMeshRenderer skinned:
                    space = skinned.rootBone != null ? skinned.rootBone.localToWorldMatrix : r.localToWorldMatrix;
                    return true;
                default:
                    space = default;
                    return false;
            }
        }
    }
}
