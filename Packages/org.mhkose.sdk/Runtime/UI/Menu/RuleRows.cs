using System;
using MHK.Core;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Builds the setting rows of the race settings and room settings in code.</summary>
    public sealed class RuleRows
    {
        public const string RowClass = "rule-row";

        readonly VisualElement host;
        readonly Action click;
        readonly string rangeFormat;

        public VisualElement Container { get; }

        /// <summary>Raised after the new value was stored.</summary>
        public event Action Changed;

        /// <summary>
        /// <paramref name="host"/> is the screen root that holds open dropdown lists. <paramref name="rangeFormat"/> gets
        /// the minimum as {0} and the maximum as {1}.
        /// </summary>
        public RuleRows(VisualElement container, VisualElement host, Action click, string rangeFormat)
        {
            Container = container;
            this.host = host;
            this.click = click;
            this.rangeFormat = rangeFormat;
        }

        /// <summary>Also removes the samples from UI Builder.</summary>
        public void Clear() => Container.Clear();

        public VisualElement Row(string icon, string label, string tip)
        {
            var row = new VisualElement { tooltip = tip ?? "" };
            row.AddToClassList("setting-row");
            row.AddToClassList(RowClass);
            row.Add(Icon(icon));
            var l = new Label(label) { name = "setting-label", pickingMode = PickingMode.Ignore };
            l.AddToClassList("setting-label");
            l.AddToClassList("rule-label");
            row.Add(l);
            Container.Add(row);
            return row;
        }

        /// <summary>Gives a row of Templates/SettingRow.uxml the same look.</summary>
        public static void Adopt(VisualElement row, string icon)
        {
            if (row.ClassListContains(RowClass)) return;
            row.AddToClassList(RowClass);
            row.Insert(0, Icon(icon));
            row.Q<Label>("setting-label")?.AddToClassList("rule-label");
        }

        public SettingChoice Choice(string icon, string label, string tip, Func<int> count, Func<int> index, Func<int, string> text,
            Action<int> select, Func<int, string> valueTip = null)
        {
            var row = Row(icon, label, tip);
            row.Add(ValueButton());
            return new SettingChoice(row, host, count, index, text, i =>
            {
                select(i);
                Changed?.Invoke();
            }, valueTip, click);
        }

        internal static string CollisionTip(RacerCollisionMode mode) => mode switch
        {
            RacerCollisionMode.Off => "Racers pass through each other",
            RacerCollisionMode.PowerupStops => "You can drive through a kart while it is affected by a powerup.",
            _ => "Racers can bump into each other",
        };

        internal void RacerCollisions(Func<RacerCollisionMode> get, Action<RacerCollisionMode> set) =>
            Choice("compare_arrows", "Racer collisions", "When racers can bump into each other", () => 3, () => (int)get(),
                i => (RacerCollisionMode)i switch
                {
                    RacerCollisionMode.Off => "Off",
                    RacerCollisionMode.PowerupStops => "Pass stopped racers",
                    _ => "On",
                }, i => set((RacerCollisionMode)i), i => CollisionTip((RacerCollisionMode)i));

        public Button Link(string icon, string label, string tip, string value, Action open)
        {
            var row = Row(icon, label, tip);
            row.AddToClassList(SettingChoice.LinkClass);
            var button = ValueButton();
            row.Add(button);
            row.SetText("setting-value-label", value);
            button.clicked += () =>
            {
                click?.Invoke();
                open();
            };
            return button;
        }

        public Button Switch(string icon, string label, string tip, Func<bool> get, Action<bool> set)
        {
            var row = Row(icon, label, tip);
            var button = new Button();
            button.AddToClassList("mhk-switch");
            var knob = new VisualElement { pickingMode = PickingMode.Ignore };
            knob.AddToClassList("switch-knob");
            button.Add(knob);
            button.EnableInClassList("on", get());
            button.clicked += () =>
            {
                click?.Invoke();
                set(!get());
                button.EnableInClassList("on", get());
                Changed?.Invoke();
            };
            row.Add(button);
            return button;
        }

        /// <summary>
        /// <paramref name="zeroText"/> is shown for 0. <paramref name="range"/> replaces the default range hint.
        /// </summary>
        public VisualElement Number(string icon, string label, string tip, int min, int max, Func<int> get, Action<int> set,
            string zeroText = null, string range = null)
        {
            var row = Row(icon, label, tip);
            BindNumber(row, min, max, get, set, zeroText, range);
            return row;
        }

        /// <summary>Replaces the number input of a row, for example when its range changed.</summary>
        public NumberInput BindNumber(VisualElement row, int min, int max, Func<int> get, Action<int> set, string zeroText = null,
            string range = null)
        {
            row.Q(className: "number-input")?.RemoveFromHierarchy();
            var box = new VisualElement();
            box.AddToClassList("number-input");
            var hint = new Label { name = "number-hint" };
            hint.AddToClassList("number-hint");
            var field = new TextField { name = "number-field" };
            field.AddToClassList("acc-input");
            field.AddToClassList("number-field");
            box.Add(hint);
            box.Add(StepButton("number-minus", "remove"));
            box.Add(field);
            box.Add(StepButton("number-plus", "add"));
            row.Add(box);
            return NumberInput.Bind(box, min, max, get, v =>
            {
                set(v);
                Changed?.Invoke();
            }, range ?? rangeFormat, click, zeroText);
        }

        /// <summary>
        /// Finds the target of Up and Down so they move row by row. Null for other moves and past the last row.
        /// </summary>
        public VisualElement Route(VisualElement from, NavigationMoveEvent.Direction d)
        {
            if (d is not (NavigationMoveEvent.Direction.Up or NavigationMoveEvent.Direction.Down)) return null;
            var row = RowOf(from);
            if (row == null) return null;
            var step = d == NavigationMoveEvent.Direction.Down ? 1 : -1;
            for (var i = Container.IndexOf(row) + step; i >= 0 && i < Container.childCount; i += step)
            {
                var target = FirstControl(Container[i]);
                if (target != null) return target;
            }
            return null;
        }

        /// <summary>Null outside the rows.</summary>
        public VisualElement RowOf(VisualElement v)
        {
            while (v != null && v.parent != Container) v = v.parent;
            return v;
        }

        /// <summary>Null when no control in the row can take the focus.</summary>
        public static VisualElement FirstControl(VisualElement row) => row.Query<Button>().Where(OnlineUi.CanFocus).First();

        static VisualElement Icon(string icon)
        {
            var i = new VisualElement { pickingMode = PickingMode.Ignore };
            i.AddToClassList("icon");
            i.AddToClassList("rule-icon");
            i.AddToClassList("i-" + icon);
            return i;
        }

        static Button ValueButton()
        {
            var button = new Button();
            button.AddToClassList("mhk-button");
            button.AddToClassList("small");
            button.AddToClassList("setting-value");
            button.Add(Arrow("setting-prev", "chevron_left"));
            var value = new Label { name = "setting-value-label", pickingMode = PickingMode.Ignore };
            value.AddToClassList("button-label");
            button.Add(value);
            button.Add(Arrow("setting-next", "chevron_right"));
            return button;
        }

        static VisualElement Arrow(string name, string icon)
        {
            var arrow = new VisualElement { name = name };
            arrow.AddToClassList("setting-arrow");
            arrow.AddToClassList(name);
            var i = new VisualElement { pickingMode = PickingMode.Ignore };
            i.AddToClassList("icon");
            i.AddToClassList("i-" + icon);
            arrow.Add(i);
            return arrow;
        }

        static Button StepButton(string name, string icon)
        {
            var b = new Button { name = name };
            b.AddToClassList("mhk-button");
            b.AddToClassList("small");
            b.AddToClassList("secondary");
            b.AddToClassList("icon-only");
            b.AddToClassList("number-step");
            var i = new VisualElement { pickingMode = PickingMode.Ignore };
            i.AddToClassList("icon");
            i.AddToClassList("i-" + icon);
            b.Add(i);
            return b;
        }
    }
}
