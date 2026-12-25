using MHK.Lighting;
using UnityEditor;

namespace MHK.Editor.Lighting
{
    /// <summary>
    /// Updates the ambient light of baked surfaces while the editor is not in play mode. The game does it during play.
    /// </summary>
    [InitializeOnLoad]
    static class AmbientCubeEditorUpdate
    {
        static AmbientCubeEditorUpdate() => EditorApplication.update += () =>
        {
            if (!EditorApplication.isPlaying) AmbientCube.Update();
        };
    }
}
