using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace MHK.Ghosts
{
    /// <summary>File and folder names of <see cref="LocalGhostStore"/>. Players have files with these names, so change them only with <see cref="GhostFile.FormatVersion"/>.</summary>
    static class GhostPaths
    {
        public const string SearchPattern = "*" + GhostFile.Extension;
        public const string ExportFolderName = "Export";
        public const string ImportFolderName = "Import";
        const string BestPrefix = "best-", LastPrefix = "last-", SavedPrefix = "saved-", ImportPrefix = "import-";
        const int ExportIdLength = 8;

        public static string Best(int engineClass, int laps, string variant) => BestPrefix + Slot(engineClass, laps, variant) + GhostFile.Extension;
        public static string Last(int engineClass, int laps, string variant) => LastPrefix + Slot(engineClass, laps, variant) + GhostFile.Extension;
        public static string Saved(string id) => SavedPrefix + Safe(id) + GhostFile.Extension;
        public static string Imported(string id) => ImportPrefix + Safe(id) + GhostFile.Extension;

        /// <summary>Whether a folder in the store is the export, import or download folder. All others belong to a track.</summary>
        public static bool IsStoreFolder(string folderName) =>
            folderName is ExportFolderName or ImportFolderName or MHK.Online.OnlineGhostCache.FolderName;

        public static GhostKind KindOf(string path)
        {
            var file = Path.GetFileNameWithoutExtension(path);
            return file.StartsWith(BestPrefix, StringComparison.Ordinal) ? GhostKind.Best
                : file.StartsWith(LastPrefix, StringComparison.Ordinal) ? GhostKind.LastRun
                : file.StartsWith(ImportPrefix, StringComparison.Ordinal) ? GhostKind.Imported
                : GhostKind.Saved;
        }

        public static string ExportName(GhostHeader h) =>
            Safe($"{h.trackId}{(string.IsNullOrEmpty(h.variant) ? "" : "_" + h.variant)}_{h.laps}L_{h.engineClassLabel}_{FileTime(h.finishTime)}_{h.playerName}_" +
                 h.id.Substring(0, Math.Min(ExportIdLength, h.id.Length))) + GhostFile.Extension;

        /// <summary>Replaces spaces and characters that file names can't contain with underscores.</summary>
        public static string Safe(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = (name ?? "").Select(c => invalid.Contains(c) || c == ' ' ? '_' : c).ToArray();
            return chars.Length > 0 ? new string(chars) : "_";
        }

        static string Slot(int engineClass, int laps, string variant) =>
            string.Format(CultureInfo.InvariantCulture, "{0}-{1}", engineClass, laps) + (string.IsNullOrEmpty(variant) ? "" : "-" + Safe(variant));

        static string FileTime(float seconds)
        {
            var m = (int)(seconds / 60f);
            var s = seconds - m * 60;
            return string.Format(CultureInfo.InvariantCulture, "{0:00}m{1:00.00}s", m, s).Replace('.', '-');
        }
    }
}
