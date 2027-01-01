using System.IO;
using System.Linq;
using MHK.Core;
using MHK.Modding;
using UnityEditor;
using UnityEngine;

namespace MHK.Editor.Modding
{
    /// <summary>Menu commands for creating and building mods.</summary>
    static class ModdingMenu
    {
        const string MenuRoot = "MHK/Modding/";
        const string InstallPath = MenuRoot + "Build and Install Selected Packs";
        const string BuildSelectedPath = MenuRoot + "Build Selected Packs as Mods";
        const string BuildAllPath = MenuRoot + "Build Selected Packs as Mods for All Platforms";
        const string LoosePath = MenuRoot + "Loose Textures and Sounds in Desktop Builds";
        const string LoosePrefKey = "MHK.Modding.LooseBuilds";

        /// <summary>Platforms without installed build support are skipped.</summary>
        static readonly BuildTarget[] AllTargets =
        {
            BuildTarget.StandaloneOSX, BuildTarget.StandaloneWindows64, BuildTarget.StandaloneLinux64, BuildTarget.Android,
        };

        static BuildTarget ThisComputer => Application.platform switch
        {
            RuntimePlatform.OSXEditor => BuildTarget.StandaloneOSX,
            RuntimePlatform.WindowsEditor => BuildTarget.StandaloneWindows64,
            _ => BuildTarget.StandaloneLinux64,
        };

        /// <summary>The Mods folder of the installed game. A mod project has a data folder of its own.</summary>
        static string GameModsFolder
        {
            get
            {
                var place = Path.GetFullPath(Path.Combine(Application.persistentDataPath, "..", ".."));
                var folder = Path.Combine(place, "MHOS", "Moorhuhn Open Source");
                // On macOS, the game uses its bundle id as the name of the folder as long as the one above does not exist.
                var named = Path.Combine(place, "org.mhos.game");
                return Path.Combine(!Directory.Exists(folder) && Directory.Exists(named) ? named : folder, DataPaths.ModsFolder);
            }
        }

        /// <summary>
        /// Builds the content packs selected in the Project window for this computer and installs them in the game. Press
        /// Reload in the game's Mods screen to load the new build.
        /// </summary>
        [MenuItem(InstallPath, priority = 19)]
        static void BuildAndInstall()
        {
            var ids = Selection.objects.OfType<ContentPack>().Select(p => p.packId.ToLowerInvariant()).ToList();
            var outDir = BuildSelectedFor(ThisComputer);
            if (outDir == null) return;
            foreach (var id in ids)
            {
                var waits = ModSources.InstallBuild(Path.Combine(outDir, id), GameModsFolder, id, ModBundleBuilder.ProjectCommit());
                Debug.Log($"[Mods] Installed {id} in {GameModsFolder}." + (waits ? " The game loads it when you choose Reload." : ""));
            }
        }

        /// <summary>
        /// Builds the content packs selected in the Project window as mods for the active platform and opens the output
        /// folder.
        /// </summary>
        [MenuItem(BuildSelectedPath, priority = 20)]
        static void BuildSelected()
        {
            var outDir = BuildSelectedFor(EditorUserBuildSettings.activeBuildTarget);
            if (outDir != null) EditorUtility.RevealInFinder(outDir);
        }

        /// <summary>
        /// Builds the selected content packs as mods for every desktop platform and Android. Platforms without
        /// installed build support are skipped.
        /// </summary>
        [MenuItem(BuildAllPath, priority = 21)]
        static void BuildSelectedAll()
        {
            var active = EditorUserBuildSettings.activeBuildTarget;
            foreach (var target in AllTargets.OrderBy(t => t == active))
            {
                if (!BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(target), target))
                {
                    Debug.Log($"[Mods] {target}: build support not installed, skipped.");
                    continue;
                }
                if (BuildSelectedFor(target) == null) break;
            }
            EditorUtility.RevealInFinder(Path.Combine("Builds", "Mods"));
        }

        [MenuItem(InstallPath, true)]
        [MenuItem(BuildSelectedPath, true)]
        [MenuItem(BuildAllPath, true)]
        static bool BuildSelectedValidate() => Selection.objects.OfType<ContentPack>().Any();

        static string BuildSelectedFor(BuildTarget target) =>
            ModBundleBuilder.Build(Selection.objects.OfType<ContentPack>().ToList(), target, loose: EditorPrefs.GetBool(LoosePrefKey, false));

        /// <summary>
        /// Turns separate texture and sound files in desktop mod builds on or off. Players can replace such files
        /// without Unity.
        /// </summary>
        [MenuItem(LoosePath, priority = 22)]
        static void ToggleLoose() => EditorPrefs.SetBool(LoosePrefKey, !EditorPrefs.GetBool(LoosePrefKey, false));

        [MenuItem(LoosePath, true)]
        static bool ToggleLooseValidate()
        {
            Menu.SetChecked(LoosePath, EditorPrefs.GetBool(LoosePrefKey, false));
            return true;
        }

        /// <summary>Opens the folder that the game loads installed mods from.</summary>
        [MenuItem(MenuRoot + "Open Mods Folder", priority = 30)]
        static void OpenModsFolder()
        {
            Directory.CreateDirectory(GameModsFolder);
            EditorUtility.RevealInFinder(GameModsFolder);
        }

        /// <summary>Creates a new content pack and selects it. The file name becomes its title and pack id.</summary>
        [MenuItem(MenuRoot + "Create New Content Pack", priority = 0)]
        static void CreatePack()
        {
            var path = EditorUtility.SaveFilePanelInProject("New content pack", "MyMod", "asset", "Content pack asset", "Assets/Mods");
            if (string.IsNullOrEmpty(path)) return;
            Selection.activeObject = ContentPackAssets.Create(path, Path.GetFileNameWithoutExtension(path).ToLowerInvariant());
        }
    }
}
