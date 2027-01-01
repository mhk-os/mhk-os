using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Assets
{
    public enum GameAssetKind { Texture, Audio }

    /// <summary>
    /// Textures and sounds that asset packs can replace. Each has a virtual path, which is the pack id followed by the path
    /// inside the pack. Textures are replaced on load, but sounds have to go through <see cref="Audio"/>.
    /// </summary>
    public static partial class GameAssets
    {
        const string MusicWord = "music";

        [AutoStaticsCleanup] static readonly Dictionary<string, List<string>> pathLists = new();

        /// <summary>The project's replaceable assets. Set by the editor, null in builds.</summary>
        [NoAutoStaticsCleanup] public static IEditorAssetSource EditorSource { get; set; }

        /// <summary>Raised when a content load has finished replacing textures and sounds.</summary>
        public static event Action Reloaded;

        /// <summary>The virtual path of an asset, null if it can't be replaced.</summary>
        public static string PathOf(UnityEngine.Object asset)
        {
            if (asset == null) return null;
            if (Catalog.TryPathOf(asset, out var path)) return path;
            return EditorSource != null ? EditorSource.PathOf(asset) : null;
        }

        /// <summary>
        /// Virtual paths of all assets in a folder of any pack, such as "Music/". Includes music that asset packs add.
        /// </summary>
        public static IReadOnlyList<string> Paths(GameAssetKind kind, string folder)
        {
            folder ??= "";
            var key = (int)kind + "|" + folder.ToLowerInvariant();
            if (pathLists.TryGetValue(key, out var list)) return list;
            list = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in Catalog.AllPaths()) AddPath(list, seen, p, kind, folder);
            if (EditorSource != null)
                foreach (var p in EditorSource.Paths()) AddPath(list, seen, p, kind, folder);
            foreach (var p in AssetPacks.AddedPaths()) AddPath(list, seen, p, kind, folder);
            pathLists[key] = list;
            return list;
        }

        static void AddPath(List<string> list, HashSet<string> seen, string path, GameAssetKind kind, string folder)
        {
            if (KindOf(path) != kind || !InFolder(path, folder)) return;
            if (seen.Add(WithoutExtension(path))) list.Add(path);
        }

        /// <summary>The replacement of a clip, or the clip itself if there is none. Call it wherever a clip is played or assigned.</summary>
        public static AudioClip Audio(AudioClip clip) => AudioOverrides.Resolve(clip);

        /// <summary>
        /// Loads the sound at a virtual path, null if there is none. Don't destroy the clip. It is cached, and may be released
        /// once no AudioSource holds it.
        /// </summary>
        public static Awaitable<AudioClip> LoadAudioAsync(string path, bool stream, CancellationToken ct) =>
            AudioOverrides.LoadAsync(path, stream, ct);

        /// <summary>Length of a sound in seconds, 0 if there is none.</summary>
        public static Awaitable<float> DurationAsync(string path, CancellationToken ct) => AudioOverrides.DurationAsync(path, ct);

        /// <summary>
        /// Makes a readable title from a file name. "mhk2/Music/mhk2_egypt_music.ogg" becomes "Egypt".
        /// </summary>
        public static string Title(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            var name = WithoutPackPrefix(Path.GetFileNameWithoutExtension(path), path).Replace('_', ' ').Replace('-', ' ');
            var sb = new StringBuilder(name.Length);
            var start = true;
            foreach (var c in name)
            {
                if (c == ' ')
                {
                    if (!start) sb.Append(' ');
                    start = true;
                    continue;
                }
                sb.Append(start ? char.ToUpper(c, CultureInfo.InvariantCulture) : c);
                start = false;
            }
            var title = sb.ToString().TrimEnd();
            var last = title.LastIndexOf(' ');
            return last > 0 && string.Equals(title.Substring(last + 1), MusicWord, StringComparison.OrdinalIgnoreCase) ? title.Substring(0, last) : title;
        }

        static string WithoutPackPrefix(string name, string path)
        {
            var slash = path.IndexOf('/');
            if (slash <= 0 || name.Length <= slash + 1) return name;
            var separator = name[slash];
            return (separator == '_' || separator == '-') && string.Compare(name, 0, path, 0, slash, StringComparison.OrdinalIgnoreCase) == 0
                ? name.Substring(slash + 1)
                : name;
        }

        /// <summary>Goes by the file extension. Null for anything that isn't a supported image or sound.</summary>
        public static GameAssetKind? KindOf(string path)
        {
            var ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext)) return null;
            ext = ext.ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg") return GameAssetKind.Texture;
            if (ext == ".ogg" || ext == ".wav" || ext == ".mp3" || ext == ".aif" || ext == ".aiff") return GameAssetKind.Audio;
            return null;
        }

        static bool InFolder(string path, string folder)
        {
            if (folder.Length == 0) return true;
            var slash = path.IndexOf('/');
            return slash >= 0 && string.Compare(path, slash + 1, folder, 0, folder.Length, StringComparison.OrdinalIgnoreCase) == 0;
        }

        internal static string WithoutExtension(string path)
        {
            var dot = path.LastIndexOf('.');
            return dot > path.LastIndexOf('/') ? path.Substring(0, dot) : path;
        }

        internal static void ClearPathLists() => pathLists.Clear();

        internal static void RaiseReloaded() => Reloaded?.Invoke();
    }

    /// <summary>Replaceable assets of the open project, which has no built <see cref="PackAssetIndex"/>.</summary>
    public interface IEditorAssetSource
    {
        /// <summary>The virtual path of a project asset, null if it can't be replaced.</summary>
        string PathOf(UnityEngine.Object asset);

        IReadOnlyList<string> Paths();

        UnityEngine.Object Load(string path);
    }
}
