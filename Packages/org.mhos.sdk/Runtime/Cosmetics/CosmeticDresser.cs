using System.Collections.Generic;
using MHK.Modding;
using UnityEngine;

namespace MHK.Cosmetics
{
    /// <summary>Puts cosmetics on a driver and scales them to fit its head or back.</summary>
    public static class CosmeticDresser
    {
        const float MinFit = 0.4f, MaxFit = 3f;
        const float BackGap = 0.01f;
        const int BackSlices = 8;
        const float MaxBackTilt = 40f;

        public static bool HasOwn(CharacterDefinition character)
        {
            if (character == null) return false;
            foreach (var cosmetic in character.ownCosmetics)
                if (cosmetic != null) return true;
            return false;
        }

        /// <summary>
        /// Dresses the driver in <paramref name="choices"/> and fills empty slots with the character's usual cosmetics. The first
        /// choice for a slot wins, and cosmetics that aren't loaded are skipped.
        /// </summary>
        public static void Dress(CosmeticAnchors anchors, IReadOnlyList<CosmeticChoice> choices, CharacterDefinition character, ContentRegistry content)
        {
            if (anchors == null) return;
            var taken = new HashSet<CosmeticSlot>();
            if (choices != null && content != null)
                foreach (var choice in choices)
                    TryWear(anchors, content.Get<CosmeticDefinition>(choice.id), choice.color, taken, character);
            if (character == null) return;
            foreach (var own in character.ownCosmetics)
                if (own != null) TryWear(anchors, own, own.defaultColor, taken, character);
        }

        public static void Undress(Transform driver)
        {
            if (driver == null) return;
            foreach (var item in driver.GetComponentsInChildren<CosmeticItem>(true)) Object.Destroy(item.gameObject);
        }

        static void TryWear(CosmeticAnchors anchors, CosmeticDefinition definition, Color32 color, HashSet<CosmeticSlot> taken,
            CharacterDefinition character)
        {
            if (definition == null || definition.prefab == null || taken.Contains(definition.slot)) return;
            var anchor = anchors.Of(definition.slot);
            if (!anchor.IsSet) return;
            taken.Add(definition.slot);
            var model = Wear(anchor, definition, color, definition.slot == CosmeticSlot.Hat ? character : null);
            var cloths = model.GetComponentsInChildren<CosmeticCloth>(true);
            foreach (var cloth in cloths) cloth.Obstacles = anchors.Obstacles;
            if (definition.slot == CosmeticSlot.Body && cloths.Length == 0) FitToBack(anchors, model);
        }

        /// <summary>Rests the top front edge of a back item on the driver's back, then tilts it until it clears the rest.</summary>
        static void FitToBack(CosmeticAnchors anchors, GameObject model)
        {
            var frame = anchors.Frame;
            if (frame == null || !TryFrameBounds(frame, model, out var bounds) || bounds.size.y <= 0f) return;
            var top = bounds.max.y;
            var slice = bounds.size.y / BackSlices;
            var rest = anchors.BackDepth(top - slice, top) - BackGap;
            if (float.IsInfinity(rest)) return;
            model.transform.position += frame.TransformVector(0f, 0f, rest - bounds.max.z);
            var tilt = 0f;
            for (var k = 1; k < BackSlices; k++)
            {
                var sliceTop = top - k * slice;
                var back = anchors.BackDepth(sliceTop - slice, sliceTop) - BackGap;
                if (!float.IsInfinity(back)) tilt = Mathf.Max(tilt, (rest - back) / (top - sliceTop));
            }
            var degrees = Mathf.Min(MaxBackTilt, Mathf.Atan(tilt) * Mathf.Rad2Deg);
            if (degrees > 0f) model.transform.RotateAround(frame.TransformPoint(new Vector3(bounds.center.x, top, rest)), frame.right, degrees);
        }

        static bool TryFrameBounds(Transform frame, GameObject model, out Bounds bounds)
        {
            bounds = default;
            var found = false;
            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                var toFrame = frame.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                for (var c = 0; c < 8; c++)
                {
                    var p = toFrame.MultiplyPoint3x4(Core.BoundsUtil.Corner(filter.sharedMesh.bounds, c));
                    if (found) bounds.Encapsulate(p);
                    else bounds = new Bounds(p, Vector3.zero);
                    found = true;
                }
            }
            return found;
        }

        static GameObject Wear(CosmeticAnchors.Anchor anchor, CosmeticDefinition definition, Color32 color, CharacterDefinition fit)
        {
            var size = definition.fitWidth > 0f && anchor.width > 0f ? Mathf.Clamp(anchor.width / definition.fitWidth, MinFit, MaxFit) : 1f;
            if (fit != null) size *= fit.hatScale;
            var scale = size * anchor.frameToBone;
            var model = Object.Instantiate(definition.prefab, anchor.bone, false);
            model.name = "Cosmetic " + definition.Id;
            var t = model.transform;
            var rotation = fit != null ? anchor.rotation * Quaternion.Euler(-fit.hatTilt, 0f, 0f) : anchor.rotation;
            t.localRotation = rotation;
            t.localScale = definition.prefab.transform.localScale * scale;
            t.localPosition = anchor.position + rotation * (definition.offset * scale);
            if (fit != null) t.localPosition += anchor.rotation * (fit.hatOffset * anchor.frameToBone);
            var layer = anchor.bone.gameObject.layer;
            foreach (var child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = layer;
            var item = model.TryGetComponent(out CosmeticItem own) ? own : model.AddComponent<CosmeticItem>();
            item.Wear(definition, color);
            return model;
        }
    }
}
