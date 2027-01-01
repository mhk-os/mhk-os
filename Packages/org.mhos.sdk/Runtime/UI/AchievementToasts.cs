using System.Collections.Generic;
using MHK.Achievements;
using UnityEngine;
using UnityEngine.UIElements;
using AchievementList = MHK.Achievements.Achievements;

namespace MHK.UI
{
    /// <summary>Shows unlocked achievements one at a time at the top of the screen, above every other screen.</summary>
    public class AchievementToasts : UiScreen
    {
        const float ShowSeconds = 4.5f, FadeSeconds = 0.4f, PlaceSeconds = 0.5f;
        const float PopScale = 1.12f;
        const int PopMs = 280;

        [SerializeField, Tooltip("Line above the achievement's title.")]
        string headText = "Achievement unlocked";

        readonly Queue<AchievementView> queue = new();
        VisualElement anchor, toast;
        AchievementView shown;
        float until, nextPlace;

        protected override bool InsetBySafeArea => true;

        protected override void OnEnable()
        {
            base.OnEnable();
            AchievementList.Unlocked += Enqueue;
        }

        protected override void OnDisable()
        {
            AchievementList.Unlocked -= Enqueue;
            queue.Clear();
            shown = null;
            base.OnDisable();
        }

        void Enqueue(AchievementView view)
        {
            if (view != null) queue.Enqueue(view);
        }

        protected override void Bind()
        {
            Root.NoPick();
            anchor = Q<VisualElement>("anchor");
            anchor.Clear();
            nextPlace = 0f;
            if (shown != null) toast = Build(shown);
        }

        protected override void Unbind() => anchor = toast = null;

        void Update()
        {
            if (!IsBound || (shown == null && queue.Count == 0)) return;
            var now = Time.unscaledTime;
            if (shown == null) Show(queue.Dequeue(), now);
            if (now >= nextPlace)
            {
                nextPlace = now + PlaceSeconds;
                anchor.EnableInClassList("in-race", RaceHudOnTop());
            }
            var left = until - now;
            if (left <= 0f)
            {
                toast.RemoveFromHierarchy();
                toast = null;
                shown = null;
                return;
            }
            toast.style.opacity = Mathf.Clamp01(left / FadeSeconds);
        }

        static bool RaceHudOnTop()
        {
            var hud = false;
            foreach (var s in FindObjectsByType<UiScreen>())
            {
                if (!s.IsBound) continue;
                if (s is MenuScreen || s is RaceResults || s is PauseMenu) return false;
                if (s is RaceHud) hud = true;
            }
            return hud;
        }

        void Show(AchievementView view, float now)
        {
            shown = view;
            toast = Build(view);
            UiAnim.Pop(toast, PopScale, PopMs);
            until = now + ShowSeconds;
        }

        VisualElement Build(AchievementView view)
        {
            var t = new VisualElement();
            t.AddToClassList("ach-toast");
            var medal = new VisualElement();
            medal.AddToClassList("ach-medal");
            var icon = new VisualElement();
            icon.AddToClassList("icon");
            icon.AddToClassList("ach-icon");
            AchievementsScreen.SetIcon(icon, view.Icon, view.IconName);
            medal.Add(icon);
            t.Add(medal);
            var text = new VisualElement();
            text.AddToClassList("ach-text");
            var head = new Label(headText);
            head.AddToClassList("ach-toast-head");
            var title = new Label(view.Title);
            title.AddToClassList("ach-toast-title");
            text.Add(head);
            text.Add(title);
            t.Add(text);
            t.NoPick();
            anchor.Add(t);
            return t;
        }
    }
}
