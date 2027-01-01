using System.Collections.Generic;
using System.Linq;
using MHK.Modding;
using UnityEditor;

namespace MHK.Editor.Modding
{
    /// <summary>
    /// Loads the content packs of the project in play mode as if they were installed mods. The base content is always
    /// loaded.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectModPacks
    {
        const string PrefKey = "MHK.Modding.LoadProjectMods";
        const string MenuPath = "MHK/Modding/Load Project Mods in Play Mode";

        static ProjectModPacks()
        {
            ModLoader.EditorProjectPacks = PlayModePacks;
            EditorApplication.playModeStateChanged += s =>
            {
                if (s == PlayModeStateChange.EnteredEditMode) ModLoader.RestoreResolvedReferences();
            };
        }

        /// <summary>Also loads the project's own mods. The base content does not depend on it.</summary>
        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, false);
            set => EditorPrefs.SetBool(PrefKey, value);
        }

        /// <summary>
        /// Turns loading of the project's own mods in play mode on or off, so you can test them without building.
        /// </summary>
        [MenuItem(MenuPath, priority = 40)]
        static void Toggle() => Enabled = !Enabled;

        [MenuItem(MenuPath, true)]
        static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }

        static IEnumerable<ContentPack> PlayModePacks()
        {
            var packs = ContentPackAssets.ShippedPacks();
            if (Enabled) packs.AddRange(All());
            return packs;
        }

        /// <summary>The project's own mods, without the game's packs and the base content.</summary>
        public static IEnumerable<ContentPack> All()
        {
            var known = new HashSet<ContentPack>(ContentPackAssets.BuiltinPacks());
            known.UnionWith(ContentPackAssets.ShippedPacks().SelectMany(p => p.SelfAndIncluded()));
            return ContentPackAssets.TopLevel(EditorAssets.FindAll<ContentPack>().Where(p => !known.Contains(p)));
        }
    }
}
