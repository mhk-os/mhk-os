using MHK.Race;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class WorldSkyDomeTests
    {
        [TestCase("tincan", true)]
        [TestCase("MHK3", true)]
        [TestCase("mhkt", true)]
        [TestCase("mhk2", false)]
        [TestCase("mhke", false)]
        [TestCase(null, false)]
        public void OnlyWorldSkyGamesConvertLegacyFollowers(string game, bool expected)
        {
            Assert.AreEqual(expected, WorldSkyDome.IsWorldSkyGame(game));
        }

        [Test]
        public void PortalRendersDestinationAndThenRestoresViewerSkyAndWeatherCover()
        {
            var root = new GameObject("Skies");
            try
            {
                MeshRenderer Shell(string name)
                {
                    var child = new GameObject(name);
                    child.transform.SetParent(root.transform, false);
                    return child.AddComponent<MeshRenderer>();
                }
                var sky = root.AddComponent<WorldSkyDome>();
                var main = sky.defaultSky = Shell("Outside");
                var reef = Shell("Reef");
                var hill = Shell("Hill");
                var dry = new Bounds(Vector3.left * 10, Vector3.one * 8);
                var wet = new Bounds(Vector3.right * 10, Vector3.one * 8);
                sky.regions = new[]
                {
                    new WorldSkyDome.Region { bounds = dry, sky = reef, sheltered = true },
                    new WorldSkyDome.Region { bounds = wet, sky = hill }
                };
                sky.SetView(dry.center);
                Assert.IsTrue(reef.enabled && !hill.enabled && !main.enabled);
                sky.SetView(wet.center);
                Assert.IsTrue(hill.enabled && !reef.enabled && !main.enabled);
                sky.SetView(dry.center);
                Assert.IsTrue(reef.enabled && !hill.enabled && !main.enabled);
                sky.SetView(Vector3.zero);
                Assert.IsTrue(main.enabled && !reef.enabled && !hill.enabled);
                CollectionAssert.AreEqual(new[] { dry }, sky.ShelteredRegions);
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [Test]
        public void LegacyFollowerRestoresAuthoredPlacementAfterMovingAndShrinking()
        {
            var dome = new GameObject("Legacy sky");
            var shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            try
            {
                shell.transform.SetParent(dome.transform, false);
                shell.transform.localScale = Vector3.one * 100f;
                var position = new Vector3(12f, 34f, 56f);
                var scale = new Vector3(2f, 3f, 4f);
                dome.transform.localPosition = position;
                dome.transform.localScale = scale;
                var follow = dome.AddComponent<FollowCameraPosition>();

                follow.Place(new Vector3(500f, 600f, 700f), 10f);
                Assert.AreNotEqual(position, dome.transform.localPosition);
                Assert.AreNotEqual(scale, dome.transform.localScale);

                follow.RestorePlacement();
                Assert.AreEqual(position, dome.transform.localPosition);
                Assert.AreEqual(scale, dome.transform.localScale);
            }
            finally
            {
                Object.DestroyImmediate(dome);
            }
        }
    }
}
