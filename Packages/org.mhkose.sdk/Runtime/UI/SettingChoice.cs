using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Value button of a setting row. It cycles through a few values and opens a <see cref="ChoiceList"/> for more.
    /// </summary>
    public sealed class SettingChoice
    {
        /// <summary>Rows with more values open a dropdown list.</summary>
        public const int MaxCycleValues = 3;
        public const string DropdownClass = "setting-dropdown";
        public const string LinkClass = "setting-link";

        const string ValueLabelName = "setting-value-label";
        const string PrevArrowName = "setting-prev";

        readonly VisualElement row, host, prevArrow;
        readonly Label label;
        readonly Func<int> count, index;
        readonly Func<int, string> text, tip;
        readonly Action<int> select;
        readonly Action click;
        bool metadataShown;

        public Button Button { get; }

        /// <summary>
        /// Opens a list even for a few values. Left and Right then move the focus and no longer change the value.
        /// </summary>
        public bool AlwaysList { get; set; }

        public Func<int, string[]> Metadata { get; set; }

        bool IsDropdown => AlwaysList || count() > MaxCycleValues;

        /// <summary>
        /// <paramref name="host"/> is the screen root that holds the open list. <paramref name="click"/> plays the click
        /// sound.
        /// </summary>
        public SettingChoice(VisualElement row, VisualElement host, Func<int> count, Func<int> index, Func<int, string> text,
            Action<int> select, Func<int, string> tip = null, Action click = null)
        {
            this.row = row;
            this.host = host;
            this.count = count;
            this.index = index;
            this.text = text;
            this.select = select;
            this.tip = tip;
            this.click = click;
            Button = row.Q<Button>() ?? new Button();
            label = Button.Q<Label>(ValueLabelName) ?? Button.Q<Label>() ?? new Label();
            prevArrow = Button.Q(PrevArrowName);
            Button.clickable = new Clickable((Action<EventBase>)OnClick);
            Button.RegisterCallback<PointerDownEvent>(OnPointerDown);
            Button.RegisterCallback<NavigationMoveEvent>(OnNavigate);
            Refresh();
        }

        /// <summary>Call it after something else changed the value.</summary>
        public void Refresh()
        {
            row.EnableInClassList(DropdownClass, IsDropdown);
            var i = index();
            if (Metadata != null)
            {
                InfoChips.Set(label, Metadata(i));
                metadataShown = true;
            }
            else
            {
                if (metadataShown)
                {
                    label.Clear();
                    label.RemoveFromClassList(InfoChips.ContainerClass);
                    label.RemoveFromClassList(InfoChips.MetadataClass);
                    label.SetVisible(true);
                    metadataShown = false;
                }
                label.text = text(i);
            }
            if (tip != null) Button.tooltip = tip(i);
        }

        /// <summary>Moves by <paramref name="steps"/> values and wraps around. Negative steps go back.</summary>
        public void Step(int steps)
        {
            var n = count();
            if (n <= 0) return;
            click?.Invoke();
            select(((index() + steps) % n + n) % n);
            Refresh();
        }

        void OnClick(EventBase e)
        {
            if (IsDropdown) OpenList();
            else Step(OnPrevArrow(e) ? -1 : 1);
        }

        bool OnPrevArrow(EventBase e)
        {
            if (prevArrow == null) return false;
            Vector2 position;
            if (e is IPointerEvent p) position = p.position;
            else if (e is IMouseEvent m) position = m.mousePosition;
            else return false;
            return position.x <= prevArrow.worldBound.xMax;
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != (int)MouseButton.RightMouse) return;
            Step(-1);
            e.StopPropagation();
        }

        void OnNavigate(NavigationMoveEvent e)
        {
            var steps = e.direction switch
            {
                NavigationMoveEvent.Direction.Left => -1,
                NavigationMoveEvent.Direction.Right => 1,
                _ => 0,
            };
            if (steps == 0 || AlwaysList) return;
            Step(steps);
            e.StopPropagation();
            Button.focusController?.IgnoreEvent(e);
        }

        void OpenList()
        {
            click?.Invoke();
            ChoiceList.Open(host, Button, count(), index(), text, tip, Chosen, Metadata);
        }

        void Chosen(int value)
        {
            if (value != index())
            {
                click?.Invoke();
                select(value);
            }
            Refresh();
        }
    }
}
