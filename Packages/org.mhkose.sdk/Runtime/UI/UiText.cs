using System;
using System.Globalization;
using MHK.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Formats times, numbers and names for the UI.</summary>
    public static class UiText
    {
        public const string NoClock = "--:--.--";

        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <summary>Formats a time as "mm:ss.cc".</summary>
        public static string Clock(float seconds)
        {
            var centis = Centis(seconds);
            if (centis < 0) return NoClock;
            Span<char> text = stackalloc char[24];
            var n = WriteMinutesSeconds(text, centis / 6000, centis / 100 % 60);
            text[n] = '.';
            WriteTwoDigits(text.Slice(n + 1), centis % 100);
            return new string(text.Slice(0, n + 3));
        }

        /// <summary>Rounds to whole centiseconds. Returns -1 for negative or missing times.</summary>
        public static int Centis(float seconds) => seconds >= 0f ? Mathf.RoundToInt(seconds * 100f) : -1;

        /// <summary>Writes "mm:ss" and returns the number of characters written.</summary>
        public static int WriteMinutesSeconds(Span<char> destination, int minutes, int seconds)
        {
            minutes.TryFormat(destination, out var n, "00", Invariant);
            destination[n] = ':';
            WriteTwoDigits(destination.Slice(n + 1), seconds);
            return n + 3;
        }

        /// <summary>Writes a value from 0 to 99.</summary>
        public static void WriteTwoDigits(Span<char> destination, int value)
        {
            destination[0] = (char)('0' + value / 10 % 10);
            destination[1] = (char)('0' + value % 10);
        }

        /// <summary>Shows "mm:ss" without allocating. Rounds down.</summary>
        public static void SetMinutesSeconds(this TextElement label, float seconds)
        {
            var whole = Mathf.Max(0, Mathf.FloorToInt(seconds));
            Span<char> text = stackalloc char[16];
            label.SetText(text.Slice(0, WriteMinutesSeconds(text, whole / 60, whole % 60)));
        }

        /// <summary>Shows a text such as "x3" without allocating.</summary>
        public static void SetPrefixedNumber(this TextElement label, char prefix, int value)
        {
            Span<char> text = stackalloc char[12];
            text[0] = prefix;
            value.TryFormat(text.Slice(1), out var n, default, Invariant);
            label.SetText(text.Slice(0, n + 1));
        }

        /// <summary>Shows a text such as "2/3" without allocating.</summary>
        public static void SetRatio(this TextElement label, int value, int total)
        {
            Span<char> text = stackalloc char[24];
            value.TryFormat(text, out var n, default, Invariant);
            text[n] = '/';
            total.TryFormat(text.Slice(n + 1), out var m, default, Invariant);
            label.SetText(text.Slice(0, n + 1 + m));
        }

        /// <summary>Two decimals with a sign, for example "+1.05".</summary>
        public static string SignedSeconds(float seconds) =>
            (seconds < 0f ? "-" : "+") + Mathf.Abs(seconds).ToString("0.00", Invariant);

        public static string OrdinalSuffix(int n)
        {
            var lastTwo = n % 100;
            if (lastTwo >= 11 && lastTwo <= 13) return "th";
            return (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        }

        public static string Ordinal(int n) => n.ToString(Invariant) + OrdinalSuffix(n);

        /// <summary>At most one decimal, for example "3.8 %".</summary>
        public static string Percent(float percent) => percent.ToString("0.#", Invariant) + " %";

        /// <summary>Title of the pack with this id.</summary>
        public static string GameName(string id)
        {
            if (string.IsNullOrEmpty(id)) return "Mod";
            var root = GameRoot.Instance;
            if (root != null && root.Content != null)
                foreach (var p in root.Content.Packs)
                    if (string.Equals(p.packId, id, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(p.title))
                        return p.title;
            return id;
        }

        /// <summary>
        /// <paramref name="format"/> gets the frame rate as {0}. A rate of 0 returns <paramref name="unlimited"/>.
        /// </summary>
        public static string Fps(int fps, string format, string unlimited) => fps > 0 ? string.Format(format, fps) : unlimited;
    }
}
