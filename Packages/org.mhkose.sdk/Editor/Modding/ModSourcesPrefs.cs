using System.Collections.Generic;
using MHK.Modding;
using UnityEditor;
using UnityEngine.UIElements;

namespace MHK.Editor.Modding
{
    /// <summary>Editor preferences for the check for mod updates.</summary>
    [InitializeOnLoad]
    public static class ModSourcesPrefs
    {
        const string AutomaticKey = "MHK.ModSources.EditorAuto";
        const string ApiKey = "MHK.ModSources.ApiBase";
        const string ListsKey = "MHK.ModSources.ListsBase";
        const string MenuPath = "MHK/Modding/Mod Update Check in Play Mode";
        const string PreferencesPath = "Preferences/MHK Mod Updates";

        static ModSourcesPrefs()
        {
            ModSources.EditorAutomatic = () => Automatic;
            ModSources.EditorApiBase = () => ApiBase;
            ModSources.EditorListsBase = () => ListsBase;
        }

        /// <summary>Play mode checks for mod updates at the start, as the game does for players.</summary>
        public static bool Automatic
        {
            get => EditorPrefs.GetBool(AutomaticKey, false);
            set => EditorPrefs.SetBool(AutomaticKey, value);
        }

        /// <summary>Base URL of the GitHub API in play mode. Empty uses <see cref="ModSources.DefaultApi"/>.</summary>
        public static string ApiBase
        {
            get => EditorPrefs.GetString(ApiKey, "");
            set => EditorPrefs.SetString(ApiKey, value?.Trim() ?? "");
        }

        /// <summary>
        /// Base URL of the featured and flagged mod lists. Empty uses <see cref="ModSources.DefaultLists"/>.
        /// </summary>
        public static string ListsBase
        {
            get => EditorPrefs.GetString(ListsKey, "");
            set => EditorPrefs.SetString(ListsKey, value?.Trim() ?? "");
        }

        /// <summary>
        /// Turns the check for mod updates at the start of play mode on or off. It is off by default, so play mode
        /// makes no requests for it.
        /// </summary>
        [MenuItem(MenuPath, priority = 45)]
        static void Toggle() => Automatic = !Automatic;

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Automatic);
            return true;
        }

        [SettingsProvider]
        static SettingsProvider Preferences() => new(PreferencesPath, SettingsScope.User)
        {
            label = "MHK Mod Updates",
            activateHandler = (_, root) =>
            {
                root.style.paddingLeft = 10;
                var automatic = new Toggle("Mod update check in play mode") { value = Automatic, tooltip = "Check the mod sources at start, like a player." };
                automatic.RegisterValueChangedCallback(e => Automatic = e.newValue);
                root.Add(automatic);
                var api = new TextField("GitHub API base URL") { value = ApiBase, tooltip = "Empty for " + ModSources.DefaultApi + ". A local mock server for tests, e.g. http://127.0.0.1:8765." };
                api.RegisterValueChangedCallback(e => ApiBase = e.newValue);
                root.Add(api);
                var lists = new TextField("Featured and flagged lists URL") { value = ListsBase, tooltip = "Empty for " + ModSources.DefaultLists + "." };
                lists.RegisterValueChangedCallback(e => ListsBase = e.newValue);
                root.Add(lists);
            },
            keywords = new HashSet<string> { "mods", "update", "github", "sources" },
        };
    }
}
