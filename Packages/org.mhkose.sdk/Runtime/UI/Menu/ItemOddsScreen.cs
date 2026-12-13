using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using MHK.Powerups;
using UnityEngine;
using UnityEngine.Pool;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Item box switches grouped by game or mod, saved in <see cref="UserSettings.ownItemOdds"/>.</summary>
    public class ItemOddsScreen : MenuScreen
    {
        sealed class Row
        {
            public int index;
            public int order;
            public Button element;
            public VisualElement toggle;
        }

        [SerializeField, Tooltip("Heading of a game or mod (Templates/ItemOddsGroup.uxml).")]
        VisualTreeAsset groupTemplate;
        [SerializeField, Tooltip("One powerup (Templates/ItemOddsRow.uxml).")]
        VisualTreeAsset rowTemplate;
        [SerializeField, Tooltip("{0} enabled items out of {1} loaded items.")]
        string enabledFormat = "{0} of {1} enabled";
        [SerializeField, Tooltip("Seconds between the rows' entry animations.")]
        float rowStep = 0.012f;
        [SerializeField, Tooltip("Entry animation delay of the first row, seconds.")]
        float rowFirst = 0.12f;
        [SerializeField, Tooltip("Question of Defaults, and its confirm button text.")]
        string resetQuestion = "Reset powerups for all games and mods?", resetText = "Reset";

        readonly List<PowerupOdds> odds = new();
        readonly List<Row> rows = new();
        Label total, off;
        Button footerTarget;

        void Reset() => showcaseVisible = false;

        protected override void Bind()
        {
            ItemOdds.PlayerOdds(Content, Settings, odds);
            total = Q<Label>("odds-total");
            off = Q<Label>("odds-off");
            var list = Q<VisualElement>("odds-list");
            FillList(list);
            var scroll = Q<ScrollView>("odds-scroll");
            scroll.verticalScroller.slider.focusable = false;
            KeepFocusedInView(scroll, list);
            list.RegisterCallback<NavigationMoveEvent>(OnNavigate);
            OnClick("reset", () => ConfirmPrompt.Show(Q<Button>("reset"), resetQuestion, resetText, ResetToDefaults));
            footerTarget = OnClick("all-on", () => SetAll(true));
            OnClick("all-off", () => SetAll(false));
            FocusTarget = rows.Count > 0 ? rows[0].element : null;
            Refresh();
        }

        protected override void Unbind()
        {
            base.Unbind();
            rows.Clear();
            footerTarget = null;
        }

        void FillList(VisualElement list)
        {
            list.Clear();
            rows.Clear();
            using var _ = ListPool<ContentPack>.Get(out var packs);
            for (var i = 0; i < odds.Count; i++)
            {
                var pack = Content.Get<PowerupDefinition>(odds[i].id).OwnerPack;
                if (!packs.Contains(pack)) packs.Add(pack);
            }
            foreach (var pack in packs)
            {
                var head = UiTree.Spawn<VisualElement>(groupTemplate, list);
                if (head == null) return;
                head.SetText("odds-group-name", pack.title);
                for (var i = 0; i < odds.Count; i++)
                {
                    var p = Content.Get<PowerupDefinition>(odds[i].id);
                    if (p.OwnerPack == pack && !SpawnRow(list, p, i)) return;
                }
            }
            if (Settings.graphics.animateUi) UiAnim.Stagger(list, rowStep, rowFirst, "from-left");
        }

        bool SpawnRow(VisualElement list, PowerupDefinition p, int index)
        {
            var element = UiTree.Spawn<Button>(rowTemplate, list);
            if (element == null) return false;
            var row = new Row { index = index, order = rows.Count, element = element, toggle = element.Q("odds-toggle") };
            element.userData = row;
            element.EnableInClassList("alt", rows.Count % 2 == 1);
            element.Q("odds-icon")?.SetImage(p.Icon);
            element.SetText("odds-name", p.DisplayName);
            element.Q("battle-only").SetVisible(p.battleOnly);
            element.clicked += () => Toggle(row, !odds[index].Enabled);
            rows.Add(row);
            return true;
        }

        // Walk the list in display order even when the next row is outside the scroll viewport.
        void OnNavigate(NavigationMoveEvent e)
        {
            if (e.target is not VisualElement element || element.userData is not Row row) return;
            switch (e.direction)
            {
                case NavigationMoveEvent.Direction.Left: Toggle(row, false); break;
                case NavigationMoveEvent.Direction.Right: Toggle(row, true); break;
                case NavigationMoveEvent.Direction.Up: if (row.order > 0) rows[row.order - 1].element.Focus(); break;
                case NavigationMoveEvent.Direction.Down: (row.order + 1 < rows.Count ? rows[row.order + 1].element : footerTarget)?.Focus(); break;
                default: return;
            }
            e.StopPropagation();
            element.focusController?.IgnoreEvent(e);
        }

        void Toggle(Row row, bool enabled)
        {
            if (odds[row.index].Enabled == enabled) return;
            Click();
            SetEnabled(row.index, enabled);
            Refresh();
        }

        void SetEnabled(int index, bool enabled)
        {
            var item = new PowerupOdds(odds[index].id, enabled);
            odds[index] = item;
            var own = Settings.ownItemOdds;
            if (own.Count == 0)
            {
                own.AddRange(odds);
                return;
            }
            for (var i = 0; i < own.Count; i++)
            {
                if (!string.Equals(own[i].id, item.id, System.StringComparison.OrdinalIgnoreCase)) continue;
                own[i] = item;
                return;
            }
            own.Add(item);
        }

        void SetAll(bool enabled)
        {
            for (var i = 0; i < odds.Count; i++) SetEnabled(i, enabled);
            Refresh();
        }

        void ResetToDefaults()
        {
            Settings.ownItemOdds.Clear();
            ItemOdds.PlayerOdds(Content, Settings, odds);
            Refresh();
        }

        void Refresh()
        {
            var count = 0;
            foreach (var row in rows)
            {
                var enabled = odds[row.index].Enabled;
                if (enabled) count++;
                row.toggle.EnableInClassList("on", enabled);
                row.element.EnableInClassList("off", !enabled);
                row.element.tooltip = enabled ? "Enabled" : "Disabled";
            }
            var any = ItemOdds.AnyEnabled(Content, odds, Selection.mode == GameMode.Battle);
            total.SetVisible(any);
            off.SetVisible(!any);
            total.text = string.Format(enabledFormat, count, rows.Count);
        }
    }
}
