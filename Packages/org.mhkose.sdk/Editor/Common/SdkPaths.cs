using UnityEditor.PackageManager;

namespace MHK.Editor
{
    /// <summary>Name and asset paths of the SDK package.</summary>
    public static class SdkPaths
    {
        public const string PackageName = "org.mhkose.sdk";
        public const string Root = "Packages/" + PackageName;
        public const string TrackLighting = Root + "/Settings/TrackLighting.lighting";
        /// <summary>Lighting settings of the scenes with a <see cref="MHK.Lighting.BakedIndirectLighting"/>.</summary>
        public const string TrackLightingIndirect = Root + "/Settings/TrackLightingIndirect.lighting";
        public const string TrackGroundMaterial = Root + "/Settings/Physics/TrackGround.physicMaterial";
        public const string TrackWallMaterial = Root + "/Settings/Physics/TrackWall.physicMaterial";
        /// <summary>
        /// Ids, types and GUIDs of the definitions in the game and the base content. The game project writes this file.
        /// </summary>
        public const string CoreIndex = Root + "/CoreIndex/core-content.json";
        /// <summary>The shared item box. A track's pack can replace its look.</summary>
        public const string ItemBoxPrefab = Root + "/Prefabs/ItemBox/ItemBox.prefab";
        public const string RainPrefab = Root + "/Prefabs/Weather/Rain.prefab";
        public const string SnowPrefab = Root + "/Prefabs/Weather/Snow.prefab";
        public const string SandstormPrefab = Root + "/Prefabs/Weather/Sandstorm.prefab";
        /// <summary>Folder with the settings a mod project copies from the game. Unity does not import it.</summary>
        public const string ProjectSettingsKitFolder = "ProjectSettings~";

        internal static PackageInfo Info => PackageInfo.FindForAssembly(typeof(SdkPaths).Assembly);

        /// <summary>Folder of the package on disk. Null while the SDK code is not inside the package.</summary>
        public static string ResolvedRoot => Info?.resolvedPath;

        /// <summary>True in the game project, which embeds the SDK. Mod projects reference it.</summary>
        public static bool IsGameProject => Info?.source == PackageSource.Embedded;

        /// <summary>The version in package.json. The Package Manager requires it, but it is never shown or raised.</summary>
        public static string PackageVersion => Info?.version ?? "";
    }
}
