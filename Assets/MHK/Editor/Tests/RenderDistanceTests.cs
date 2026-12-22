using System.Reflection;
using MHK.Core;
using MHK.Race;
using MHK.Rendering;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class RenderDistanceTests
    {
        const float FarClip = 1000f;
        static readonly FieldInfo Applied = typeof(GraphicsQuality).GetField("current", BindingFlags.Static | BindingFlags.NonPublic);
        object appliedBefore;
        GameObject root;
        Camera camera;
        TrackRuntime runtime;

        [SetUp]
        public void SetUp()
        {
            appliedBefore = Applied.GetValue(null);
            Applied.SetValue(null, null);
            root = new GameObject("Track");
            runtime = root.AddComponent<TrackRuntime>();
            camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform);
            camera.farClipPlane = FarClip;
        }

        [TearDown]
        public void TearDown()
        {
            Call("End");
            Object.DestroyImmediate(root);
            Applied.SetValue(null, appliedBefore);
        }

        static void Call(string method, params object[] arguments) =>
            typeof(TrackRuntime).Assembly.GetType("MHK.Race.RenderDistance")
                .GetMethod(method, BindingFlags.Static | BindingFlags.Public).Invoke(null, arguments);

        // Where the shader's fade is complete.
        static float FogEnd()
        {
            var fog = Shader.GetGlobalVector(MHKLitIds.ViewFog);
            return fog.x + 1f / fog.y;
        }

        void AddCube(int layer, Vector3 size)
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.transform.SetParent(root.transform);
            cube.transform.localScale = size;
            cube.layer = layer;
        }

        [Test]
        public void SceneryIsCulledOnlyOnceItsNearestEdgeIsInFullFog()
        {
            var size = new Vector3(48f, 20f, 48f);
            AddCube(GameLayers.Scenery, size);
            AddCube(GameLayers.Default, size * 10f);
            runtime.renderDistance = 300f;
            Call("Begin", camera, runtime);
            Assert.AreEqual(300f, FogEnd(), 0.01f);
            var distances = camera.layerCullDistances;
            Assert.IsTrue(camera.layerCullSpherical);
            Assert.AreEqual(300f + size.magnitude / 2f, distances[GameLayers.Scenery], 0.01f);
            Assert.Zero(distances[GameLayers.Default], "The ground and the sky are always drawn");
            Assert.Zero(distances[GameLayers.Track]);
        }

        [TestCase(GraphicsPreset.Low, 300f)]
        [TestCase(GraphicsPreset.Medium, 400f)]
        [TestCase(GraphicsPreset.High, 600f)]
        public void PresetsScaleTheTracksDistanceDuringTheRace(GraphicsPreset preset, float expected)
        {
            runtime.renderDistance = 400f;
            Call("Begin", camera, runtime);
            var options = new GraphicsOptions();
            options.SetPreset(preset);
            Applied.SetValue(null, options);
            Call("Refresh");
            Assert.AreEqual(expected, FogEnd(), 0.01f);
            Assert.AreEqual(expected, camera.layerCullDistances[GameLayers.Scenery], 0.01f);
        }

        [Test]
        public void OlderSettingsTakeTheDistanceOfTheirTierAndKeepTheirMenuAnimations()
        {
            var options = new GraphicsOptions { version = 3, animateUi = false, shadows = ShadowLevel.High };
            options.MarkCustom();
            options.custom.renderDistance = 0;
            options.Upgrade();
            Assert.AreEqual(150, options.renderDistance);
            Assert.AreEqual(150, options.custom.renderDistance);
            Assert.IsFalse(options.animateUi);
            options.renderDistance = 60;
            options.Upgrade();
            Assert.AreEqual(60, options.renderDistance);
        }

        [TestCase(0f)]
        [TestCase(FarClip * 2f)]
        public void WithoutAShorterDistanceTheFogClosesAtTheFarClipPlane(float distance)
        {
            AddCube(GameLayers.Scenery, Vector3.one);
            runtime.renderDistance = distance;
            Call("Begin", camera, runtime);
            Assert.AreEqual(FarClip, FogEnd(), 0.01f);
            Assert.Zero(camera.layerCullDistances[GameLayers.Scenery]);
        }
    }
}
