using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Number field of a setting row with minus and plus buttons. Numbers outside the range are clamped and other text is
    /// refused.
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

        public TextField Field => field;

        /// <summary>Call it after something else changed the value.</summary>
        public void Refresh() => Show(Mathf.Clamp(get(), min, max));

        /// <summary>
        /// Shows <paramref name="defaultValue"/> while the stored value is 0. Pass 0 when the default is not known.
        /// </summary>
        public void Refresh(int defaultValue)
        {
            this.defaultValue = defaultValue;
            Refresh();
        }

        /// <summary>
        /// <paramref name="rangeFormat"/> gets the minimum as {0} and the maximum as {1}. <paramref name="zeroText"/> is
        /// shown for 0.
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
            minus.clickable = new Clickable(() => Step(-1), RepeatDelayMs, RepeatIntervalMs);
            plus.clickable = new Clickable(() => Step(1), RepeatDelayMs, RepeatIntervalMs);
            field.RegisterValueChangedCallback(e => Commit(e.newValue));
            row.RegisterCallback<NavigationMoveEvent>(OnNavigate, TrickleDown.TrickleDown);
            Refresh();
        }

        /// <summary>Reaching the default value stores 0 again.</summary>
        public void Step(int delta)
        {
            var current = Displayed(get());
            if (delta > 0 && current >= max) return;
            Apply((int)Math.Clamp((long)current + delta, StepMin, max));
        }

        /// <summary>Typing 0 or the default value stores 0.</summary>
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
