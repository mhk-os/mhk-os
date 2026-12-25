using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Setting rows for the options of a track, such as its weather. Used to pick one variant or to edit a race of a custom
    /// championship.
    /// </summary>
    public sealed class TrackVariantRows
    {
        const string RowClass = "setting-row";
        const string LabelName = "setting-label";

        readonly VisualElement container, host, before;
        readonly VisualTreeAsset rowTemplate;
        readonly Action click;
        readonly List<VisualElement> rows = new();
        TrackVariantSet set;
        CustomRaceSetup setup;
        string randomText;

        /// <summary>Null before <see cref="Show"/> and while a race setup is edited.</summary>
        public TrackVariant Variant { get; private set; }

        public bool HasRows => rows.Count > 0;

        /// <summary>Null without rows.</summary>
        public Button FirstButton => rows.Count > 0 ? rows[0].Q<Button>() : null;

        public event Action<TrackVariant> Changed;

        /// <summary>The setup is already updated when this is raised.</summary>
        public event Action<CustomRaceSetup> SetupChanged;

        /// <summary>
        /// Rows go before <paramref name="before"/>, or at the end when it is null. <paramref name="host"/> is the screen
        /// root that holds open lists.
        /// </summary>
        public TrackVariantRows(VisualElement container, VisualElement host, VisualTreeAsset rowTemplate, Action click,
                                VisualElement before = null)
        {
            this.container = container;
            this.host = host;
            this.rowTemplate = rowTemplate;
            this.click = click;
            this.before = before;
        }

        /// <summary>Uses the track's default when it does not have the variant <paramref name="key"/>.</summary>
        public void Show(TrackDefinition track, string key)
        {
            Clear();
            set = track != null ? TrackVariants.Of(track) : null;
            Variant = set?.Resolve(key) ?? set?.Default;
            AddRows();
        }

        /// <summary>Edits <paramref name="raceSetup"/> in place. Each row also offers a random choice.</summary>
        public void ShowSetup(TrackDefinition track, CustomRaceSetup raceSetup, string randomText)
        {
            Clear();
            if (raceSetup == null) return;
            set = track != null ? TrackVariants.Of(track) : null;
            setup = raceSetup;
            this.randomText = randomText;
            AddRows();
        }

        public void Clear()
        {
            foreach (var row in rows) row.RemoveFromHierarchy();
            rows.Clear();
            set = null;
            setup = null;
            Variant = null;
        }

        void AddRows()
        {
            if (set == null || container == null || rowTemplate == null) return;
            for (var m = 0; m < set.Modifiers.Count; m++)
                if (set.Modifiers[m].IsChoice) AddRow(m);
        }

        void AddRow(int modifierIndex)
        {
            var modifier = set.Modifiers[modifierIndex];
            var row = new VisualElement();
            row.AddToClassList(RowClass);
            rowTemplate.CloneTree(row);
            row.SetText(LabelName, modifier.DisplayName);
            row.tooltip = modifier.ModifierId == "core.mirror-mode"
                ? "Flip the view and steering so left still turns left on screen."
                : modifier.DisplayName;
            if (before != null && before.parent == container) container.Insert(container.IndexOf(before), row);
            else container.Add(row);
            rows.Add(row);
            var options = modifier.Options.Count;
            if (setup == null)
            {
                new SettingChoice(row, host, () => options, () => Variant.PickOf(modifierIndex),
                    i => modifier.Options[i].DisplayName, i => Pick(modifierIndex, i), null, click);
                return;
            }
            var raceSetup = setup;
            new SettingChoice(row, host, () => options + 1, () => raceSetup.PickOf(modifier) is var pick && pick >= 0 ? pick : options,
                i => i < options ? modifier.Options[i].DisplayName : randomText, i =>
                {
                    raceSetup.SetPick(modifier, i < options ? i : -1);
                    SetupChanged?.Invoke(raceSetup);
                }, null, click);
        }

        void Pick(int modifierIndex, int optionIndex)
        {
            Variant = set.With(Variant, modifierIndex, optionIndex);
            Changed?.Invoke(Variant);
        }
    }
}
