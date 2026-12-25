using System.Collections.Generic;
using MHK.Race;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Modding.Import
{
    /// <summary>
    /// Creates the collapsing bridges of an imported track. They have no sound, because the export does not contain
    /// one.
    /// </summary>
    public static class TrackBridgeBuilder
    {
        /// <summary>
        /// The original game applied the fall speed once per frame, so its acceleration has to be multiplied by this
        /// frame rate.
        /// </summary>
        const float OriginalFrameRate = 30f;
        /// <summary>
        /// Metres that the bridge area reaches beyond the ends of its gates, on top of the space for the kart's body.
        /// </summary>
        const float ExtraSideMargin = 0.15f;

        /// <summary>Run this after the visible geometry and the alternative routes are built.</summary>
        public static void Build(TrackImportContext c, Transform root, Transform visual, TrackRuntime runtime)
        {
            if (c.Json["triggers"] is not JArray triggers || triggers.Count == 0) return;
            var gates = new Dictionary<int, JToken>();
            foreach (var g in ExportJson.Items(c.Json["gates"])) gates[ExportJson.I(g["chunk"], -1)] = g;
            var parent = root.Find("Props");
            if (parent == null) parent = ImportHierarchy.CreateChild(root, "Props");
            foreach (var t in triggers)
            {
                var name = ExportJson.Str(t["name"]) ?? "Collapsing Bridge";
                var bridge = ImportHierarchy.CreateChild(parent, name).gameObject.AddComponent<CollapsingBridge>();
                for (var k = ExportJson.I(t["fromChunk"]) - 1; k <= ExportJson.I(t["toChunk"]); k++)
                {
                    if (!gates.TryGetValue(k, out var g)) continue;
                    bridge.gates.Add(new CollapsingBridge.Gate { left = ExportJson.Pos(g["left"], c.Scale), right = ExportJson.Pos(g["right"], c.Scale) });
                }
                bridge.sideMargin = ExportJson.F(c.Json["borderOffset"]) * c.Scale + ExtraSideMargin;
                bridge.triggerWait = ExportJson.F(t["triggerWaitTime"], bridge.triggerWait);
                bridge.dropWait = ExportJson.F(t["dropWaitTime"], bridge.dropWait);
                bridge.fallAcceleration = Mathf.Abs(ExportJson.F(t["fallAcceleration"])) * OriginalFrameRate * c.Scale;
                bridge.fallDepth = ExportJson.F(t["fallHeight"]) * c.Scale;
                AddSegments(c, t, visual, bridge);
                bridge.route = ClosestRoute(runtime, bridge);
                if (bridge.gates.Count < 2) Debug.LogWarning($"[Import] {c.ShortName}: bridge {name} has fewer than two gates.");
            }
        }

        static void AddSegments(TrackImportContext c, JToken trigger, Transform visual, CollapsingBridge bridge)
        {
            foreach (var o in ExportJson.Items(trigger["objects"]))
            {
                var piece = visual != null ? ImportHierarchy.FindBelow(visual, ExportJson.Str(o["segment"])) : null;
                if (piece == null)
                {
                    Debug.LogWarning($"[Import] {c.ShortName}: bridge piece {ExportJson.Str(o["segment"])} not found.");
                    continue;
                }
                foreach (var t in piece.GetComponentsInChildren<Transform>(true))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, GameObjectUtility.GetStaticEditorFlags(t.gameObject) & ~StaticEditorFlags.BatchingStatic);
                bridge.segments.Add(new CollapsingBridge.Segment { piece = piece, delay = ExportJson.F(o["startTime"]) });
            }
        }

        static TrackPath ClosestRoute(TrackRuntime runtime, CollapsingBridge bridge)
        {
            TrackPath best = null;
            var bestSum = float.MaxValue;
            foreach (var route in runtime.Routes)
            {
                if (route == null || route.Count < 2) continue;
                var sum = 0f;
                foreach (var g in bridge.gates)
                {
                    var hint = -1;
                    route.Project(bridge.transform.TransformPoint((g.left + g.right) * 0.5f), ref hint, out var lateral);
                    sum += lateral;
                }
                if (sum >= bestSum) continue;
                bestSum = sum;
                best = route;
            }
            var limit = bridge.gates.Count * 2f;
            return bestSum <= limit ? best : null;
        }
    }
}
