using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MHK.Core;
using MHK.Modding;
using MHK.Race;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// The championship standings page (Race/Templates/Standings.uxml, one StandingRow.uxml per racer). The results show
    /// it as the second step after a cup race or an online set race, the pause menu before the cup race under way. It
    /// lists every racer by total points with the rank badge, the points of the last race and the places won or lost by
    /// it. The champion celebrates beside the final cup table. The screens fill it when they bind and call
    /// <see cref="Show"/> when it opens.
    /// </summary>
    [Serializable]
    public sealed class StandingsTable
    {
        [SerializeField, Tooltip("One standings row (Race/Templates/StandingRow.uxml).")]
        VisualTreeAsset rowTemplate;

        [Header("Texts")]
        [SerializeField, Tooltip("Page title during the championship or set, and after its last race.")]
        string titleText = "Standings", finalTitleText = "Final standings";
        [SerializeField, Tooltip("Info line after a cup race ({0} = race number, {1} = races in the cup). The cup name and the race's track with its variant are appended.")]
        string afterRaceFormat = "After race {0} of {1}";
        [SerializeField, Tooltip("Info line in the pause menu ({0} = number of the race under way, {1} = races in the cup). The cup name and the race's track with its variant are appended.")]
        string beforeRaceFormat = "Before race {0} of {1}";
        [SerializeField, Tooltip("Info line after an online set race ({0} = race number, {1} = races in the set).")]
        string afterSetRaceFormat = "Online set | After race {0} of {1}";
        [SerializeField, Tooltip("Caption of the champion plate after the last cup race, and its points line ({0} = points).")]
        string championCaptionText = "Champion", championPointsFormat = "{0} points";
        [SerializeField, Tooltip("Tooltips of the movement column: places won, places lost ({0} = places), the same place.")]
        string upTipFormat = "Up {0} since before the race", downTipFormat = "Down {0} since before the race",
            sameTip = "Same place as before the race";

        [Header("Timing (seconds)")]
        [SerializeField, Tooltip("Delay before the first row enters when the page opens.")]
        float rowsFirstDelay = 0.08f;
        [SerializeField, Tooltip("Delay between two rows.")]
        float rowsStep = 0.06f;
        [SerializeField, Min(1), Tooltip("Number of rows that enter in sequence. The rest enter with the last one.")]
        int staggeredRows = 10;
        [SerializeField, Tooltip("Champion plate, after the last row started entering.")]
        float championDelay = 0.15f;

        const float WinnerSpinDegreesPerSecond = 30f;
        const float ChampionPopScale = 1.25f;
        const int ChampionPopMs = 520;
        static readonly string[] MedalClasses = { "gold", "silver", "bronze" };
        static readonly string[] MoveClasses = { "up", "down", "same" };

        internal RacerSetup Champion { get; private set; }

        sealed class Line
        {
            public RacerSetup racer;
            public string name, characterId, kartId;
            public bool isHuman;
            public int points, gained, rank, move;
        }

        /// <summary>
        /// Fills <paramref name="page"/> with the standings after the cup race of <paramref name="results"/> (points
        /// already awarded) and returns the page title and info line (the results screen shows both in its header). The
        /// places moved show from the second race on, the champion after the last race.
        /// </summary>
        public (string title, string[] info) FillAfterCupRace(VisualElement page, GameSession session, IReadOnlyList<RaceResult> results, UnityEngine.Object context)
        {
            var gained = new Dictionary<RacerSetup, int>();
            foreach (var result in results)
                if (result.racer != null) gained[result.racer] = result.pointsGained;
            int Gained(RacerSetup racer) => gained.TryGetValue(racer, out var points) ? points : 0;
            var placeBefore = new Dictionary<RacerSetup, int>();
            foreach (var racer in session.racers.OrderByDescending(r => r.points - Gained(r))) placeBefore[racer] = placeBefore.Count + 1;
            var lines = session.Standings().Select((s, i) =>
            {
                var line = OfRacer(s, i + 1);
                line.gained = Gained(s);
                line.move = placeBefore[s] - line.rank;
                return line;
            }).ToList();
            var final = !session.HasNextRace;
            var info = CupInfo(session, afterRaceFormat);
            Fill(page, context, null, lines, true, session.raceIndex > 0, final);
            return (final ? finalTitleText : titleText, info);
        }

        /// <summary>Fills <paramref name="page"/> with the standings before the cup race under way (pause menu) and returns the page title.</summary>
        public string FillBeforeCupRace(VisualElement page, GameSession session, UnityEngine.Object context)
        {
            var lines = session.Standings().Select((s, i) => OfRacer(s, i + 1)).ToList();
            Fill(page, context, CupInfo(session, beforeRaceFormat), lines, false, false, false);
            return titleText;
        }

        /// <summary>
        /// Fills <paramref name="page"/> with the set standings after online set race <paramref name="setRace"/> of
        /// <paramref name="setSize"/> from the server's rows (set points of the racers of this race) and returns the
        /// page title and info line. Racers with the same points share their place, because the server breaks ties by
        /// who joined first and the race does not know that. The set winner is the lobby's to announce.
        /// </summary>
        public (string title, string[] info) FillAfterSetRace(VisualElement page, IReadOnlyList<RaceResult> results, int setRace, int setSize, UnityEngine.Object context)
        {
            var lines = results.Select(r => new Line
            {
                name = r.name, characterId = r.characterId, kartId = r.kartId, isHuman = r.isHuman,
                points = r.totalPoints, gained = r.pointsGained,
            }).ToList();
            var before = SharedRanks(lines.Select(l => l.points - l.gained).ToList());
            var after = SharedRanks(lines.Select(l => l.points).ToList());
            for (var i = 0; i < lines.Count; i++)
            {
                lines[i].rank = after[i];
                lines[i].move = before[i] - after[i];
            }
            // Tied racers keep this race's order.
            lines = lines.OrderBy(l => l.rank).ToList();
            var info = InfoChips.FormatParts(afterSetRaceFormat, setRace, setSize);
            Fill(page, context, null, lines, true, setRace > 1, false);
            return (setRace >= setSize ? finalTitleText : titleText, info);
        }

        /// <summary>
        /// The filled page was just made visible. Its rows enter one after another, then the champion plate (after the
        /// last cup race) pops in.
        /// </summary>
        public void Show(VisualElement page)
        {
            var rows = page.Q<VisualElement>("standings-rows");
            if (rows == null) return;
            UiAnim.Stagger(rows, rowsStep, rowsFirstDelay, "from-left", staggeredRows);
            var champion = page.Q<VisualElement>("standings-champion");
            if (champion == null || champion.style.display != DisplayStyle.Flex) return;
            var delay = UiAnim.Ms(rowsFirstDelay) + UiAnim.Ms(rowsStep) * Mathf.Min(rows.childCount, staggeredRows) + UiAnim.Ms(championDelay);
            UiAnim.AnimateIn(champion, delay, "pop");
            var name = champion.Q<Label>("standings-champion-label");
            if (name != null) name.schedule.Execute(() => UiAnim.Pop(name, ChampionPopScale, ChampionPopMs)).ExecuteLater(delay);
        }

        static string[] CupInfo(GameSession session, string format)
        {
            var parts = new List<string>(InfoChips.FormatParts(format, session.raceIndex + 1, session.trackIds.Count));
            var cup = GameRoot.Instance.Content.Get<CupDefinition>(session.cupId);
            if (cup != null) parts.Add(cup.DisplayName);
            var track = GameRoot.Instance.Content.Get<TrackDefinition>(session.CurrentTrackId);
            if (track != null)
            {
                parts.Add(track.DisplayName);
                parts.AddRange(InfoChips.VariantLabels(TrackVariants.Resolve(track, session.CurrentVariantKey)));
            }
            return parts.ToArray();
        }

        /// <summary>
        /// Shows <paramref name="rank"/> on the badge. A <paramref name="medal"/> of 1 to 3 colours the badge and
        /// the row's edge. Only the <paramref name="winner"/> keeps the spinning burst.
        /// </summary>
        public static void SetRank(VisualElement row, int rank, int medal, bool winner)
        {
            var burst = row.Q<VisualElement>("burst");
            if (winner)
            {
                burst.SetVisible(true);
                UiAnim.Spin(burst, WinnerSpinDegreesPerSecond);
            }
            else burst.RemoveFromHierarchy();
            row.SetExclusiveClass(medal - 1, MedalClasses);
            row.Q<VisualElement>("badge").SetExclusiveClass(medal - 1, MedalClasses);
            row.SetText("badge-label", rank.ToString(CultureInfo.InvariantCulture));
        }

        static Line OfRacer(RacerSetup s, int rank) => new()
        {
            racer = s,
            name = string.IsNullOrEmpty(s.displayName) ? ContentDisplay.CharacterName(s.characterId) : s.displayName,
            characterId = s.characterId, kartId = s.kartId, isHuman = s.isHuman, points = s.points, rank = rank,
        };

        // Competition ranking (1, 2, 2, 4) by points, highest first.
        static int[] SharedRanks(IReadOnlyList<int> points)
        {
            var ranks = new int[points.Count];
            for (var i = 0; i < points.Count; i++)
            {
                ranks[i] = 1;
                for (var j = 0; j < points.Count; j++)
                    if (points[j] > points[i]) ranks[i]++;
            }
            return ranks;
        }

        void Fill(VisualElement page, UnityEngine.Object context, string[] info, List<Line> lines, bool showGain, bool showMove, bool final)
        {
            var panel = UiTree.Require<VisualElement>(page, "standings-panel", context);
            panel.EnableInClassList("no-gain", !showGain);
            panel.EnableInClassList("no-move", !showMove);
            // Results already show these chips in the header. Only Pause needs them on the scorecard.
            if (info != null) InfoChips.Set(panel.Q("standings-info"), info);
            var rows = UiTree.Require<VisualElement>(page, "standings-rows", context);
            rows.Clear();
            VisualElement me = null;
            foreach (var line in lines)
            {
                var row = UiTree.Spawn<VisualElement>(rowTemplate, rows);
                if (row == null) break;
                FillRow(row, line);
                if (line.isHuman) me ??= row;
            }
            if (me != null) UiTree.Require<ScrollView>(page, "standings-scroll", context).ScrollToWhenLaidOut(me);
            FillChampion(UiTree.Require<VisualElement>(page, "standings-champion", context), final && lines.Count > 0 ? lines[0] : null);
        }

        void FillChampion(VisualElement champion, Line winner)
        {
            Champion = winner?.racer;
            champion.SetVisible(winner != null);
            if (winner == null) return;
            champion.EnableInClassList("me", winner.isHuman);
            champion.SetText("standings-champion-caption", championCaptionText);
            champion.SetText("standings-champion-label", winner.name);
            champion.SetText("standings-champion-points", string.Format(CultureInfo.InvariantCulture, championPointsFormat, winner.points));
            ContentDisplay.SetDriver(champion, winner.characterId, winner.kartId);
            var kart = champion.Q("driver-kart");
            kart.SetVisible(kart.style.visibility == Visibility.Visible);
        }

        void FillRow(VisualElement row, Line line)
        {
            row.EnableInClassList("me", line.isHuman);
            row.EnableInClassList("leader", line.rank == 1);
            SetRank(row, line.rank, line.rank, false);
            row.SetText("name", line.name);
            ContentDisplay.SetDriver(row, line.characterId, line.kartId);
            var move = row.Q<VisualElement>("move");
            var places = Math.Abs(line.move);
            move.SetExclusiveClass(line.move > 0 ? 0 : line.move < 0 ? 1 : 2, MoveClasses);
            move.Q<VisualElement>("move-icon")?.SetIcon(line.move > 0 ? "arrow_upward" : line.move < 0 ? "arrow_downward" : "remove");
            move.SetText("move-label", places > 0 ? places.ToString(CultureInfo.InvariantCulture) : "");
            move.tooltip = line.move > 0 ? string.Format(upTipFormat, places) : line.move < 0 ? string.Format(downTipFormat, places) : sameTip;
            row.SetText("gain", "+" + line.gained.ToString(CultureInfo.InvariantCulture));
            row.SetText("total", line.points.ToString(CultureInfo.InvariantCulture));
        }
    }
}
