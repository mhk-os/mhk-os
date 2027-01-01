using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

namespace MHK.UI
{
    /// <summary>Entry animations and looping effects for UI elements.</summary>
    public static class UiAnim
    {
        public const int FrameMs = 16;
        public const float EntryBobPixels = 5f, EntryBobPeriod = 3.2f, EntryPulseAmount = 0.03f, EntryPulsePeriod = 1.2f;

        public static long Ms(float seconds) => (long)(seconds * 1000f);

        /// <summary>
        /// Fades and slides the element in. <paramref name="from"/> is "from-left", "from-right", "pop" or null for below. A
        /// delay of 0 keeps the one set in USS or UXML.
        /// </summary>
        public static T AnimateIn<T>(T e, long delayMs = 0, string from = null) where T : VisualElement
        {
            e.AddToClassList("anim");
            if (!string.IsNullOrEmpty(from)) e.AddToClassList(from);
            if (delayMs > 0) e.SetTransitionDelay(delayMs);
            e.AddToClassList("enter");
            e.schedule.Execute(() => e.RemoveFromClassList("enter")).ExecuteLater(FrameMs);
            return e;
        }

        /// <summary>
        /// Animates the children in one after another. Children after <paramref name="maxSteps"/> enter together with the
        /// last one.
        /// </summary>
        public static void Stagger(VisualElement container, long stepMs, long firstMs, string from = null, int maxSteps = int.MaxValue)
        {
            var i = 0;
            var last = Mathf.Max(0, maxSteps - 1);
            foreach (var child in container.Children()) AnimateIn(child, firstMs + stepMs * Mathf.Min(i++, last), from);
        }

        public static void Stagger(VisualElement container, float stepSeconds, float firstSeconds, string from = null, int maxSteps = int.MaxValue) =>
            Stagger(container, Ms(stepSeconds), Ms(firstSeconds), from, maxSteps);

        public static void Pop(VisualElement e, float from, int durationMs)
        {
            e.experimental.animation.Start(from, 1f, durationMs, (el, v) => el.style.scale = new Scale(new Vector3(v, v, 1f))).Ease(Easing.OutBack);
        }

        public static IVisualElementScheduledItem Bob(VisualElement e, float pixels, float period)
        {
            var start = Time.realtimeSinceStartup;
            return e.schedule.Execute(() => e.style.translate = new Translate(0, Mathf.Sin(Phase(start, period)) * pixels)).Every(FrameMs);
        }

        public static IVisualElementScheduledItem Pulse(VisualElement e, float amount, float period)
        {
            var start = Time.realtimeSinceStartup;
            return e.schedule.Execute(() =>
            {
                var s = 1f + Mathf.Sin(Phase(start, period)) * amount;
                e.style.scale = new Scale(new Vector3(s, s, 1f));
            }).Every(FrameMs);
        }

        public static IVisualElementScheduledItem Spin(VisualElement e, float degreesPerSecond) =>
            e.schedule.Execute(() => e.style.rotate = new Rotate(Angle.Degrees(Time.realtimeSinceStartup * degreesPerSecond))).Every(FrameMs);

        static float Phase(float start, float period) => (Time.realtimeSinceStartup - start) / period * Mathf.PI * 2f;
    }
}
