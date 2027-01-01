using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using MHK.Powerups;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Page with the race settings before the start. Shows only the rows that apply to the mode.</summary>
    public class RaceSettingsScreen : MenuScreen
    {
        [SerializeField, Tooltip("Tooltip of the Laps row. {0} is the track's own number of laps.")]
        string lapsTipFormat = "Enter 0 to use the track default ({0}).";
        [SerializeField, Tooltip("Powerups value with every item enabled.")]
        string standardText = "Standard";
        [SerializeField, Tooltip("Powerups value with the player's own selection.")]
        string customText = "Custom";
        [SerializeField, Tooltip("Powerups value when no enabled item can appear in the mode.")]
        string offText = "Off";
        [SerializeField, Tooltip("Laps values of a time trial for one lap and for the track's own count. {0} is the number of laps.")]
        string oneLapText = "1 lap", lapsFormat = "{0} laps";
        [SerializeField, Tooltip("Range of the opponents. {0} is the fewest and {1} the most.")]
        string opponentsRangeFormat = "{0} to {1}";
        [SerializeField, Tooltip("Range of the laps. {1} is the most.")]
        string lapsRangeFormat = "1 to {1}";
        [SerializeField, Tooltip("Row of a track option (Templates/SettingRow.uxml).")]
        VisualTreeAsset settingRowTemplate;

        const int MaxLaps = CustomRaceSetup.MaxLaps;
        const long FirstRowMs = 120, RowStepMs = 50;

        readonly List<PowerupOdds> odds = new();

        Action start;
        string what;
        Texture2D image;
        RuleRows rules;

        /// <summary><paramref name="what"/> is the name of the track or cup.</summary>
        public void Open(Action start, string what, Texture2D image)
        {
            this.start = start;
            this.what = what;
            this.image = image;
            Selection.RememberRace(Settings);
            Flow.Show(this);
        }

        protected override void Bind()
        {
            var s = Selection;
            Q<Label>("info-mode").text = s.ModeName;
            Q<VisualElement>("info-mode-icon").SetIcon(ModeIcon(s.mode));
            rules = new RuleRows(Q<VisualElement>("rule-rows"), Root, Click, opponentsRangeFormat);
            BindRows(s, GameRoot.Instance.Config);
            rules.Changed += RememberRace;
            var scroll = Q<ScrollView>("settings-panel");
            rules.Container.RegisterCallback<FocusInEvent>(e =>
            {
                var row = rules?.RowOf(e.target as VisualElement);
                if (row != null) scroll.ScrollTo(row);
            });
            if (Settings.graphics.animateUi) UiAnim.Stagger(rules.Container, RowStepMs, FirstRowMs, "from-left");
            OnlineUi.Spatial(Root, rules.Route);
            BindPreview(s);
            FrameShowcaseIn(Q<VisualElement>("showcase-area"));
            OnClick("cosmetics", () => Flow.Show<CosmeticsScreen>());
            FocusTarget = OnClick("start", () =>
            {
                s.RememberRace(Settings);
                GameRoot.Instance.SaveSettings();
                start();
            });
        }

        protected override void Unbind()
        {
            base.Unbind();
            rules = null;
            Flow.FrameShowcase(null);
        }

        void RememberRace()
        {
            var s = Selection;
            s.RememberRace(Settings);
            if (s.mode != GameMode.TimeTrial) return;
            Flow.Get<RecordsScreen>().FocusTrack(s.track.Id, s.difficulty);
            Flow.Get<TrackRecordsScreen>().SetSlot(s.track.Id, s.difficulty, s.variantKey, s.timeTrialLaps == 1);
        }

        void BindRows(MenuSelection s, GameConfig config)
        {
            rules.Clear();
            var battle = s.mode == GameMode.Battle;
            var single = s.mode == GameMode.SingleRace;
            var lastMan = s.mode == GameMode.LastManStanding;
            var champ = s.mode == GameMode.Championship;
            var timeTrialLaps = s.mode == GameMode.TimeTrial && s.track != null && s.track.defaultLaps > 1;
            var racing = s.mode != GameMode.TimeTrial;
            var classes = Mathf.Max(1, config.difficulties.Length);
            s.difficulty = (Difficulty)Mathf.Clamp((int)s.difficulty, 0, classes - 1);
            rules.Choice("speed", "Engine class", "Kart speed, and how well the computer drivers race", () => classes,
                () => (int)s.difficulty, i => config.GetDifficulty((Difficulty)i).label, i =>
                {
                    s.difficulty = (Difficulty)i;
                    Flow.ShowcaseSelection();
                });
            if (racing) BindOpponents(s, battle || lastMan ? 1 : 0, champ);
            var afterVariants = rules.Container.childCount;
            if (single)
            {
                var row = rules.Row("flag", "Laps", string.Format(lapsTipFormat, s.track.defaultLaps));
                rules.BindNumber(row, 0, MaxLaps, () => s.useTrackLaps ? 0 : Mathf.Clamp(s.laps, 1, MaxLaps),
                    v => SelectLaps(s, v), range: lapsRangeFormat).Refresh(s.track.defaultLaps);
            }
            if (timeTrialLaps)
                rules.Choice("flag", "Laps", null, () => 2, () => s.timeTrialLaps == 1 ? 0 : 1,
                    i => i == 0 ? oneLapText : string.Format(lapsFormat, s.track.defaultLaps), i => s.timeTrialLaps = i == 0 ? 1 : 0);
            if (racing)
            {
                rules.Link("redeem", "Powerups", "Choose which powerups can appear in boxes", PowerupsValue(), () => Flow.Show<ItemOddsScreen>());
                rules.Switch("bolt", "Slipstream", "Follow another kart closely to earn a speed boost", () => s.slipstream, v => s.slipstream = v);
                rules.RacerCollisions(() => s.racerCollisions, v => s.racerCollisions = v);
                var preferences = Settings.RaceFor(s.mode);
                rules.Switch("checkroom", "Opponent cosmetics", "Computer drivers can wear any loaded cosmetic, including locked ones",
                    () => preferences.aiCosmetics, v => preferences.aiCosmetics = Settings.aiCosmetics = v);
            }
            BindVariantRows(s, afterVariants < rules.Container.childCount ? rules.Container[afterVariants] : null);
        }

        void BindVariantRows(MenuSelection s, VisualElement before)
        {
            var variants = new TrackVariantRows(rules.Container, Root, settingRowTemplate, Click, before);
            var picked = (s.mode is GameMode.SingleRace or GameMode.Battle or GameMode.LastManStanding or GameMode.TimeTrial) && s.track != null;
            if (picked) variants.Show(s.track, s.variantKey);
            s.variantKey = variants.Variant != null ? variants.Variant.Key : "";
            variants.Changed += v =>
            {
                s.variantKey = v.Key;
                RememberRace();
            };
            if (!variants.HasRows) return;
            var set = TrackVariants.Of(s.track);
            var templateRows = new List<VisualElement>();
            foreach (var row in rules.Container.Children())
                if (!row.ClassListContains(RuleRows.RowClass)) templateRows.Add(row);
            var m = 0;
            foreach (var row in templateRows)
            {
                while (m < set.Modifiers.Count && !set.Modifiers[m].IsChoice) m++;
                RuleRows.Adopt(row, m < set.Modifiers.Count ? ModifierIcon(set.Modifiers[m++].ModifierId) : "tune");
            }
        }

        static string ModifierIcon(string modifierId)
        {
            var id = modifierId ?? "";
            if (id.IndexOf("direction", StringComparison.OrdinalIgnoreCase) >= 0 || id.IndexOf("reverse", StringComparison.OrdinalIgnoreCase) >= 0)
                return "compare_arrows";
            if (id.IndexOf("time", StringComparison.OrdinalIgnoreCase) >= 0) return "timer";
            if (id.IndexOf("weather", StringComparison.OrdinalIgnoreCase) >= 0) return "landscape";
            if (id.IndexOf("mirror", StringComparison.OrdinalIgnoreCase) >= 0) return "visibility";
            return "tune";
        }

        void BindOpponents(MenuSelection s, int min, bool champ)
        {
            var max = MenuSelection.MaxOpponents;
            if (!champ) s.opponents = Mathf.Clamp(s.opponents, min, max);
            rules.Number("smart_toy", "Opponents", "Computer drivers in the race", min, max, () => champ ? s.ChampionshipOpponents : s.opponents, v =>
            {
                if (champ) s.championshipOpponents = v;
                else s.opponents = v;
            });
        }

        string PowerupsValue()
        {
            var own = ItemOdds.PlayerOdds(Content, Settings, odds);
            return !ItemOdds.AnyEnabled(Content, odds, Selection.mode == GameMode.Battle) ? offText : own ? customText : standardText;
        }

        static void SelectLaps(MenuSelection s, int value)
        {
            s.useTrackLaps = value == 0;
            if (value > 0) s.laps = value;
        }

        static string ModeIcon(GameMode mode) => mode switch
        {
            GameMode.Championship => "emoji_events",
            GameMode.TimeTrial => "timer",
            GameMode.Battle => "swords",
            GameMode.LastManStanding => "person",
            _ => "play_arrow",
        };

        void BindPreview(MenuSelection s)
        {
            Q<VisualElement>("preview-image").SetImage(image);
            var name = Q<Label>("info-name");
            name.text = what;
            name.tooltip = what;
            SetVisible("info-driver", s.character != null);
            if (s.character == null) return;
            Thumb("info-character", s.character.Portrait, s.character.DisplayName);
            var kart = Q<VisualElement>("info-kart");
            var shown = s.kart != null && !s.kart.IsNoKart;
            kart.SetVisible(shown);
            if (shown) Thumb("info-kart", s.kart.Icon, s.kart.DisplayName);
        }

        void Thumb(string name, Texture2D icon, string displayName)
        {
            var thumb = Q<VisualElement>(name);
            thumb.SetImage(icon);
            thumb.tooltip = displayName;
        }
    }
}
