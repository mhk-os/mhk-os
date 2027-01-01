using System.IO;
using System.Text.RegularExpressions;
using MHK.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace MHK.Editor.Tests
{
    public class OldDataTests
    {
        string folder, old, root;

        [SetUp]
        public void SetUp()
        {
            folder = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            old = Path.Combine(folder, "MHK Open Source", "Moorhuhn Kart OSE");
            root = Path.Combine(folder, "MHOS", "Moorhuhn Open Source");
            Directory.CreateDirectory(Path.Combine(old, "Mods", "mhk2"));
            File.WriteAllText(Path.Combine(old, "save.json"), "old save");
            File.WriteAllText(Path.Combine(old, "Player.log"), "old log");
            File.WriteAllText(Path.Combine(old, "settings.json"), "{\"modSources\":[\"mhk-os/more-tracks-mod\",\"other/mhk-os\"]}");
            File.WriteAllText(Path.Combine(old, "Mods", "mhk2", "source.json"), "{\"repo\": \"mhk-os/mhk2-mod\"}");
        }

        [TearDown]
        public void TearDown() => Directory.Delete(folder, true);

        [Test]
        public void EverythingMovesAndModsHaveTheNewOwner()
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "Player.log"), "new log");
            OldData.MoveTo(root);
            Assert.AreEqual("old save", File.ReadAllText(Path.Combine(root, "save.json")));
            Assert.AreEqual("new log", File.ReadAllText(Path.Combine(root, "Player.log")));
            Assert.AreEqual("{\"modSources\":[\"moorhuhn-os/more-tracks-mod\",\"other/mhk-os\"]}", File.ReadAllText(Path.Combine(root, "settings.json")));
            Assert.AreEqual("{\"repo\": \"moorhuhn-os/mhk2-mod\"}", File.ReadAllText(Path.Combine(root, "Mods", "mhk2", "source.json")));
            Assert.IsFalse(Directory.Exists(Path.Combine(folder, "MHK Open Source")));
        }

        [Test]
        public void FoldersWithTheBundleIdMoveToo()
        {
            Directory.Move(old, Path.Combine(folder, "org.mhkose.moorhuhnkart"));
            Directory.Delete(Path.Combine(folder, "MHK Open Source"));
            root = Path.Combine(folder, "org.mhos.game");
            OldData.MoveTo(root);
            Assert.AreEqual("old save", File.ReadAllText(Path.Combine(root, "save.json")));
            Assert.AreEqual(new[] { root }, Directory.GetDirectories(folder));
        }

        [Test]
        public void NewDataIsNotReplaced()
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "save.json"), "new save");
            OldData.MoveTo(root);
            Assert.AreEqual("new save", File.ReadAllText(Path.Combine(root, "save.json")));
            Assert.AreEqual("old save", File.ReadAllText(Path.Combine(old, "save.json")));
        }

        [Test]
        public void OneFolderInTheWayDoesNotStopTheRest()
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "Mods"), "a file where the folder has to go");
            LogAssert.Expect(LogType.Warning, new Regex(@"^\[OldData\]"));
            OldData.MoveTo(root);
            Assert.AreEqual("old save", File.ReadAllText(Path.Combine(root, "save.json")));
            Assert.IsTrue(File.Exists(Path.Combine(old, "Mods", "mhk2", "source.json")));
        }
    }
}
