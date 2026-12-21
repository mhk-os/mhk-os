using MHK.Assets;
using MHK.Audio;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class ChampionshipMusicTests
    {
        [Test]
        public void Highscore_IsPlayableFromCoreWithoutLoadingAnyModBundles()
        {
            const string path = "core/Music/core_highscore.ogg";
            CollectionAssert.Contains(GameAssets.Paths(GameAssetKind.Audio, MusicLibrary.Folder), path);
            var clip = GameAssets.EditorSource.Load(path) as AudioClip;
            Assert.IsNotNull(clip);
            Assert.Greater(clip.length, 0f);
        }
    }
}
