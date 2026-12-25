using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading;
using MHK.Modding;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class ModSourceReleaseTests
    {
        const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;
        const string OldCommit = "e8d34d2", NewCommit = "e09c752";
        const string OldDate = "2026-11-04T03:15:40Z", NewDate = "2026-11-04T12:28:40Z";

        [Test]
        public void OlderFirstInGitHubResponseStillOffersTheNewerPublishedMod()
        {
            var source = new ModSources.Source
            {
                repo = "tests/" + Guid.NewGuid().ToString("N"),
                kind = ModSources.Kind.Mod, installed = true, installedCommit = OldCommit
            };
            Choose(source, "[" + Release(OldCommit, OldDate, 10) + "," + Release(NewCommit, NewDate, 20) + "]",
                (10, Manifest(OldCommit, 22)), (20, Manifest(NewCommit, 25)));

            Assert.AreEqual(NewCommit, source.latestCommit);
            Assert.AreEqual(ModSources.State.UpdateAvailable, Evaluate(source));
        }

        [TestCase(OldCommit, ModSources.State.UpdateAvailable)]
        [TestCase(NewCommit, ModSources.State.UpToDate)]
        public void OnlyReleasesThisGameCanLoadAffectUpdates(string installed, ModSources.State expected)
        {
            var source = new ModSources.Source
            {
                repo = "tests/" + Guid.NewGuid().ToString("N"),
                kind = ModSources.Kind.Mod, installed = true, installedCommit = installed
            };
            Choose(source, "[" + Release(OldCommit, OldDate, 10) + "," +
                Release("fffffff", "2026-11-04T13:00:00Z", 30) + "," + Release(NewCommit, NewDate, 20) + "]",
                (10, Manifest(OldCommit, 22)), (20, Manifest(NewCommit, 25)),
                (30, Manifest("fffffff", 26, ModSdk.ApiLevel + 1)));

            Assert.AreEqual(NewCommit, source.latestCommit);
            Assert.AreEqual(expected, Evaluate(source));
        }

        [TestCase(true, ModSources.State.UpToDate)]
        [TestCase(false, ModSources.State.NeedsNewerGame)]
        public void OnlyNewerGamesHaveDownloadsOnTheReleasePage(bool installed, ModSources.State expected)
        {
            var source = new ModSources.Source { kind = ModSources.Kind.Mod, installed = installed, installedCommit = installed ? OldCommit : null };
            Choose(source, "[" + Release(NewCommit, NewDate, 20) + "]", (20, Manifest(NewCommit, 26, ModSdk.ApiLevel + 1)));

            Assert.IsNull(source.latestCommit);
            Assert.AreEqual(expected, Evaluate(source));
        }

        [TestCase(ModSdk.ApiLevel, ModSources.State.UpToDate)]
        [TestCase(ModSdk.OldestApiLevel - 1, ModSources.State.UpdateAvailable)]
        public void RebuildOfSameCommitOnlyReplacesIncompatibleInstall(int installedApi, ModSources.State expected)
        {
            var source = new ModSources.Source { repo = "tests/" + Guid.NewGuid().ToString("N"), kind = ModSources.Kind.Mod };
            var folder = TempFolder();
            try
            {
                File.WriteAllText(Path.Combine(folder.FullName, ModSources.SourceFile), "{\"repo\":\"" + source.repo + "\"}");
                File.WriteAllText(Path.Combine(folder.FullName, ModSources.ManifestFile), Manifest(OldCommit, 22, installedApi));
                typeof(ModSources).GetMethod("ReadInstalledMod", PrivateStatic).Invoke(null, new object[] { source, folder.FullName });
                Choose(source, "[" + Release(OldCommit, NewDate, 20) + "]", (20, Manifest(OldCommit, 25)));

                Assert.AreEqual(expected, Evaluate(source));
            }
            finally
            {
                folder.Delete(true);
            }
        }

        [TestCase(ModSdk.ApiLevel + 1, false)]
        [TestCase(ModSdk.OldestApiLevel - 1, false)]
        [TestCase(ModSdk.ApiLevel, true)]
        public void PendingUpdateOnlyReplacesInstalledModInMatchingGame(int api, bool applied)
        {
            var root = TempFolder();
            try
            {
                var installed = root.CreateSubdirectory("mhke");
                var pending = root.CreateSubdirectory(".mhke.pending");
                var file = Path.Combine(installed.FullName, ModSources.ManifestFile);
                var old = Manifest(OldCommit, 22);
                var update = Manifest(NewCommit, 25, api);
                File.WriteAllText(file, old);
                File.WriteAllText(Path.Combine(pending.FullName, ModSources.ManifestFile), update);

                typeof(ModSources).GetMethod("ApplyHidden", PrivateStatic).Invoke(null,
                    new object[] { ModSources.Kind.Mod, root.FullName, "mhke", ".pending", pending.FullName });

                Assert.AreEqual(applied ? update : old, File.ReadAllText(file));
                Assert.AreEqual(!applied, Directory.Exists(pending.FullName));
            }
            finally
            {
                root.Delete(true);
            }
        }

        [Test]
        public void AssetPacksAlsoUsePublicationTimeInsteadOfResponseOrder()
        {
            var source = new ModSources.Source
            {
                repo = "tests/" + Guid.NewGuid().ToString("N"), kind = ModSources.Kind.AssetPack
            };
            Choose(source, "[" + Release("older-pack", OldDate, 10, false) + "," +
                Release("newer-pack", NewDate, 20, false) + "]");

            Assert.AreEqual("newer-pack", source.latestCommit);
            Assert.AreEqual(ModSources.State.NotInstalled, Evaluate(source));
        }

        static DirectoryInfo TempFolder() => Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")));

        static string Release(string tag, string published, long manifestId, bool mod = true) =>
            "{\"tag_name\":\"" + tag + "\",\"published_at\":\"" + published + "\",\"assets\":[" +
            (mod ? Asset("mod.json", manifestId) + "," : "") + Asset("pack.zip", manifestId + 1) + "]}";

        static string Asset(string name, long id) =>
            "{\"id\":" + id + ",\"name\":\"" + name + "\",\"browser_download_url\":\"https://example.invalid/" + id + "\"}";

        static string Manifest(string commit, int sdkBuild, int api = ModSdk.ApiLevel) =>
            "{\"packId\":\"mhke\",\"commit\":\"" + commit + "\",\"sdkBuild\":" + sdkBuild + ",\"sdkApi\":" + api +
            ",\"targets\":{\"StandaloneOSX\":\"pack.zip\",\"StandaloneWindows64\":\"pack.zip\"," +
            "\"StandaloneLinux64\":\"pack.zip\",\"Android\":\"pack.zip\",\"iOS\":\"pack.zip\"}}";

        static void Choose(ModSources.Source source, string body, params (long id, string json)[] manifests)
        {
            var type = typeof(ModSources);
            var cache = Activator.CreateInstance(type.GetNestedType("RepoCache", BindingFlags.NonPublic), true);
            var entries = (IList)cache.GetType().GetField("manifests").GetValue(cache);
            var manifestType = type.GetNestedType("CachedManifest", BindingFlags.NonPublic);
            foreach (var (id, json) in manifests)
            {
                var entry = Activator.CreateInstance(manifestType, true);
                manifestType.GetField("assetId").SetValue(entry, id);
                manifestType.GetField("json").SetValue(entry, json);
                entries.Add(entry);
            }
            var releases = type.GetMethod("ParseReleases", PrivateStatic).Invoke(null, new object[] { body });
            var pending = (Awaitable)type.GetMethod("ChooseAsync", PrivateStatic)
                .Invoke(null, new[] { source, releases, cache, CancellationToken.None });
            pending.GetAwaiter().GetResult();
        }

        static ModSources.State Evaluate(ModSources.Source source) =>
            (ModSources.State)typeof(ModSources).GetMethod("Evaluate", PrivateStatic).Invoke(null, new object[] { source });
    }
}
