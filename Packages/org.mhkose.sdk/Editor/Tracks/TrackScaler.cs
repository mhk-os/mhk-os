using System.Collections.Generic;
using System.Linq;
using MHK.Effects;
using MHK.Powerups;
using MHK.Race;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Editor.Tracks
{
    /// <summary>
    /// Scales a whole track around the world origin while karts and item boxes keep their size. Racing lines are scaled
    /// by moving their nodes, because their transforms must stay unscaled. Bake the lighting again afterwards.
    /// </summary>
    public static class TrackScaler
    {
        const string UndoLabel = "Scale track";
        const float BoxGroundProbeUp = 1f;
        const float BoxGroundProbeDown = 20f;

        static readonly (System.Type type, string[] properties)[] Distances =
        {
            (typeof(TrackRuntime), new[] { "killHeight", "fallDepth", "farClip", "renderDistance" }),
            (typeof(TrackZone), new[] { "pushFalloffMinDistance" }),
            (typeof(CollapsingBridge), new[] { "sideMargin", "heightRange", "fallDepth", "fallAcceleration",
                                                "soundRange.fullVolumeDistance", "soundRange.fadeDistance" }),
            (typeof(TrackEventSound), new[] { "range.fullVolumeDistance", "range.fadeDistance" }),
            (typeof(EffectLoopSound), new[] { "minDistance", "maxDistance" }),
        };

        /// <summary>
        /// Scales the track with undo support and leaves the scene unsaved. Fog can be kept as it is when all tracks of
        /// a game share it. Returns a summary for the log.
        /// </summary>
        public static string Scale(Scene scene, float factor, bool scaleFog)
        {
            var runtime = TrackScenes.FindRuntime(scene);
            if (runtime == null) throw new System.ArgumentException($"{scene.path}: no TrackRuntime in the scene.");
            if (factor <= 0f || float.IsNaN(factor) || float.IsInfinity(factor))
                throw new System.ArgumentOutOfRangeException(nameof(factor), factor, "The scale must be finite and positive.");
            Undo.SetCurrentGroupName(UndoLabel);
            var group = Undo.GetCurrentGroup();

            var roots = TrackSceneLayout.ContentObjects(scene).Where(g => !g.TryGetComponent<FollowCameraPosition>(out _)).ToList();
            var boxes = MeasureBoxes(roots, runtime.ObstacleMask);
            foreach (var root in roots)
                TrackPathUndo.Record(root.transform, UndoLabel, t =>
                {
                    t.localPosition *= factor;
                    t.localScale *= factor;
                });
            foreach (var (box, position, clearance) in boxes)
                TrackPathUndo.Record(box, UndoLabel, t =>
                {
                    t.position = position * factor + Vector3.up * ((clearance ?? 0f) * (1f - factor));
                    t.localScale /= factor;
                });

            var components = roots.SelectMany(r => r.GetComponentsInChildren<Component>(true))
                .Where(c => c != null && c.GetComponentInParent<ItemBox>(true) == null).ToList();
            var paths = components.OfType<TrackPath>().ToList();
            foreach (var path in paths) ScalePath(path, factor);
            foreach (var c in components) ScaleDistances(c, factor);
            foreach (var zone in components.OfType<TrackZone>().Where(z => z.pushFalloff))
                TrackPathUndo.Record(zone, UndoLabel, z => z.value *= factor);
            foreach (var light in components.OfType<Light>())
                TrackPathUndo.Record(light, UndoLabel, l =>
                {
                    l.range *= factor;
                    l.areaSize *= factor;
                });
            foreach (var source in components.OfType<AudioSource>())
                TrackPathUndo.Record(source, UndoLabel, a =>
                {
                    a.minDistance *= factor;
                    a.maxDistance *= factor;
                });
            if (scaleFog) TrackScenes.WithActive(scene, () => ScaleFog(factor));

            foreach (var path in paths) TrackPathUndo.Invalidate(path);
            TrackRuntime.MarkLinesEdited();
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            return $"[Tracks] {scene.path}: scaled ×{factor:0.###} ({roots.Count} track and environment objects, {paths.Count} racing lines, " +
                   $"{boxes.Count} item boxes kept at their size, {boxes.Count(b => b.clearance == null)} of them without ground " +
                   $"below, fog {(scaleFog ? "scaled" : "kept")}). Bake its lighting again.";
        }

        static List<(Transform box, Vector3 position, float? clearance)> MeasureBoxes(List<GameObject> roots, int groundMask)
        {
            Physics.SyncTransforms();
            var boxes = new List<(Transform, Vector3, float?)>();
            foreach (var box in roots.SelectMany(r => r.GetComponentsInChildren<ItemBox>(true)))
            {
                var p = box.transform.position;
                float? clearance = ItemPhysics.TryGroundBelow(p, BoxGroundProbeUp, BoxGroundProbeDown, out var hit, groundMask)
                    ? p.y - hit.point.y
                    : null;
                boxes.Add((box.transform, p, clearance));
            }
            return boxes;
        }

        static void ScalePath(TrackPath path, float factor)
        {
            var parent = path.transform.parent;
            if (parent == null || parent.GetComponentInParent<TrackPath>(true) == null)
            {
                TrackPathUndo.Record(path.transform, UndoLabel, t => t.localScale /= factor);
                foreach (var below in path.GetComponentsInChildren<Transform>(true).Where(t => t != path.transform))
                    TrackPathUndo.Record(below, UndoLabel, t => t.localPosition *= factor);
            }
            var nodes = path.Nodes.Select(n => new TrackPath.Node { position = n.position * factor, width = n.width * factor, flags = n.flags }).ToList();
            TrackPathUndo.Record(path, UndoLabel, p => p.SetNodes(nodes));
        }

        static void ScaleDistances(Component c, float factor)
        {
            foreach (var (type, properties) in Distances)
            {
                if (!type.IsInstanceOfType(c)) continue;
                var so = new SerializedObject(c);
                foreach (var name in properties) so.FindProperty(name).floatValue *= factor;
                so.ApplyModifiedProperties();
            }
        }

        static void ScaleFog(float factor)
        {
            Undo.RecordObject(Unsupported.GetRenderSettings(), UndoLabel);
            RenderSettings.fogStartDistance *= factor;
            RenderSettings.fogEndDistance *= factor;
            RenderSettings.fogDensity /= factor;
        }
    }
}
