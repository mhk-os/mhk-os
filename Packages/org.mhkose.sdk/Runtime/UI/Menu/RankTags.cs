using System.Collections.Generic;
using System.Globalization;
using MHK.Online;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Rank tags next to the player names of one screen. They stay hidden while the rank is unknown and refresh while
    /// attached.
    /// </summary>
    public sealed class RankTags
    {
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        readonly List<(Label tag, long accountId)> tags = new();
        PlayerCardTexts texts;
        IVisualElementScheduledItem refresh;

        /// <summary>Call it when the screen binds. <paramref name="root"/> schedules the refreshes.</summary>
        public void Attach(VisualElement root)
        {
            Detach();
            texts = PlayerCard.Texts;
            OnlineProfiles.Changed += Refresh;
            refresh = root.schedule.Execute(WantAll).Every((long)(OnlineProfiles.SummaryMaxAge * 1000f));
        }

        /// <summary>Call it when the screen unbinds. Also forgets the tags.</summary>
        public void Detach()
        {
            OnlineProfiles.Changed -= Refresh;
            refresh?.Pause();
            refresh = null;
            tags.Clear();
        }

        public void Add(Label tag, long accountId)
        {
            if (tag == null) return;
            tag.AddToClassList("player-rank");
            tags.Add((tag, accountId));
            Show(tag, accountId);
            OnlineProfiles.Want(accountId);
        }

        public Label AddAfter(VisualElement name, long accountId)
        {
            var tag = new Label { pickingMode = PickingMode.Ignore };
            name.parent.Insert(name.parent.IndexOf(name) + 1, tag);
            Add(tag, accountId);
            return tag;
        }

        void Refresh()
        {
            tags.RemoveAll(t => t.tag.panel == null);
            foreach (var (tag, id) in tags) Show(tag, id);
        }

        void WantAll()
        {
            tags.RemoveAll(t => t.tag.panel == null);
            foreach (var (_, id) in tags) OnlineProfiles.Want(id);
        }

        void Show(Label tag, long accountId)
        {
            var ranked = OnlineProfiles.TryGetSummary(accountId, out var s) && s.rank > 0;
            tag.SetVisible(ranked);
            if (!ranked) return;
            var x = texts ?? PlayerCard.Texts;
            tag.text = string.Format(Invariant, x.rankFormat, s.rank);
            tag.tooltip = string.Format(Invariant, x.rankTipFormat, s.rank, s.score);
        }
    }
}
