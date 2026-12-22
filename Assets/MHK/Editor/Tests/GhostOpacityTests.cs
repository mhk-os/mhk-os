using System.Reflection;
using MHK.Ghosts;
using MHK.Karts;
using MHK.Race;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class GhostOpacityTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root;
        Kart player;
        GhostPlayer ghost;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Time trial");
            var race = root.AddComponent<RaceManager>();
            player = new GameObject("Player").AddComponent<Kart>();
            player.transform.SetParent(root.transform, false);
            typeof(RaceManager).GetProperty(nameof(RaceManager.LocalPlayer)).SetValue(race, player);
            ghost = new GameObject("Ghost").AddComponent<GhostPlayer>();
            ghost.transform.SetParent(root.transform, false);
            typeof(GhostPlayer).GetField("race", Private).SetValue(ghost, race);
            typeof(GhostPlayer).GetField("baseOpacity", Private).SetValue(ghost, 0.45f);
            typeof(GhostPlayer).GetProperty(nameof(GhostPlayer.Data)).SetValue(ghost, new GhostData
            {
                frames = new[] { new GhostFrame { rotation = Quaternion.identity, opacity = 1f } },
            });
            ghost.Resync(0);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        [Test]
        public void PassingThroughThePlayerFadesImmediatelyAndRecovers()
        {
            var visual = new KartSeeThrough(ghost.transform, ghost, System.Array.Empty<Renderer>());
            player.transform.position = Vector3.forward * 10f;
            Assert.AreEqual(0.45f, ghost.Opacity);
            player.transform.position = Vector3.forward * 5f;
            Assert.That(ghost.Opacity, Is.InRange(0.06f, 0.44f));
            player.transform.position = Vector3.forward;
            visual.UpdateFade(ghost.Opacity, 1f / 60f);
            Assert.AreEqual(0.05f, visual.ShownOpacity);
            player.transform.position = Vector3.zero;
            Assert.AreEqual(0.05f, ghost.Opacity);
            player.transform.position = Vector3.back * 10f;
            visual.UpdateFade(ghost.Opacity, 1f);
            Assert.AreEqual(0.45f, visual.ShownOpacity);
        }

        [Test]
        public void SpectatedReplayKeepsRecordedOpacityAtContact()
        {
            typeof(GhostPlayer).GetProperty(nameof(GhostPlayer.Spectated)).SetValue(ghost, true);
            typeof(GhostPlayer).GetField("baseOpacity", Private).SetValue(ghost, 1f);
            ghost.Data.frames[0].opacity = 0.8f;
            ghost.Resync(0);
            Assert.AreEqual(0.8f, ghost.Opacity);
        }
    }
}
