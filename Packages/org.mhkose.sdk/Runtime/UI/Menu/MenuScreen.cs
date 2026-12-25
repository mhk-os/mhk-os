using System;
using MHK.Core;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Base class of the main menu's screens. A button named <c>back</c> and the cancel action return to the previous
    /// screen.
    /// </summary>
    public abstract class MenuScreen : UiScreen
    {
        [SerializeField, Tooltip("Keeps the driver and kart visible behind this screen.")]
        protected bool showcaseVisible = true;
        [SerializeField, Tooltip("Lets the back button and the cancel key return to the previous screen.")]
        protected bool allowBack = true;

        MenuFlow flow;
        VisualElement footer;
        VisualElement lastBodyFocus;
        VisualElement showcaseArea;
        Button showcaseButton;
        int showcasePointer = -1;

        public bool ShowcaseVisible => showcaseVisible;

        protected MenuFlow Flow => flow != null ? flow : flow = GetComponentInParent<MenuFlow>(true);
        protected MenuSelection Selection => Flow.Selection;
        protected static ContentRegistry Content => GameRoot.Instance.Content;
        protected static UserSettings Settings => GameRoot.Instance.Settings;

        /// <summary>Element focused when the screen opens. When null it is the first visible button that is not a chip.</summary>
        protected VisualElement FocusTarget { get; set; }

        protected override bool ReadyToBind => Flow != null && Flow.Current == this && GameRoot.Instance != null;

        protected override bool InsetBySafeArea => true;

        protected override void AfterBind()
        {
            var back = Root.Q<Button>("back");
            if (!allowBack) back?.RemoveFromHierarchy();
            else
            {
                if (back != null) back.clicked += GoBack;
                Root.RegisterCallback<NavigationCancelEvent>(OnCancel);
            }
            footer = Root.Q(className: "page-footer");
            Root.RegisterCallback<FocusInEvent>(OnFocusIn, TrickleDown.TrickleDown);
            Root.RegisterCallback<NavigationMoveEvent>(OnNavigate);
            var root = Root;
            root.schedule.Execute(() => (FocusTarget ?? FirstButton(root))?.Focus());
        }

        protected override void Unbind()
        {
            EndShowcaseDrag();
            FocusTarget = null;
            footer = null;
            lastBodyFocus = null;
            showcaseArea = null;
            showcaseButton = null;
        }

        void OnCancel(NavigationCancelEvent e) => GoBack();

        /// <summary>Override it to ask the player first.</summary>
        protected virtual void GoBack() => Flow.Back();

        void OnFocusIn(FocusInEvent e)
        {
            if (e.target is VisualElement v && footer != null && !footer.Contains(v) && v != showcaseButton) lastBodyFocus = v;
        }

        void OnNavigate(NavigationMoveEvent e)
        {
            if (e.target is not VisualElement from) return;
            VisualElement to = null;
            if (from == showcaseButton)
                to = e.direction switch
                {
                    NavigationMoveEvent.Direction.Down => GoButton ?? from,
                    NavigationMoveEvent.Direction.Left => lastBodyFocus != null && lastBodyFocus.panel != null ? lastBodyFocus : LowestBodyFocusable(),
                    _ => from,
                };
            else if (footer != null)
            {
                var inFooter = footer.Contains(from);
                if (e.direction == NavigationMoveEvent.Direction.Down && !inFooter && !FocusableBelow(from)) to = FirstButton(footer);
                else if (e.direction == NavigationMoveEvent.Direction.Up && inFooter)
                    to = from == GoButton && ShowcaseButton != null ? ShowcaseButton
                        : lastBodyFocus != null && lastBodyFocus.panel != null ? lastBodyFocus : LowestBodyFocusable();
            }
            if (to == null) return;
            to.Focus();
            e.StopPropagation();
            from.focusController?.IgnoreEvent(e);
        }

        VisualElement GoButton => footer?.Q(className: "footer-right") is { } right ? FirstButton(right) : null;

        bool FocusableBelow(VisualElement from)
        {
            var bottom = from.worldBound.yMax;
            return Root.Query<VisualElement>().Where(v => IsBodyFocusable(v) && v.worldBound.yMin >= bottom - 1f).First() != null;
        }

        VisualElement LowestBodyFocusable()
        {
            VisualElement lowest = null;
            Root.Query<VisualElement>().Where(IsBodyFocusable).ForEach(v =>
            {
                if (lowest == null || v.worldBound.yMax > lowest.worldBound.yMax) lowest = v;
            });
            return lowest;
        }

        bool IsBodyFocusable(VisualElement v) =>
            v.canGrabFocus && v.resolvedStyle.display != DisplayStyle.None && v.resolvedStyle.visibility == Visibility.Visible && !footer.Contains(v) &&
            v != showcaseButton;

        static Button FirstButton(VisualElement root) =>
            root.Query<Button>().Where(b => !b.ClassListContains("chip") && b.resolvedStyle.display != DisplayStyle.None).First();

        protected void Click() => Flow.Click();

        /// <summary>Plays the click sound before the action unless <paramref name="click"/> is false.</summary>
        protected Button OnClick(string name, Action action, bool click = true)
        {
            var b = Q<Button>(name);
            b.clicked += () =>
            {
                if (click) Click();
                action();
            };
            return b;
        }

        protected void SetVisible(string name, bool visible) => Q<VisualElement>(name).SetVisible(visible);

        /// <summary>Null without a footer or before the page is bound.</summary>
        protected VisualElement FooterButton => footer != null ? FirstButton(footer) : null;

        /// <summary>Null when the turntable area has no visible button.</summary>
        protected VisualElement ShowcaseButton => showcaseButton != null && showcaseButton.resolvedStyle.display != DisplayStyle.None ? showcaseButton : null;

        /// <summary>Keeps the turntable inside this part of the page. Dragging the area turns it.</summary>
        protected void FrameShowcaseIn(VisualElement area)
        {
            if (area == null) return;
            showcaseArea = area;
            showcaseButton = area.Q<Button>();
            area.pickingMode = PickingMode.Position;
            area.RegisterCallback<GeometryChangedEvent>(OnShowcaseAreaChanged);
            area.RegisterCallback<PointerDownEvent>(OnShowcasePointerDown);
            area.RegisterCallback<PointerMoveEvent>(OnShowcasePointerMove);
            area.RegisterCallback<PointerUpEvent>(OnShowcasePointerUp);
            area.RegisterCallback<PointerCaptureOutEvent>(_ => EndShowcaseDrag());
        }

        void OnShowcaseAreaChanged(GeometryChangedEvent e)
        {
            if (e.target is not VisualElement area || area.panel == null) return;
            var size = area.panel.visualTree.layout.size;
            var r = area.worldBound;
            Flow.FrameShowcase(r.width > 0f && r.height > 0f && size.x > 0f && size.y > 0f
                ? new Rect(r.x / size.x, 1f - r.yMax / size.y, r.width / size.x, r.height / size.y)
                : null);
        }

        void OnShowcasePointerDown(PointerDownEvent e)
        {
            if (e.target != showcaseArea || e.button != 0 || showcasePointer >= 0) return;
            showcasePointer = e.pointerId;
            showcaseArea.CapturePointer(e.pointerId);
            Flow.DragShowcase(true);
            e.StopPropagation();
        }

        void OnShowcasePointerMove(PointerMoveEvent e)
        {
            if (e.pointerId == showcasePointer) Flow.DragShowcaseBy(e.deltaPosition.x);
        }

        void OnShowcasePointerUp(PointerUpEvent e)
        {
            if (e.pointerId != showcasePointer) return;
            showcaseArea.ReleasePointer(e.pointerId);
            EndShowcaseDrag();
        }

        void EndShowcaseDrag()
        {
            if (showcasePointer < 0) return;
            showcasePointer = -1;
            Flow.DragShowcase(false);
        }

        /// <summary>
        /// Binds a setting row to values given by index. <paramref name="click"/> plays the click sound before a change.
        /// </summary>
        protected SettingChoice BindChoice(string rowName, Func<int> count, Func<int> index, Func<int, string> text,
            Action<int> select, Func<int, string> tip = null, bool click = true) =>
            new(Q<VisualElement>(rowName), Root, count, index, text, select, tip, click ? Click : (Action)null);

        /// <summary>Binds a setting row to the values of an enum in declaration order.</summary>
        protected SettingChoice BindChoice<T>(string rowName, Func<T> get, Action<T> set, Func<T, string> text = null,
            Func<T, string> tip = null, bool click = true) where T : struct, Enum
        {
            var values = (T[])Enum.GetValues(typeof(T));
            return BindChoice(rowName, () => values.Length, () => Mathf.Max(0, Array.IndexOf(values, get())),
                i => text != null ? text(values[i]) : values[i].ToString(), i => set(values[i]),
                tip != null ? i => tip(values[i]) : (Func<int, string>)null, click);
        }

        /// <summary>Binds a setting row that opens another screen.</summary>
        protected Button BindLink(string rowName, string value, Action open)
        {
            var row = Q<VisualElement>(rowName);
            row.AddToClassList(SettingChoice.LinkClass);
            row.SetText("setting-value-label", value);
            var button = row.Q<Button>() ?? new Button();
            button.clicked += () =>
            {
                Click();
                open();
            };
            return button;
        }

        /// <summary>Every change also applies the audio settings.</summary>
        protected Slider BindSlider(string name, float value, Action<float> set)
        {
            var slider = Q<Slider>(name);
            slider.SetValueWithoutNotify(value);
            slider.RegisterValueChangedCallback(e =>
            {
                set(e.newValue);
                GameRoot.Instance.ApplyAudioSettings();
            });
            return slider;
        }

        /// <summary>Works for direct children of <paramref name="list"/> only.</summary>
        protected static void KeepFocusedInView(ScrollView scroll, VisualElement list) =>
            list.RegisterCallback<FocusInEvent>(e =>
            {
                if (e.target is VisualElement child && child.parent == list) scroll.ScrollTo(child);
            });

        /// <summary>Focuses the element on the next frame, for example after a list was refilled.</summary>
        protected static void FocusLater(VisualElement e) => e?.schedule.Execute(e.Focus);
    }
}
