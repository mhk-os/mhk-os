using System.Diagnostics;
using System.Globalization;
using MHK.Ghosts;
using MHK.Online;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace MHK.UI
{
    /// <summary>
    /// Base class of the pages that list stored ghosts. Imports ghosts from the import folder on opening and whenever the
    /// game gets the focus back.
    /// </summary>
    public abstract class GhostListScreen : MenuScreen
    {
        [Header("Ghost row tooltips")]
        [SerializeField, Tooltip("Tooltip of the star on the personal best.")]
        protected string bestTip = "Your best";
        [SerializeField, Tooltip("Tooltip of the last run's icon.")]
        protected string lastTip = "Last run";
        [SerializeField, Tooltip("Tooltip of the icon of a best run kept from an earlier version.")]
        protected string savedTip = "Your earlier best, kept from another version";
        [SerializeField, Tooltip("Tooltip of the icon of an imported ghost.")]
        protected string importedTip = "Imported";
        [SerializeField, Tooltip("Tooltip of the icon of a ghost downloaded from the leaderboards.")]
        protected string onlineTip = "Downloaded from the leaderboard";
        [SerializeField, Tooltip("Tooltip of the icon of a ghost recorded with another version of the rules, track or kart.")]
        protected string otherVersionTip = "Other version. It can be raced but never counts as a record.";
        [SerializeField, Tooltip("Laps of a ghost that does not use the track's own count. {0} is the number of laps.")]
        protected string ghostLapsFormat = "{0} laps";

        /// <summary>Indexed by <see cref="GhostKind"/>.</summary>
        static readonly string[] KindClasses = { "best", "last", "saved", "imported", "online" };

        protected static IGhostStore Store => GhostStores.Current;

        protected void Reset() => showcaseVisible = false;

        protected void FillGhostRow(VisualElement row, GhostEntry e)
        {
            var h = e.header;
            row.EnableInClassList("other", !e.IsCurrent);
            row.EnableInClassList("personal-best", e.kind == GhostKind.Best);
            row.SetText("ghost-time", UiText.Clock(h.finishTime));
            row.SetText("ghost-player", PlayerName(e));
            row.SetText("ghost-date", h.Date.ToLocalTime().ToString("d"));
            var details = row.Q<Label>("ghost-class");
            InfoChips.Set(details, h.engineClassLabel);
            InfoChips.AddSetup(details, h.trackId, h.variant, h.laps, ghostLapsFormat);
            ContentDisplay.SetDriver(row, h.characterId, h.kartId);
            var kind = row.Q("ghost-kind");
            kind.SetExclusiveClass((int)e.kind, KindClasses);
            kind.tooltip = KindTag(e);
            var version = row.Q("ghost-version");
            version.tooltip = otherVersionTip;
            version.SetVisible(!e.IsCurrent);
        }

        string KindTag(GhostEntry e) => e.kind switch
        {
            GhostKind.Best => bestTip,
            GhostKind.LastRun => lastTip,
            GhostKind.Imported => importedTip,
            GhostKind.Online => onlineTip,
            _ => savedTip,
        };

        /// <summary>Uses the account name for downloads because the name in the file cannot be trusted.</summary>
        protected static string PlayerName(GhostEntry e)
        {
            if (e.kind == GhostKind.Online && OnlineGhostCache.TryGet(e.Id, out var info) && !string.IsNullOrEmpty(info.username)) return info.username;
            return string.IsNullOrEmpty(e.header.playerName) ? "?" : e.header.playerName;
        }

        /// <summary>Shows a note and hides the list when there are no rows.</summary>
        protected void ShowEmptyState(bool empty)
        {
            Q<VisualElement>("ghost-empty").SetVisible(empty);
            Q<VisualElement>("ghost-scroll").SetVisible(!empty);
        }

        /// <summary>Imports waiting ghosts now and whenever the game gets the focus back.</summary>
        protected void StartAutoImport()
        {
            Application.focusChanged -= OnFocusChanged;
            Application.focusChanged += OnFocusChanged;
            ImportNow(false);
        }

        protected void StopAutoImport() => Application.focusChanged -= OnFocusChanged;

        void OnFocusChanged(bool focused)
        {
            if (focused && IsBound) ImportNow(false);
        }

        /// <summary><see cref="OnImported"/> runs when files were found or <paramref name="always"/> is set.</summary>
        protected void ImportNow(bool always)
        {
            var clock = Stopwatch.StartNew();
            var (imported, failed) = Store.ImportPending();
            if (imported + failed > 0)
                Debug.Log($"[Ghosts] Imported {imported} ghost(s), {failed} unreadable, in {clock.Elapsed.TotalMilliseconds.ToString("0.0", CultureInfo.InvariantCulture)} ms.");
            if (imported + failed > 0 || always) OnImported(imported, failed);
        }

        /// <summary>Refresh the list and show the result here.</summary>
        protected abstract void OnImported(int imported, int failed);
    }
}
