using System;
using System.Collections.Generic;
using MHK.Online;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>Resolves scene objects in the exact wire order selected by the server.</summary>
    public static class StableOrder
    {
        public static bool ValidId(string id) => ContentManifests.IsContentId(id) && id == id.ToLowerInvariant();

        // Bundles predating authored IDs can still agree on distinct anchors. Use only a wholly
        // unbaked scene. Mixed or coincident objects must be resolved by the track author.
        public static void IdentifyLegacyTrack(IReadOnlyList<ItemBox> boxes, IReadOnlyList<MHK.Race.CollapsingBridge> bridges)
        {
            foreach (var box in boxes)
                if (!string.IsNullOrEmpty(box.gameplayId)) return;
            foreach (var bridge in bridges)
                if (!string.IsNullOrEmpty(bridge.gameplayId)) return;

            foreach (var box in boxes) box.gameplayId = Anchor("box", box.transform.position);
            foreach (var bridge in bridges) bridge.gameplayId = Anchor("bridge", bridge.transform.position);

            // The server also compares the actual layout, settings and cooldowns for each ID.
            static string Anchor(string kind, Vector3 p) =>
                $"legacy.{kind}.{Mathf.RoundToInt(p.x * 10):x}.{Mathf.RoundToInt(p.y * 10):x}.{Mathf.RoundToInt(p.z * 10):x}";
        }

        /// <summary>Returns the first unresolved ID. Neither input changes on failure.</summary>
        public static string Resolve<T, TEntry>(IReadOnlyList<T> local, Func<T, string> localId,
            IReadOnlyList<TEntry> plan, Func<TEntry, string> wireId, string kind, out T[] ordered) where T : Component
        {
            ordered = null;
            var byId = new Dictionary<string, T>(local.Count, StringComparer.Ordinal);
            foreach (var component in local)
            {
                if (component == null) return $"A {kind} disappeared during loading";
                var id = localId(component);
                if (!ValidId(id)) return $"Missing or invalid {kind} ID '{id}' on {component.name}";
                if (!byId.TryAdd(id, component)) return $"Duplicate {kind} ID {id}";
            }
            var resolved = plan.Count == 0 ? Array.Empty<T>() : new T[plan.Count];
            for (var i = 0; i < plan.Count; i++)
            {
                var id = wireId(plan[i]);
                if (string.IsNullOrEmpty(id) || !byId.Remove(id, out resolved[i])) return $"Missing or repeated {kind} {id}";
            }
            foreach (var extra in byId.Keys) return $"Unexpected {kind} {extra}";
            ordered = resolved;
            return null;
        }
    }
}
