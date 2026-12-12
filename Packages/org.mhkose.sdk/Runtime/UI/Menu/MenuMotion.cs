using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    sealed class MenuMotion
    {
        readonly VisualElement page, dots, checker, stripes;
        IVisualElementScheduledItem tick;

        public MenuMotion(VisualElement page, VisualElement backdrop)
        {
            this.page = page;
            var clip = new VisualElement { pickingMode = PickingMode.Ignore };
            clip.AddToClassList("menu-dots");
            dots = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
            dots.AddToClassList("menu-dots-field");
            dots.generateVisualContent += DrawDots;
            clip.Add(dots);
            backdrop.Insert(0, clip);
            checker = page.Q(className: "page-footer")?.Q(className: "checker-strip");
            if (page.ClassListContains("title-page")) stripes = page.Q(className: "title-stripes");
            if (checker != null) checker.pickingMode = PickingMode.Ignore;
            page.RegisterCallback<NavigationSubmitEvent>(OnSubmit, TrickleDown.TrickleDown);
        }

        public void SetAnimated(bool animate)
        {
            page.EnableInClassList("static-ui", !animate);
            page.EnableInClassList("motion", animate);
            if (animate)
            {
                if (tick == null) tick = dots.schedule.Execute(Move).Every(33);
                else tick.Resume();
            }
            else if (tick != null)
            {
                tick.Pause();
                dots.style.translate = StyleKeyword.Null;
                if (checker != null) checker.style.translate = StyleKeyword.Null;
                if (stripes != null) stripes.style.translate = StyleKeyword.Null;
            }
        }

        void OnSubmit(NavigationSubmitEvent e)
        {
            if (!page.ClassListContains("motion") || e.target is not Button button) return;
            button.AddToClassList("submitting");
            button.schedule.Execute(() => button.RemoveFromClassList("submitting")).ExecuteLater(110);
        }

        void Move()
        {
            var time = Time.realtimeSinceStartup;
            dots.style.translate = new Translate(12f * Mathf.Sin(time * 0.8f), 9f * Mathf.Sin(time * 1.1f));
            if (checker != null) checker.style.translate = new Translate(-Mathf.Repeat(time * 9f, 12f), 0f);
            if (stripes != null) stripes.style.translate = new Translate(10f * Mathf.Sin(time * 0.65f), 0f);
        }

        static void DrawDots(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            painter.fillColor = new Color(1f, 1f, 1f, 0.52f);
            var bounds = context.visualElement.contentRect;
            const float pitch = 22f;
            for (float y = pitch / 2; y < bounds.height; y += pitch)
            {
                for (float x = bounds.width - pitch / 2; x > 0; x -= pitch)
                {
                    var radius = 10f * (x / bounds.width - y / bounds.height);
                    if (radius < 1f) break;
                    painter.BeginPath();
                    painter.Arc(new Vector2(x, y), radius, Angle.Degrees(0), Angle.Degrees(360));
                    painter.Fill();
                }
            }
        }
    }
}
