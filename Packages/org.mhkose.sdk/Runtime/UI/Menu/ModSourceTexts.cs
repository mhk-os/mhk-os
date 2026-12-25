using System;
using System.Globalization;
using MHK.Modding;
using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Texts and icons for the state and download of a mod source.</summary>
    [Serializable]
    public sealed class ModSourceTexts
    {
        [Tooltip("State text before the first check.")]
        public string unknown = "Not checked";
        [Tooltip("State text while the releases are checked.")]
        public string checking = "Checking";
        [Tooltip("State text of a source whose mod is not downloaded.")]
        public string notInstalled = "Not installed";
        [Tooltip("State text of an installed mod without a newer release.")]
        public string upToDate = "Up to date";
        [Tooltip("State text of an installed mod with a newer compatible release.")]
        public string updateAvailable = "Update available";
        [Tooltip("State text when the newest release needs a newer game.")]
        public string needsNewerGame = "Needs a newer game";
        [Tooltip("Tooltip of the needs a newer game state.")]
        public string needsNewerGameTip = "The newest release was made for a newer version of the game. Update the game to get it.";
        [Tooltip("State text when the newest release was made for an older game version (another mod API level).")]
        public string needsModUpdate = "Made for an older game";
        [Tooltip("Tooltip of the made for an older game state.")]
        public string needsModUpdateTip = "The newest release was made for an older version of the game. Ask its author for an update.";
        [Tooltip("State text of a repository without a release this game can use.")]
        public string noRelease = "No release";
        [Tooltip("Tooltip of the no release state.")]
        public string noReleaseTip = "The repository has no mod release yet.";
        [Tooltip("State text without an internet connection.")]
        public string offline = "Offline";
        [Tooltip("Tooltip of the offline state.")]
        public string offlineTip = "GitHub could not be reached. Check the internet connection.";
        [Tooltip("State text after a failed check or download (the tooltip shows the error).")]
        public string error = "Error";
        [Tooltip("Installed commit. {0} is the commit.")]
        public string installedFormat = "Installed {0}";
        [Tooltip("Commit of the newest compatible release. {0} is the commit.")]
        public string latestFormat = "Latest {0}";
        [Tooltip("Download size in megabytes. {0} is the size.")]
        public string megabytesFormat = "{0} MB";
        [Tooltip("Download size below one megabyte, in kilobytes. {0} is the size.")]
        public string kilobytesFormat = "{0} KB";
        [Tooltip("Tooltips of the download bar's button while downloading and while paused.")]
        public string pauseTip = "Pause", resumeTip = "Resume";

        static readonly string[] StateClasses = { "src-muted", "src-good", "src-accent", "src-bad" };

        /// <summary>Name of the Material Symbols icon.</summary>
        public static string Icon(ModSources.State state) => state switch
        {
            ModSources.State.NotInstalled => "cloud_download",
            ModSources.State.UpToDate => "cloud_done",
            ModSources.State.UpdateAvailable => "update",
            ModSources.State.Downloading or ModSources.State.Installing or ModSources.State.Paused => "download",
            ModSources.State.NeedsNewerGame or ModSources.State.NoRelease or ModSources.State.NeedsModUpdate => "warning",
            ModSources.State.Offline => "cloud_off",
            ModSources.State.Error => "error",
            _ => "sync"
        };

        static string StateClass(ModSources.State state) => state switch
        {
            ModSources.State.UpToDate => "src-good",
            ModSources.State.UpdateAvailable or ModSources.State.Downloading or ModSources.State.Installing or ModSources.State.Paused => "src-accent",
            ModSources.State.NeedsNewerGame or ModSources.State.Offline or ModSources.State.Error or ModSources.State.NeedsModUpdate => "src-bad",
            _ => "src-muted"
        };

        /// <summary>Empty while the source has a download bar, which shows the progress.</summary>
        public string State(ModSources.Source source) => source.state switch
        {
            ModSources.State.Checking => checking,
            ModSources.State.NotInstalled => notInstalled,
            ModSources.State.UpToDate => upToDate,
            ModSources.State.UpdateAvailable => updateAvailable,
            ModSources.State.Downloading or ModSources.State.Installing or ModSources.State.Paused => "",
            ModSources.State.NeedsNewerGame => needsNewerGame,
            ModSources.State.NeedsModUpdate => needsModUpdate,
            ModSources.State.NoRelease => noRelease,
            ModSources.State.Offline => offline,
            ModSources.State.Error => error,
            _ => unknown
        };

        /// <summary>Null if the state text needs no explanation.</summary>
        public string StateTip(ModSources.Source source) => source.state switch
        {
            ModSources.State.NeedsNewerGame => needsNewerGameTip,
            ModSources.State.NeedsModUpdate => needsModUpdateTip,
            ModSources.State.NoRelease => noReleaseTip,
            ModSources.State.Offline => offlineTip,
            ModSources.State.Error => source.error,
            _ => null
        };

        public string Details(ModSources.Source source)
        {
            var line = source.repo;
            if (!string.IsNullOrEmpty(source.installedCommit)) line += "\n" + string.Format(installedFormat, source.installedCommit);
            if (!string.IsNullOrEmpty(source.latestCommit) && source.latestCommit != source.installedCommit)
                line += "\n" + string.Format(latestFormat, source.latestCommit);
            return line;
        }

        /// <summary>Null if the size is unknown.</summary>
        public string Size(long bytes)
        {
            if (bytes <= 0) return null;
            if (bytes < 1024 * 1024) return string.Format(kilobytesFormat, Math.Max(1L, bytes / 1024).ToString(CultureInfo.InvariantCulture));
            var mb = bytes / (1024.0 * 1024.0);
            return string.Format(megabytesFormat, mb.ToString(mb < 10.0 ? "0.0" : "0", CultureInfo.InvariantCulture));
        }

        /// <summary>From 0 to 1. Stays 0 while the size is unknown.</summary>
        public static float Progress(ModSources.Source source) =>
            source.downloadBytes > 0 ? Mathf.Clamp01((float)((double)source.downloadedBytes / source.downloadBytes)) : 0f;

        /// <summary>True while downloading or installing. A paused download doesn't count.</summary>
        public static bool Busy(ModSources.Source source) =>
            source.state is ModSources.State.Downloading or ModSources.State.Installing;

        /// <summary>Like <see cref="Busy"/>, but also true for a paused download.</summary>
        public static bool InProgress(ModSources.Source source) => Busy(source) || source.state == ModSources.State.Paused;

        /// <summary>Hides the element while the download bar is shown.</summary>
        public void ShowState(VisualElement stateElement, ModSources.Source source)
        {
            if (stateElement == null) return;
            stateElement.SetVisible(!InProgress(source));
            stateElement.Q(className: "icon")?.SetIcon(Icon(source.state));
            var label = stateElement.Q<Label>();
            if (label != null) InfoChips.Set(label, State(source));
            stateElement.tooltip = StateTip(source);
            stateElement.SetExclusiveClass(Array.IndexOf(StateClasses, StateClass(source.state)), StateClasses);
        }

        /// <summary>
        /// Hides the download bar if there is no download. It finds the parts of the bar by the classes <c>src-percent</c>,
        /// <c>src-bar-fill</c> and <c>src-pause</c>.
        /// </summary>
        public void ShowProgress(VisualElement progress, ModSources.Source source)
        {
            if (progress == null) return;
            var shown = InProgress(source);
            progress.SetVisible(shown);
            if (!shown) return;
            var paused = source.state == ModSources.State.Paused;
            var value = source.state == ModSources.State.Installing ? 1f : Progress(source);
            var percent = progress.Q<Label>(className: "src-percent");
            if (percent != null) percent.text = UiText.Percent(Mathf.Floor(value * 100f));
            var fill = progress.Q(className: "src-bar-fill");
            if (fill != null) fill.style.width = Length.Percent(value * 100f);
            progress.tooltip = paused ? source.error : null;
            var pause = progress.Q<Button>(className: "src-pause");
            if (pause == null) return;
            pause.Q(className: "icon")?.SetIcon(paused ? "play_arrow" : "pause");
            pause.tooltip = paused ? resumeTip : pauseTip;
            pause.SetEnabled(source.state != ModSources.State.Installing);
        }

        public static void BindPause(VisualElement progress, string repo, Action click)
        {
            var pause = progress?.Q<Button>(className: "src-pause");
            if (pause == null) return;
            pause.clicked += () =>
            {
                click?.Invoke();
                var s = ModSources.Find(repo);
                if (s == null) return;
                if (s.state == ModSources.State.Paused) ModSources.Resume(repo);
                else ModSources.Pause(repo);
            };
        }
    }
}
