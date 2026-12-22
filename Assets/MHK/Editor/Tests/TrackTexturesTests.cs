using System.Reflection;
using MHK.Core;
using MHK.Race;
using MHK.Rendering;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class TrackTexturesTests
    {
        static readonly FieldInfo Applied = typeof(GraphicsQuality).GetField("current", BindingFlags.Static | BindingFlags.NonPublic);
        object appliedBefore;
        GameObject track;
        Material scrolling, flipbook, still;

        [SetUp]
        public void SetUp()
        {
            appliedBefore = Applied.GetValue(null);
            var lit = Shader.Find(MHKLitIds.ShaderName);
            scrolling = new Material(lit) { name = "Lava" };
            scrolling.SetVector(MHKLitIds.UVScroll, new Vector4(0f, 0.5f, 0f, 0f));
            flipbook = new Material(lit) { name = "Screen" };
            flipbook.EnableKeyword(MHKLitIds.FlipbookKeyword);
            flipbook.SetVector(MHKLitIds.Flipbook, new Vector4(8f, 12f, 0f, 0f));
            still = new Material(lit) { name = "Stone" };
            track = GameObject.CreatePrimitive(PrimitiveType.Cube);
            track.GetComponent<Renderer>().sharedMaterials = new[] { scrolling, still, flipbook };
        }

        [TearDown]
        public void TearDown()
        {
            TrackTextures.End();
            Applied.SetValue(null, appliedBefore);
            foreach (var o in new Object[] { track, scrolling, flipbook, still }) Object.DestroyImmediate(o);
        }

        static void Choose(GraphicsPreset preset)
        {
            var options = new GraphicsOptions();
            options.SetPreset(preset);
            Applied.SetValue(null, options);
        }

        // What GraphicsQuality.Apply does with the track's textures when the player changes an option.
        static void Change(GraphicsPreset preset)
        {
            Choose(preset);
            foreach (var step in new[] { "Release", "Hold" })
                typeof(TrackTextures).GetMethod(step, BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
        }

        Material[] Shown => track.GetComponent<Renderer>().sharedMaterials;

        [Test]
        public void LowHoldsScrollsAndFlipbooksAtTheirFirstFrameWithoutTouchingTheAssets()
        {
            Choose(GraphicsPreset.Low);
            TrackTextures.Begin();
            Assert.AreEqual(Vector4.zero, Shown[0].GetVector(MHKLitIds.UVScroll));
            Assert.AreEqual("Lava", Shown[0].name);
            Assert.AreSame(still, Shown[1]);
            Assert.AreEqual(new Vector4(8f, 0f, 0f, 0f), Shown[2].GetVector(MHKLitIds.Flipbook));
            Assert.AreEqual(0.5f, scrolling.GetVector(MHKLitIds.UVScroll).y);
            TrackTextures.End();
            Assert.AreEqual(new[] { scrolling, still, flipbook }, Shown);
        }

        [TestCase(GraphicsPreset.Medium)]
        [TestCase(GraphicsPreset.High)]
        public void ChangingThePresetDuringTheRaceStartsAndStopsTheTextures(GraphicsPreset moving)
        {
            Choose(moving);
            TrackTextures.Begin();
            Assert.AreEqual(new[] { scrolling, still, flipbook }, Shown);
            Change(GraphicsPreset.Low);
            Assert.AreNotSame(scrolling, Shown[0]);
            Change(moving);
            Assert.AreEqual(new[] { scrolling, still, flipbook }, Shown);
        }

        [Test]
        public void KartsThatSpawnLaterKeepTheirAnimations()
        {
            Choose(GraphicsPreset.Low);
            TrackTextures.Begin();
            var kart = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                kart.GetComponent<Renderer>().sharedMaterial = flipbook;
                Change(GraphicsPreset.Low);
                Assert.AreSame(flipbook, kart.GetComponent<Renderer>().sharedMaterial);
            }
            finally
            {
                Object.DestroyImmediate(kart);
            }
        }

        [TestCase(ShadowLevel.Low, false)]
        [TestCase(ShadowLevel.High, true)]
        public void SettingsFromBeforeTheOptionFollowTheirTierAndKeepTheirRenderDistance(ShadowLevel shadows, bool moving)
        {
            var options = new GraphicsOptions { version = 4, shadows = shadows, renderDistance = 60 };
            options.MarkCustom();
            options.Upgrade();
            Assert.AreEqual(moving, options.animatedTextures);
            Assert.AreEqual(moving, options.custom.animatedTextures);
            Assert.AreEqual(60, options.renderDistance);
            Assert.AreEqual(60, options.custom.renderDistance);
        }
    }
}
