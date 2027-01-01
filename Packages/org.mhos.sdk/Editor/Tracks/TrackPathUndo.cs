using System;
using MHK.Race;
using UnityEditor;
using Object = UnityEngine.Object;

namespace MHK.Editor.Tracks
{
    /// <summary>Changes racing lines with undo support.</summary>
    internal static class TrackPathUndo
    {
        public static void Record<T>(T target, string label, Action<T> change) where T : Object
        {
            Undo.RecordObject(target, label);
            change(target);
            if (PrefabUtility.IsPartOfPrefabInstance(target)) PrefabUtility.RecordPrefabInstancePropertyModifications(target);
        }

        /// <summary>Also discards the calculated data of the line, so the track finds its racing lines again.</summary>
        public static void Edit(TrackPath path, string label, Action<TrackPath> change)
        {
            Record(path, label, change);
            Invalidate(path);
        }

        /// <summary>Discards the calculated data of the line. Call this after moving the line or its track.</summary>
        public static void Invalidate(TrackPath path)
        {
            path.Invalidate();
            var runtime = path.GetComponentInParent<TrackRuntime>(true);
            if (runtime != null) runtime.InvalidateLines();
        }
    }
}
