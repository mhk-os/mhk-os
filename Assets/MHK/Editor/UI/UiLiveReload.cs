using System.Linq;
using MHK.UI;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.UI
{
    /// <summary>Rebuilds all open screens in play mode when a UXML file changes. Unity applies USS changes itself.</summary>
    public class UiLiveReload : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!EditorApplication.isPlaying || !imported.Any(p => p.EndsWith(".uxml"))) return;
            foreach (var screen in Object.FindObjectsByType<UiScreen>(FindObjectsInactive.Exclude))
                if (screen.IsBound) screen.Rebuild();
        }
    }
}
