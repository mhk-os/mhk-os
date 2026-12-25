using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Helpers for finding, cloning and changing UI elements.</summary>
    public static class UiTree
    {
        /// <summary>
        /// Finds an element by name. A missing one is logged and replaced by a detached stand-in so the rest of the screen
        /// keeps working.
        /// </summary>
        public static T Require<T>(VisualElement root, string name, UnityEngine.Object context) where T : VisualElement, new()
        {
            var e = root.Q<T>(name);
            if (e != null) return e;
            Debug.LogError($"{(context != null ? context.name : "UI")}: no {typeof(T).Name} named '{name}' in its UXML; that part of the screen does nothing.", context);
            return new T();
        }

        /// <summary>
        /// Clones the template into <paramref name="parent"/> without a wrapper. Null when the template is missing or its
        /// root has another type.
        /// </summary>
        public static T Spawn<T>(VisualTreeAsset template, VisualElement parent) where T : VisualElement
        {
            if (template == null || parent == null) return null;
            template.CloneTree(parent, out var first, out var count);
            return count > 0 ? parent[first] as T : null;
        }

        /// <summary>
        /// Starts the entry animations and loops that UXML classes ask for. Also hides elements of the other platform and
        /// removes the <c>preview-*</c> classes.
        /// </summary>
        public static void PlayEntry(VisualElement root)
        {
            root.Query().ForEach(RemovePreviewClasses);
            if (root.childCount == 0 || !root[0].ClassListContains("static-ui"))
            {
                root.Query(className: "anim").ForEach(e => UiAnim.AnimateIn(e));
                root.Query(className: "bob").ForEach(e => UiAnim.Bob(e, UiAnim.EntryBobPixels, UiAnim.EntryBobPeriod));
                root.Query(className: "pulse").ForEach(e => UiAnim.Pulse(e, UiAnim.EntryPulseAmount, UiAnim.EntryPulsePeriod));
            }
            var mobile = UnityEngine.Device.Application.isMobilePlatform;
            root.Query(className: mobile ? "desktop-only" : "mobile-only").ForEach(e => e.SetVisible(false));
        }

        static void RemovePreviewClasses(VisualElement e) => RemoveClasses(e, "preview-");

        static void RemoveClasses(VisualElement e, string prefix)
        {
            using var _ = ListPool<string>.Get(out var found);
            foreach (var c in e.GetClasses())
                if (c.StartsWith(prefix, StringComparison.Ordinal)) found.Add(c);
            foreach (var c in found) e.RemoveFromClassList(c);
        }

        public static void SetVisible(this VisualElement e, bool visible) =>
            e.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;

        /// <summary>Does nothing when the label is missing.</summary>
        public static void SetText(this VisualElement parent, string name, string text)
        {
            var label = parent.Q<Label>(name);
            if (label != null) label.text = text;
        }

        /// <summary>Null removes the picture, including one set in USS.</summary>
        public static void SetImage(this VisualElement e, Texture2D image) =>
            e.style.backgroundImage = image != null ? new StyleBackground(image) : new StyleBackground(StyleKeyword.None);

        /// <summary>An index outside the list disables all classes.</summary>
        public static void SetExclusiveClass(this VisualElement e, int index, IReadOnlyList<string> classes)
        {
            for (var i = 0; i < classes.Count; i++) e.EnableInClassList(classes[i], i == index);
        }

        /// <summary><paramref name="name"/> is a Material Symbols name such as "flag".</summary>
        public static void SetIcon(this VisualElement icon, string name)
        {
            RemoveClasses(icon, "i-");
            icon.AddToClassList("i-" + name);
        }

        public static void SetTransitionDelay(this VisualElement e, long ms) =>
            e.style.transitionDelay = new List<TimeValue> { new(ms, TimeUnit.Millisecond) };

        /// <summary>Makes the element and its children ignore the pointer.</summary>
        public static void NoPick(this VisualElement e)
        {
            e.pickingMode = PickingMode.Ignore;
            for (var i = 0; i < e.childCount; i++) e[i].NoPick();
        }

        /// <summary>Waits until the item has a layout, so it also works while the list is still hidden.</summary>
        public static void ScrollToWhenLaidOut(this ScrollView scroll, VisualElement item)
        {
            EventCallback<GeometryChangedEvent> once = null;
            once = _ =>
            {
                if (!(item.layout.height > 0f)) return;
                item.UnregisterCallback(once);
                scroll.ScrollTo(item);
            };
            item.RegisterCallback(once);
        }

        /// <summary>Keeps the current value when the property is not set.</summary>
        public static void ReadColor(this ICustomStyle style, CustomStyleProperty<Color> property, ref Color color)
        {
            if (style.TryGetValue(property, out var value)) color = value;
        }
    }
}
