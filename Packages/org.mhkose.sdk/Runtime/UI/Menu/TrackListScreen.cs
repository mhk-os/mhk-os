using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using MHK.Core;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Page to put together a list of tracks, for example for a custom championship. A track may be in it more than once.
    /// </summary>
    public class TrackListScreen : MenuScreen
    {
        public const int MaxTracks = GameSession.MaxCustomTracks;

        [SerializeField, Tooltip("Row of a track (Templates/TrackListRow.uxml).")]
        VisualTreeAsset rowTemplate;
        [SerializeField, Tooltip("Row of a track option (Templates/SettingRow.uxml).")]
        VisualTreeAsset settingRowTemplate;
        [SerializeField, Tooltip("Page title when no other is given.")]
        string defaultTitle = "Custom championship";
        [SerializeField, Tooltip("Confirm button text when no other is given.")]
        string defaultConfirmText = "Next";
        [SerializeField, Tooltip("Number of races. {0} is the current count and {1} the most.")]
        string countFormat = "{0} / {1} races";
        [SerializeField, Tooltip("Tooltip of the add buttons while the list is full. {0} is the most races.")]
        string fullTipFormat = "At most {0} races";
        [SerializeField, Tooltip("Tooltip of the confirm button while the list is empty.")]
        string emptyTip = "Add at least one track";
        [SerializeField, Tooltip("Question before the list is cleared.")]
        string clearQuestion = "Remove every race from the list?";
        [SerializeField, Tooltip("Confirm button of that question.")]
        string clearConfirm = "Clear";

        [Header("Race settings")]
        [SerializeField, Tooltip("Heading of the selected race's settings. {0} is the race number and {1} the track.")]
        string raceFormat = "Race {0} · {1}";
        [SerializeField, Tooltip("Value of a track option that is picked at random when the championship starts.")]
        string randomText = "Random";
        [SerializeField, Tooltip("Range of the laps. {1} is the most.")]
        string lapsRangeFormat = "1 to {1}";
        [SerializeField, Tooltip("Tooltip of the Laps row. {0} is the track's own number of laps.")]
        string lapsTipFormat = "Enter 0 to use the track default ({0}).";
        [SerializeField, Tooltip("Text for several laps. {0} is the number of laps.")]
        string lapsFormat = "{0} laps";
        [SerializeField, Tooltip("Text for a single lap.")]
        string oneLapText = "1 lap";
        [SerializeField, Tooltip("Line in the tooltip of a race. {0} is the track option and {1} its value.")]
        string tipLineFormat = "{0}: {1}";

        const string WarnClass = "warn";
        const string SetupsClass = "tl-setups";
        const string SelectedClass = "selected";
        const long WarnMs = 1500;

        readonly List<TrackDefinition> races = new();
        readonly List<CustomRaceSetup> setups = new();
        Func<TrackDefinition, bool> allowed;
        Action<List<string>, List<CustomRaceSetup>> onConfirm, onChanged;
        string title, confirmText;
        bool editSetups;
        CustomRaceSetup selected;
        VisualElement libraryList, raceList, setupRows;
        ScrollView raceScroll;
        Label count;
        Button confirm, clear;
        TrackVariantRows variantRows;
        NumberInput lapsInput;
        IVisualElementScheduledItem warnTimer;

        /// <summary>
        /// <paramref name="allowed"/> filters the tracks, and null accepts every race track. <paramref name="onConfirm"/>
        /// gets the finished list, <paramref name="onChanged"/> runs after every edit.
        /// </summary>
        public void Open(IEnumerable<string> trackIds, Func<TrackDefinition, bool> allowed, Action<List<string>> onConfirm,
            Action<List<string>> onChanged = null, string title = null, string confirmText = null) =>
            OpenEditor(trackIds, null, false, allowed, (ids, _) => onConfirm?.Invoke(ids),
                onChanged != null ? (ids, _) => onChanged(ids) : null, title, confirmText);

        /// <summary>
        /// Like <see cref="Open"/> but with settings for each race, in the order of the tracks. A race without settings gets
        /// random options and the track's laps.
        /// </summary>
        public void OpenWithSetups(IEnumerable<string> trackIds, IReadOnlyList<CustomRaceSetup> raceSetups, Func<TrackDefinition, bool> allowed,
            Action<List<string>, List<CustomRaceSetup>> onConfirm, Action<List<string>, List<CustomRaceSetup>> onChanged = null,
            string title = null, string confirmText = null) =>
            OpenEditor(trackIds, raceSetups, true, allowed, onConfirm, onChanged, title, confirmText);

        void OpenEditor(IEnumerable<string> trackIds, IReadOnlyList<CustomRaceSetup> raceSetups, bool withSetups,
            Func<TrackDefinition, bool> allowed, Action<List<string>, List<CustomRaceSetup>> onConfirm,
            Action<List<string>, List<CustomRaceSetup>> onChanged, string title, string confirmText)
        {
            this.allowed = allowed ?? IsRaceTrack;
            this.onConfirm = onConfirm;
            this.onChanged = onChanged;
            this.title = string.IsNullOrEmpty(title) ? defaultTitle : title;
            this.confirmText = string.IsNullOrEmpty(confirmText) ? defaultConfirmText : confirmText;
            editSetups = withSetups;
            races.Clear();
            setups.Clear();
            if (trackIds != null)
            {
                var index = 0;
                foreach (var id in trackIds)
                {
                    var t = Content.Get<TrackDefinition>(id);
                    var setup = raceSetups != null && index < raceSetups.Count ? raceSetups[index] : null;
                    index++;
                    if (t == null || !this.allowed(t) || races.Count >= MaxTracks) continue;
                    races.Add(t);
                    setups.Add(setup != null ? setup.Clone() : new CustomRaceSetup());
                }
            }
            selected = setups.Count > 0 ? setups[0] : null;
            Flow.Show(this);
        }

        public List<string> TrackIds => races.Select(t => t.Id).ToList();

        /// <summary>Copies in race order.</summary>
        public List<CustomRaceSetup> Setups => setups.Select(s => s.Clone()).ToList();

        protected override void Bind()
        {
            Q<Label>("title").text = title;
            allowed ??= IsRaceTrack;
            Q<VisualElement>("main").EnableInClassList(SetupsClass, editSetups);
            libraryList = Q<VisualElement>("library-list");
            raceList = Q<VisualElement>("race-list");
            raceScroll = Q<ScrollView>("race-scroll");
            count = Q<Label>("race-count");
            count.RemoveFromClassList(WarnClass);
            clear = OnClick("clear", AskClear, false);
            confirm = OnClick("confirm", () => onConfirm?.Invoke(TrackIds, Setups));
            confirm.SetText("confirm-label", confirmText);
            OnlineUi.Spatial(Root);
            ScrollFocusedRowIntoView(Q<ScrollView>("library-scroll"), libraryList);
            ScrollFocusedRowIntoView(raceScroll, raceList);
            DragReorder.Attach(raceList, "tl-drag", Move, raceScroll);
            if (editSetups) BindSetupPanel();
            var first = FillLibrary();
            FillRaces(-1, null);
            FocusTarget = first ?? confirm;
        }

        protected override void Unbind()
        {
            base.Unbind();
            warnTimer?.Pause();
            warnTimer = null;
            variantRows = null;
            lapsInput = null;
        }

        static bool IsRaceTrack(TrackDefinition t) => t.HostsRaces;

        Button FillLibrary()
        {
            libraryList.Clear();
            var tracks = Content.All<TrackDefinition>().Where(allowed).ToList();
            var games = tracks.Select(t => t.SourceGame).Distinct().ToList();
            Button first = null;
            foreach (var game in games)
            {
                var heading = new Label(UiText.GameName(game));
                heading.AddToClassList("tl-group");
                libraryList.Add(heading);
                foreach (var t in tracks)
                {
                    if (t.SourceGame != game) continue;
                    var row = SpawnRow(libraryList, t);
                    if (row == null) break;
                    var main = row.Q<Button>("tl-main");
                    main.clicked += () => Add(t);
                    row.Q<Button>("tl-add").clicked += () => Add(t);
                    first ??= main;
                }
            }
            SetVisible("library-empty", first == null);
            return first;
        }

        void FillRaces(int focusIndex, string focusName)
        {
            raceList.Clear();
            Focusable focus = null;
            for (var i = 0; i < races.Count; i++)
            {
                var row = SpawnRow(raceList, races[i]);
                if (row == null) break;
                row.SetText("tl-number", (i + 1).ToString(CultureInfo.InvariantCulture));
                var main = row.Q<Button>("tl-main");
                var index = i;
                if (editSetups)
                {
                    main.clicked += () => EditSetup(index);
                    row.EnableInClassList(SelectedClass, setups[i] == selected);
                    ShowSummary(row, i);
                }
                else
                {
                    main.focusable = false;
                    main.pickingMode = PickingMode.Ignore;
                }
                var remove = row.Q<Button>("tl-remove");
                remove.clicked += () => Remove(index);
                row.Q("tl-drag").SetEnabled(races.Count > 1);
                if (focusName != null && index == Mathf.Clamp(focusIndex, 0, races.Count - 1)) focus = row.Q(focusName);
            }
            raceScroll.SetVisible(races.Count > 0);
            SetVisible("race-empty", races.Count == 0);
            ShowState();
            if (editSetups) ShowSetup();
            if (focus != null) FocusLater(focus as VisualElement);
        }

        VisualElement SpawnRow(VisualElement list, TrackDefinition t)
        {
            var row = UiTree.Spawn<VisualElement>(rowTemplate, list);
            if (row == null) return null;
            row.Q("tl-image").SetImage(t.Picture);
            row.SetText("tl-name", t.DisplayName);
            row.SetText("tl-game", UiText.GameName(t.SourceGame));
            return row;
        }

        void ShowState()
        {
            var full = races.Count >= MaxTracks;
            count.text = string.Format(CultureInfo.InvariantCulture, countFormat, races.Count, MaxTracks);
            var fullTip = full ? string.Format(CultureInfo.InvariantCulture, fullTipFormat, MaxTracks) : null;
            libraryList.Query<Button>("tl-add").ForEach(b =>
            {
                b.SetEnabled(!full);
                b.tooltip = fullTip ?? "";
            });
            clear.SetEnabled(races.Count > 0);
            confirm.SetEnabled(races.Count > 0);
            confirm.tooltip = races.Count > 0 ? "" : emptyTip;
        }

        void Add(TrackDefinition t)
        {
            if (races.Count >= MaxTracks)
            {
                WarnCount();
                return;
            }
            Click();
            races.Add(t);
            setups.Add(new CustomRaceSetup());
            selected = setups[^1];
            FillRaces(-1, null);
            raceScroll.schedule.Execute(() => raceScroll.scrollOffset = new Vector2(0f, float.MaxValue));
            Changed();
        }

        void Remove(int index)
        {
            if (index < 0 || index >= races.Count) return;
            Click();
            var wasSelected = setups[index] == selected;
            races.RemoveAt(index);
            setups.RemoveAt(index);
            if (wasSelected) selected = setups.Count > 0 ? setups[Mathf.Min(index, setups.Count - 1)] : null;
            FillRaces(index, "tl-remove");
            if (races.Count == 0) FocusLater(libraryList.Q<Button>("tl-main"));
            Changed();
        }

        void Move(int from, int to)
        {
            var t = races[from];
            races.RemoveAt(from);
            races.Insert(to, t);
            var setup = setups[from];
            setups.RemoveAt(from);
            setups.Insert(to, setup);
            FillRaces(to, null);
            Changed();
        }

        void AskClear()
        {
            Click();
            ConfirmPrompt.Show(clear, clearQuestion, clearConfirm, () =>
            {
                races.Clear();
                setups.Clear();
                selected = null;
                FillRaces(-1, null);
                FocusLater(libraryList.Q<Button>("tl-main"));
                Changed();
            });
        }

        void Changed() => onChanged?.Invoke(TrackIds, Setups);

        void WarnCount()
        {
            count.AddToClassList(WarnClass);
            warnTimer?.Pause();
            warnTimer = count.schedule.Execute(() => count.RemoveFromClassList(WarnClass));
            warnTimer.ExecuteLater(WarnMs);
        }

        static void ScrollFocusedRowIntoView(ScrollView scroll, VisualElement list) =>
            list.RegisterCallback<FocusInEvent>(e =>
            {
                var row = RowOf(list, e.target as VisualElement);
                if (row != null) scroll.ScrollTo(row);
            });

        static VisualElement RowOf(VisualElement list, VisualElement v)
        {
            while (v != null && v.parent != list) v = v.parent;
            return v;
        }

        void BindSetupPanel()
        {
            setupRows = Q<VisualElement>("setup-rows");
            setupRows.Clear();
            variantRows = new TrackVariantRows(setupRows, Root, settingRowTemplate, Click);
            variantRows.SetupChanged += _ => SetupEdited();
            lapsInput = NumberInput.Bind(Q<VisualElement>("setup-laps"), 0, CustomRaceSetup.MaxLaps,
                () => selected != null ? Mathf.Clamp(selected.laps, 0, CustomRaceSetup.MaxLaps) : 0, v =>
                {
                    if (selected == null) return;
                    selected.laps = v;
                    SetupEdited();
                }, lapsRangeFormat, Click);
            raceList.RegisterCallback<FocusInEvent>(e =>
            {
                var row = RowOf(raceList, e.target as VisualElement);
                if (row != null) Select(raceList.IndexOf(row));
            });
            Q<VisualElement>("setup-panel").RegisterCallback<NavigationCancelEvent>(e =>
            {
                var index = setups.IndexOf(selected);
                if (index < 0 || index >= raceList.childCount) return;
                raceList[index].Q<Button>("tl-main")?.Focus();
                e.StopPropagation();
            });
        }

        void EditSetup(int index)
        {
            Select(index);
            FocusLater((VisualElement)variantRows.FirstButton ?? lapsInput.Field);
        }

        void Select(int index)
        {
            if (index < 0 || index >= setups.Count || setups[index] == selected) return;
            selected = setups[index];
            for (var i = 0; i < raceList.childCount; i++) raceList[i].EnableInClassList(SelectedClass, i == index);
            ShowSetup();
        }

        void ShowSetup()
        {
            var index = setups.IndexOf(selected);
            var has = index >= 0;
            SetVisible("setup-race", has);
            SetVisible("setup-scroll", has);
            SetVisible("setup-empty", !has);
            if (!has)
            {
                variantRows.Clear();
                return;
            }
            InfoChips.SetFormat(Q<Label>("setup-race"), raceFormat, index + 1, races[index].DisplayName);
            variantRows.ShowSetup(races[index], selected, randomText);
            lapsInput.Refresh(races[index].defaultLaps);
            Q<VisualElement>("setup-laps").tooltip = string.Format(CultureInfo.InvariantCulture, lapsTipFormat, races[index].defaultLaps);
        }

        void SetupEdited()
        {
            var index = setups.IndexOf(selected);
            if (index >= 0 && index < raceList.childCount) ShowSummary(raceList[index], index);
            Changed();
        }

        string LapsText(int laps) => laps == 1 ? oneLapText : string.Format(CultureInfo.InvariantCulture, lapsFormat, laps);

        void ShowSummary(VisualElement row, int index)
        {
            var setup = setups[index];
            var track = races[index];
            var parts = new List<string>();
            var tip = new StringBuilder();
            var random = false;
            var set = TrackVariants.Of(track);
            if (set != null)
                foreach (var modifier in set.Modifiers)
                {
                    if (!modifier.IsChoice) continue;
                    var pick = setup.PickOf(modifier);
                    var value = pick >= 0 ? modifier.Options[pick].DisplayName : randomText;
                    if (pick >= 0) parts.Add(value);
                    else random = true;
                    if (tip.Length > 0) tip.Append('\n');
                    tip.AppendFormat(CultureInfo.InvariantCulture, tipLineFormat, modifier.DisplayName, value);
                }
            if (random) parts.Add(randomText);
            parts.Add(LapsText(setup.laps > 0 ? setup.laps : track.defaultLaps));
            InfoChips.Set(row.Q<Label>("tl-setup"), parts.ToArray());
            var main = row.Q("tl-main");
            if (main != null) main.tooltip = tip.ToString();
        }
    }
}
