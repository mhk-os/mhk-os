using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Whole-number setting of a row (Templates/NumberRow.uxml): − and + buttons (step 1, held down they repeat) around a
    /// text field. Left / Right anywhere in the input step the value too (held gamepad sticks and keys repeat), Up / Down
    /// leave the row. Typed text applies on Enter or when the field loses focus: a number outside the range is clamped, other
    /// text is refused (the old value returns), and either way the range hint flashes. Touch opens the number keypad. An
    /// optional zero text stands for 0 and may be typed too. A known default replaces 0 in the field and the step range.
    /// </summary>
    public sealed class NumberInput
    {
        const long RepeatDelayMs = 380, RepeatIntervalMs = 70, HintMs = 1800;
        const string LimitClass = "at-limit";
        const string WarnClass = "warn";

        readonly int min, max;
        readonly Func<int> get;
        readonly Action<int> set;
        readonly Action click;
        readonly Button minus, plus;
        readonly TextField field;
        readonly Label hint;
        readonly string zeroText;
        int defaultValue;
        IVisualElementScheduledItem hintTimer;

        int StepMin => defaultValue > 0 ? 1 : min;
        int Displayed(int value) => value == 0 ? defaultValue : value;

        /// <summary>The text field (focus it to type a value).</summary>
        public TextField Field => field;

        /// <summary>Shows the current value again (after something else changed it, or the getter reads another value now).</summary>
        public void Refresh() => Show(Mathf.Clamp(get(), min, max));

        /// <summary>Show a positive default for a stored zero, or pass 0 when the default is unknown. Does not change the setting.</summary>
        public void Refresh(int defaultValue)
        {
            this.defaultValue = defaultValue;
            Refresh();
        }

        /// <summary>
        /// Binds the number input of <paramref name="row"/> (number-minus, number-field, number-plus, number-hint) to the
        /// value <paramref name="get"/> / <paramref name="set"/> between <paramref name="min"/> and <paramref name="max"/>.
        /// <paramref name="rangeFormat"/> ({0} = min, {1} = max) is the hint and the field's tooltip, <paramref name="click"/>
        /// (optional) plays the menu click on every change, <paramref name="zeroText"/> (optional) is shown instead of 0.
        /// </summary>
        public static NumberInput Bind(VisualElement row, int min, int max, Func<int> get, Action<int> set, string rangeFormat, Action click = null,
            string zeroText = null) =>
            new(row, min, max, get, set, rangeFormat, click, zeroText);

        NumberInput(VisualElement row, int min, int max, Func<int> get, Action<int> set, string rangeFormat, Action click, string zeroText)
        {
            this.min = min;
            this.max = Mathf.Max(min, max);
            this.get = get;
            this.set = set;
            this.click = click;
            this.zeroText = string.IsNullOrEmpty(zeroText) ? null : zeroText;
            minus = row.Q<Button>("number-minus");
            plus = row.Q<Button>("number-plus");
            field = row.Q<TextField>("number-field");
            hint = row.Q<Label>("number-hint");
            var range = string.Format(CultureInfo.InvariantCulture, rangeFormat, min, this.max);
            hint.text = range;
            hint.RemoveFromClassList(WarnClass);
            field.tooltip = range;
            field.isDelayed = true;
            field.maxLength = Mathf.Max(this.max.ToString(CultureInfo.InvariantCulture).Length + 1, this.zeroText?.Length ?? 0);
            field.keyboardType = TouchScreenKeyboardType.NumberPad;
            // Repeating clickables: one step on press, then steps while held.
            minus.clickable = new Clickable(() => Step(-1), RepeatDelayMs, RepeatIntervalMs);
            plus.clickable = new Clickable(() => Step(1), RepeatDelayMs, RepeatIntervalMs);
            field.RegisterValueChangedCallback(e => Commit(e.newValue));
            row.RegisterCallback<NavigationMoveEvent>(OnNavigate, TrickleDown.TrickleDown);
            Refresh();
        }

        /// <summary>Step from the number on screen. Returning to the default restores the automatic setting.</summary>
        public void Step(int delta)
        {
            var current = Displayed(get());
            if (delta > 0 && current >= max) return;
            Apply((int)Math.Clamp((long)current + delta, StepMin, max));
        }

        /// <summary>Apply a typed value. Entering 0 restores the default even when an override has the same value.</summary>
        public void Commit(string text)
        {
            var t = text?.Trim() ?? "";
            var typed = 0;
            if (!(zeroText != null && string.Equals(t, zeroText, StringComparison.OrdinalIgnoreCase))
                && !int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out typed))
            {
                Show(get());
                FlashHint();
                return;
            }
            var reset = defaultValue > 0 && (typed == 0 || typed == defaultValue);
            var v = reset ? typed : Mathf.Clamp(typed, StepMin, max);
            if (v != typed) FlashHint();
            Apply(v);
        }

        void Apply(int value)
        {
            var stored = get();
            var next = value == defaultValue ? 0 : value;
            if (value != Displayed(stored) && next != stored)
            {
                click?.Invoke();
                set(next);
                stored = next;
            }
            Show(stored);
        }

        void Show(int stored)
        {
            var v = Displayed(stored);
            var text = v == 0 && zeroText != null ? zeroText : v.ToString(CultureInfo.InvariantCulture);
            if (text.Length > field.maxLength) field.maxLength = text.Length;
            field.SetValueWithoutNotify(text);
            minus.EnableInClassList(LimitClass, v <= StepMin);
            plus.EnableInClassList(LimitClass, v >= max);
        }

        void FlashHint()
        {
            hint.AddToClassList(WarnClass);
            hintTimer?.Pause();
            hintTimer = hint.schedule.Execute(() => hint.RemoveFromClassList(WarnClass));
            hintTimer.ExecuteLater(HintMs);
        }

        // Left / Right step the value wherever the focus is in the input (a typed value applies first).
        void OnNavigate(NavigationMoveEvent e)
        {
            var delta = e.direction switch
            {
                NavigationMoveEvent.Direction.Left => -1,
                NavigationMoveEvent.Direction.Right => 1,
                _ => 0,
            };
            if (delta == 0) return;
            if (e.target is VisualElement t && (t == field || field.Contains(t))) Commit(field.text);
            Step(delta);
            e.StopPropagation();
            (e.target as Focusable)?.focusController?.IgnoreEvent(e);
        }
    }
}
