using System.Collections.Generic;
using MHK.Race;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Tests
{
    /// <summary>
    /// The light budget of the lower graphics tiers (<see cref="TrackLights"/>) on lights in front of a camera. A wide light
    /// reaches the camera, so it shades the whole screen and costs a full light per pixel.
    /// </summary>
    public class TrackLightsTests
    {
        const float WideRange = 100f, LanternIntensity = 500f;
        // Longer than any fade, so a step settles every light.
        const float Settled = 10f;
        static readonly Color Red = new(1f, 0f, 0.05f);
        static readonly Scene[] NoOverlays = { };

        Scene scene;
        Camera cam;

        [SetUp]
        public void SetUp()
        {
            scene = EditorSceneManager.NewPreviewScene();
            cam = new GameObject("Camera").AddComponent<Camera>();
            SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
            cam.fieldOfView = 60f;
            cam.aspect = 16f / 9f;
        }

        [TearDown]
        public void TearDown()
        {
            TrackLights.End();
            EditorSceneManager.ClosePreviewScene(scene);
        }

        [Test]
        public void LowBudgetLightsOnlyTheNearestWideLights()
        {
            var wide = WideLights(6);
            TrackLights.Begin(scene, NoOverlays);
            TrackLights.Tick(cam, 2f, Settled);
            Assert.AreEqual(new[] { true, true, false, false, false, false }, Lit(wide));
            Assert.AreEqual(Red, wide[0].color);
            Assert.AreEqual(Red, wide[1].color);
        }

        [Test]
        public void SmallLightsFillWhatTheWideLightsLeave()
        {
            var wide = WideLights(3);
            var flames = new[]
            {
                Add(new Vector3(-2f, 0f, 40f), 1f, 6f),
                Add(new Vector3(0f, 0f, 40f), 1f, 6f),
                Add(new Vector3(2f, 0f, 40f), 1f, 6f),
            };
            TrackLights.Begin(scene, NoOverlays);
            // 2 wide lights leave half a light per pixel, too little for the third but room for the flames.
            TrackLights.Tick(cam, 2.5f, Settled);
            Assert.AreEqual(new[] { true, true, false }, Lit(wide));
            Assert.AreEqual(new[] { true, true, true }, Lit(flames));
        }

        [Test]
        public void BakedAndSwitchedOffLightsAreLeftAlone()
        {
            var baked = Add(new Vector3(0f, 0f, 1f), WideRange, LanternIntensity);
            baked.bakingOutput = new LightBakingOutput { isBaked = true, lightmapBakeType = LightmapBakeType.Baked };
            var off = Add(new Vector3(0f, 0f, 2f), WideRange, LanternIntensity);
            off.enabled = false;
            var wide = WideLights(3);
            TrackLights.Begin(scene, NoOverlays);
            TrackLights.Tick(cam, 1f, Settled);
            Assert.IsTrue(baked.enabled);
            Assert.IsFalse(off.enabled);
            Assert.AreEqual(new[] { true, false, false }, Lit(wide));
            TrackLights.End();
            Assert.IsFalse(off.enabled);
        }

        [Test]
        public void NoBudgetAndTheRaceEndLightEveryLightAgain()
        {
            var wide = WideLights(4);
            TrackLights.Begin(scene, NoOverlays);
            TrackLights.Tick(cam, 1f, Settled);
            Assert.AreEqual(new[] { true, false, false, false }, Lit(wide));
            TrackLights.Tick(cam, 0f, Settled);
            AssertAuthored(wide);
            TrackLights.Tick(cam, 1f, Settled);
            TrackLights.End();
            AssertAuthored(wide);
        }

        [Test]
        public void DroppedLightsDimBeforeTurningOff()
        {
            var wide = WideLights(2);
            TrackLights.Begin(scene, NoOverlays);
            TrackLights.Tick(cam, 1f, 0.01f);
            Assert.IsTrue(wide[1].enabled);
            Assert.Less(wide[1].color.r, Red.r);
            Assert.Greater(wide[1].color.r, 0f);
            TrackLights.Tick(cam, 1f, Settled);
            Assert.IsFalse(wide[1].enabled);
            Assert.AreEqual(Red, wide[0].color);
        }

        // Lanterns 5 m apart straight ahead, the nearest first.
        Light[] WideLights(int count)
        {
            var lights = new Light[count];
            for (var i = 0; i < count; i++) lights[i] = Add(new Vector3(0f, 0f, 5f * (i + 1)), WideRange, LanternIntensity);
            return lights;
        }

        Light Add(Vector3 position, float range, float intensity)
        {
            var go = new GameObject("Light");
            SceneManager.MoveGameObjectToScene(go, scene);
            go.transform.position = position;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = range;
            light.intensity = intensity;
            light.color = Red;
            return light;
        }

        static bool[] Lit(IReadOnlyList<Light> lights)
        {
            var lit = new bool[lights.Count];
            for (var i = 0; i < lit.Length; i++) lit[i] = lights[i].enabled;
            return lit;
        }

        static void AssertAuthored(IEnumerable<Light> lights)
        {
            foreach (var light in lights)
            {
                Assert.IsTrue(light.enabled);
                Assert.AreEqual(Red, light.color);
            }
        }
    }
}
