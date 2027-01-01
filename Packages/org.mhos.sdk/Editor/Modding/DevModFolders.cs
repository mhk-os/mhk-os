using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MHK.Modding;
using UnityEditor;
using UnityEngine.UIElements;

namespace MHK.Editor.Modding
{
    /// <summary>
    /// Folders with built mods that play mode loads before the installed mods, so you can test the files that will
    /// ship. The list is in the preferences under MHK Mods and is not part of the project.
    /// </summary>
    [InitializeOnLoad]
    public static class DevModFolders
    {
        const string PrefKey = "MHK.Modding.DevModFolders";
        const string MenuRoot = "MHK/Modding/Dev Mods Folders/";
        const string PreferencesPath = "Preferences/MHK Mods";

        static DevModFolders() => ModLoader.EditorModFolders = () => Folders;

        /// <summary>Absolute paths in search order.</summary>
        public static IReadOnlyList<string> Folders
        {
            get => EditorPrefs.GetString(PrefKey, "").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            set => EditorPrefs.SetString(PrefKey, string.Join("\n", value.Where(f => !string.IsNullOrWhiteSpace(f)).Distinct()));
        }

        /// <summary>Stores the absolute path of the folder.</summary>
        public static void Add(string folder) => Folders = Folders.Append(Path.GetFullPath(folder)).ToList();

        public static void Remove(string folder) => Folders = Folders.Where(f => f != folder).ToList();

        /// <summary>Adds a folder with built mods. Play mode loads the mods in it before the installed ones.</summary>
        [MenuItem(MenuRoot + "Add Folder...", priority = 41)]
        static void AddMenu()
        {
            var folder = EditorUtility.OpenFolderPanel("Dev mods folder", "Builds/Mods", "");
            if (!string.IsNullOrEmpty(folder)) Add(folder);
        }

        /// <summary>Opens the preferences with the list of dev mods folders.</summary>
        [MenuItem(MenuRoot + "Edit...", priority = 42)]
        static void EditMenu() => SettingsService.OpenUserPreferences(PreferencesPath);

        /// <summary>Removes all folders from the list of dev mods folders. The folders themselves are kept.</summary>
        [MenuItem(MenuRoot + "Clear", priority = 43)]
        static void ClearMenu() => Folders = Array.Empty<string>();

        [MenuItem(MenuRoot + "Clear", true)]
        static bool ClearValidate() => Folders.Count > 0;

        [SettingsProvider]
        static SettingsProvider Preferences() => new(PreferencesPath, SettingsScope.User)
        {
            label = "MHK Mods",
            activateHandler = (_, root) =>
            {
                root.style.paddingLeft = 10;
                root.Add(new Label("Dev mods folders (searched before the installed mods)") { style = { unityFontStyleAndWeight = UnityEngine.FontStyle.Bold } });
                var list = new VisualElement();
                root.Add(list);
                FillList(list);
                root.Add(new Button(() => { AddMenu(); FillList(list); }) { text = "Add Folder..." });
            },
            keywords = new HashSet<string> { "mods", "dev", "folder", "mhkmod" },
        };

        static void FillList(VisualElement list)
        {
            list.Clear();
            if (Folders.Count == 0) list.Add(new Label("No dev mods folders."));
            foreach (var folder in Folders)
            {
                var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
                row.Add(new Label(folder) { style = { flexGrow = 1 } });
                row.Add(new Button(() => { Remove(folder); FillList(list); }) { text = "Remove" });
                list.Add(row);
            }
        }
    }
}
