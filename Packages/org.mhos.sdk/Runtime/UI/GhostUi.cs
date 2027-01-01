using System;
using System.IO;
using MHK.Ghosts;
using UnityEngine;
using Application = UnityEngine.Device.Application;

namespace MHK.UI
{
    /// <summary>Ghost actions shared by the results screen and the records pages.</summary>
    public static class GhostUi
    {
        /// <summary>
        /// Exports the ghost and opens the export folder on desktop. Returns the written path, or null when it failed.
        /// </summary>
        public static string Export(GhostEntry entry)
        {
            if (entry == null) return null;
            try
            {
                var path = GhostStores.Current.Export(entry);
                Reveal(Path.GetDirectoryName(path));
                return path;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Ghosts] Export failed.");
                Debug.LogException(e);
                return null;
            }
        }

        /// <summary>
        /// Exports the ghost and returns the status text. <paramref name="exportedFormat"/> gets the file path as {0}.
        /// </summary>
        public static string ExportStatus(GhostEntry entry, string exportedFormat, string failedText)
        {
            var path = Export(entry);
            return path != null ? string.Format(exportedFormat, path) : failedText;
        }

        /// <summary>Opens the folder in the file manager and creates it when missing. Does nothing on mobile.</summary>
        public static void Reveal(string folder)
        {
            if (Application.isMobilePlatform || string.IsNullOrEmpty(folder) || Application.isBatchMode) return;
            Directory.CreateDirectory(folder);
            Application.OpenURL(new Uri(folder).AbsoluteUri);
        }

        /// <summary>Folder where players drop .mhkghost files. Null when ghosts are not stored locally.</summary>
        public static string ImportFolder => GhostStores.Current is LocalGhostStore local ? local.ImportFolder : null;
    }
}
