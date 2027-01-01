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
    /// <summary>The standings page of a championship or an online set, used by the results and the pause menu.</summary>
    [Serializable]
    public sealed class StandingsTable
    {
        [SerializeField, Tooltip("Row of the standings (Race/Templates/StandingRow.uxml).")]
        VisualTreeAsset rowTemplate;

        [Header("Texts")]
        [SerializeField, Tooltip("Page title during the championship or set, and its title after the last race.")]
        string titleText = "Standings", finalTitleText = "Final standings";
        [SerializeField, Tooltip("Info line after a cup race. {0} is the race number and {1} the number of races in the cup. The cup and track names are added after it.")]
        string afterRaceFormat = "After race {0} of {1}";
        [SerializeField, Tooltip("Info line in the pause menu. {0} is the number of the current race and {1} the number of races in the cup. The cup and track names are added after it.")]
        string beforeRaceFormat = "Before race {0} of {1}";
        [SerializeField, Tooltip("Info line after an online set race. {0} is the race number and {1} the number of races in the set.")]
        string afterSetRaceFormat = "Online set | After race {0} of {1}";
        [SerializeField, Tooltip("Caption of the champion plate after the last cup race and its points line. {0} is the points.")]
        string championCaptionText = "Champion", championPointsFormat = "{0} points";
        [SerializeField, Tooltip("Tooltips for places won, places lost and an unchanged place. {0} is the number of places.")]
        string upTipFormat = "Up {0} since before the race", downTipFormat = "Down {0} since before the race",
            sameTip = "Same place as before the race";

        [Header("Timing (seconds)")]
        [SerializeField, Tooltip("Delay before the first row enters when the page opens.")]
        float rowsFirstDelay = 0.08f;
        [SerializeField, Tooltip("Delay between two rows.")]
        float rowsStep = 0.06f;
        [SerializeField, Min(1), Tooltip("Number of rows that enter in sequence. The rest enter with the last one.")]
        int staggeredRows = 10;
        [SerializeField, Tooltip("Delay between the last row entering and the champion plate.")]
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
        /// Call it after the points of the race were awarded. Returns the page title and the parts of the info line.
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

        /// <summary>Fills the page for the pause menu and returns the title.</summary>
        public string FillBeforeCupRace(VisualElement page, GameSession session, UnityEngine.Object context)
        {
            var lines = session.Standings().Select((s, i) => OfRacer(s, i + 1)).ToList();
            Fill(page, context, CupInfo(session, beforeRaceFormat), lines, false, false, false);
            return titleText;
        }

        /// <summary>
        /// Racers with equal points share a place, because only the server knows who joined first. Returns the page title
        /// and the parts of the info line.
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
            lines = lines.OrderBy(l => l.rank).ToList();
            var info = InfoChips.FormatParts(afterSetRaceFormat, setRace, setSize);
            Fill(page, context, null, lines, true, setRace > 1, false);
            return (setRace >= setSize ? finalTitleText : titleText, info);
        }

        /// <summary>Call it when the filled page becomes visible. Plays the entry animations.</summary>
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

        /// <summary>A <paramref name="medal"/> of 1 to 3 colours the badge and the row's edge.</summary>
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
