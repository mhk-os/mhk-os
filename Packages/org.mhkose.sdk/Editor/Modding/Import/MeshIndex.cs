using UnityEngine.Rendering;

namespace MHK.Editor.Modding.Import
{
    public static class MeshIndex
    {
        public const int UInt16MaxVertices = 65535;

        /// <summary>32-bit indices are only used when the mesh has too many vertices for 16-bit ones.</summary>
        public static IndexFormat FormatFor(int vertexCount) => vertexCount > UInt16MaxVertices ? IndexFormat.UInt32 : IndexFormat.UInt16;
    }
}
