using System;
using System.IO;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>
    /// Takes over the data of builds up to 43. The game was called Moorhuhn Kart OSE then, so its data folder had another
    /// name, and the mods came from another GitHub owner.
    /// <para>The folder is usually in one with the name of the company. On macOS, Unity uses the bundle id as the name if
    /// that folder does not exist, which is the case for most players.</para>
    /// </summary>
    public static class OldData
    {
        const string Company = "MHK Open Source", Product = "Moorhuhn Kart OSE", BundleId = "org.mhkose.moorhuhnkart";
        const string OldOwner = "\"mhk-os/", Owner = "\"moorhuhn-os/";

        /// <summary>Moves the old data into the folder of this build. What the folder already has stays as it is.</summary>
        public static void MoveTo(string root)
        {
            var old = Find(root);
            if (old == null) return;
            Directory.CreateDirectory(root);
            // The files with the progress and the settings come first. What is in use now moves at the next start.
            foreach (var file in Directory.GetFiles(old)) Try(() => MoveFile(file, Path.Combine(root, Path.GetFileName(file))));
            foreach (var folder in Directory.GetDirectories(old)) Try(() => MoveFolder(folder, Path.Combine(root, Path.GetFileName(folder))));
            Try(() => ChangeOwners(root));
            Try(() => DeleteIfEmpty(old));
            if (Path.GetFileName(old) == Product) Try(() => DeleteIfEmpty(Path.GetDirectoryName(old)));
            Debug.Log($"[OldData] Took over the data from {old}.");
        }

        static string Find(string root)
        {
            foreach (var place in new[] { Path.Combine(root, ".."), Path.Combine(root, "..", "..") })
                foreach (var name in new[] { Path.Combine(Company, Product), BundleId })
                {
                    var folder = Path.GetFullPath(Path.Combine(place, name));
                    if (Directory.Exists(folder)) return folder;
                }
            return null;
        }

        static void Try(Action action)
        {
            try
            {
                action();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Debug.LogWarning($"[OldData] {e.Message}");
            }
        }

        static void MoveFile(string from, string to)
        {
            if (!File.Exists(to)) File.Move(from, to);
            else if (from.EndsWith(".log")) File.Delete(from);
        }

        static void MoveFolder(string from, string to)
        {
            if (!Directory.Exists(to)) Directory.Move(from, to);
        }

        static void ChangeOwners(string root)
        {
            ChangeOwner(Path.Combine(root, "settings.json"));
            foreach (var name in new[] { DataPaths.ModsFolder, DataPaths.AssetPacksFolder })
            {
                var folder = Path.Combine(root, name);
                if (!Directory.Exists(folder)) continue;
                foreach (var mod in Directory.GetDirectories(folder)) ChangeOwner(Path.Combine(mod, "source.json"));
            }
        }

        static void ChangeOwner(string file)
        {
            if (!File.Exists(file)) return;
            var text = File.ReadAllText(file);
            if (text.Contains(OldOwner)) File.WriteAllText(file, text.Replace(OldOwner, Owner));
        }

        static void DeleteIfEmpty(string folder)
        {
            if (Directory.GetFileSystemEntries(folder).Length == 0) Directory.Delete(folder);
        }
    }
}
