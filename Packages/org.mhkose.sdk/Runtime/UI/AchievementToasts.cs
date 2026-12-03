using System.Collections.Generic;
using MHK.Achievements;
using UnityEngine;
using UnityEngine.UIElements;
using AchievementList = MHK.Achievements.Achievements;

namespace MHK.UI
{
    /// <summary>
    /// "Achievement unlocked" toasts (icon, head line, title) at the top centre of the screen. Unlocks queue and show one
    /// at a time for a few seconds. The screen has its own panel (Prefabs/UI/AchievementToasts, a child of the
    /// <see cref="Core.GameRoot"/>) whose sorting order is the highest there is, so a toast draws above every other
    /// screen. That covers menus, the race HUD and results, the pause menu and the loading screen. In a race without
    /// results or a menu on top the toast sits lower, clear of the race notices.
    /// </summary>
    public class AchievementToasts : UiScreen
    {
        const float ShowSeconds = 4.5f, FadeSeconds = 0.4f, PlaceSeconds = 0.5f;
        const float PopScale = 1.12f;
        const int PopMs = 280;

        [SerializeField, Tooltip("Line above the achievement's title.")]
        string headText = "Achievement unlocked";

        readonly Queue<AchievementView> queue = new();
        VisualElement anchor, toast;
        // The achievement the toast shows until `until`, null when none shows.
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
            // Clicks go through to the screens below.
            Root.NoPick();
            anchor = Q<VisualElement>("anchor");
            anchor.Clear();
            nextPlace = 0f;
            if (shown != null) toast = Build(shown);
        }

        // A reload drops the tree with the running toast, the next bind builds it again.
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

        // The race HUD is the topmost open screen (no menu, results or pause menu above it).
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

        // The toast of `view` in the anchor.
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
