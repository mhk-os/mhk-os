using System;
using MHK.Editor.Tracks;
using MHK.Online;
using MHK.Powerups;
using MHK.Race;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MHK.Tests
{
    public class RacePlanTests
    {
        Scene scene;
        string path;

        [TearDown]
        public void TearDown()
        {
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            if (path != null) AssetDatabase.DeleteAsset(path);
        }

        T Spawn<T>(string name) where T : Component
        {
            var go = new GameObject(name);
            SceneManager.MoveGameObjectToScene(go, scene);
            return go.AddComponent<T>();
        }

        [Test]
        public void BakePreservesIdsAcrossMovesAndReordering()
        {
            // The test runner owns an untitled scene. Only a saved copy has persistent object IDs.
            path = AssetDatabase.GenerateUniqueAssetPath("Assets/OnlineRacePlanTest.unity");
            var fixture = new GameObject("Online ID fixture");
            try
            {
                var a = new GameObject("Shared name");
                a.transform.SetParent(fixture.transform);
                a.AddComponent<ItemBox>().gameplayId = "authored.start";
                var b = new GameObject("Shared name");
                b.transform.SetParent(fixture.transform);
                b.AddComponent<ItemBox>();
                b.SetActive(false);
                fixture.AddComponent<CollapsingBridge>();
                Assert.IsTrue(EditorSceneManager.SaveScene(fixture.scene, path, true));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(fixture);
            }
            scene = EditorSceneManager.OpenPreviewScene(path);
            var root = Array.Find(scene.GetRootGameObjects(), go => go.name == "Online ID fixture");
            var box = root.transform.GetChild(0).GetComponent<ItemBox>();
            var other = root.transform.GetChild(1).GetComponent<ItemBox>();
            var bridge = root.GetComponent<CollapsingBridge>();
            Assert.IsTrue(TrackObjectIds.Bake(scene));
            var boxId = other.gameplayId;
            var bridgeId = bridge.gameplayId;
            Assert.IsTrue(StableOrder.ValidId(boxId));
            Assert.IsTrue(StableOrder.ValidId(bridgeId));
            Assert.AreNotEqual(boxId, bridgeId);
            other.transform.SetAsFirstSibling();
            other.transform.position = Vector3.left;
            Assert.IsFalse(TrackObjectIds.Bake(scene));
            Assert.AreEqual("authored.start", box.gameplayId);
            Assert.AreEqual(boxId, other.gameplayId);
            Assert.AreEqual(bridgeId, bridge.gameplayId);
            bridge.gameplayId = boxId;
            StringAssert.Contains(boxId, Assert.Throws<InvalidOperationException>(() => TrackObjectIds.Bake(scene)).Message);
        }

        [Test]
        public void LegacyTrackReorderingKeepsAnchorsAndDoesNotMaskMissingAuthoredIds()
        {
            scene = EditorSceneManager.NewPreviewScene();
            var a = Spawn<ItemBox>("Box");
            var b = Spawn<ItemBox>("Box");
            var boxes = new[] { a, b };
            var bridges = Array.Empty<CollapsingBridge>();
            b.transform.position = Vector3.left;
            StableOrder.IdentifyLegacyTrack(boxes, bridges);
            var first = a.gameplayId;
            var second = b.gameplayId;
            Assert.IsTrue(StableOrder.ValidId(second));
            Assert.AreNotEqual(first, second);
            a.gameplayId = b.gameplayId = "";
            b.transform.position += Vector3.left * 0.001f;
            Array.Reverse(boxes);
            StableOrder.IdentifyLegacyTrack(boxes, bridges);
            Assert.AreEqual(first, a.gameplayId);
            Assert.AreEqual(second, b.gameplayId);
            a.gameplayId = "authored";
            b.gameplayId = "";
            StableOrder.IdentifyLegacyTrack(boxes, bridges);
            Assert.AreEqual("", b.gameplayId);
        }

        [Test]
        public void ResolvesCoincidentBoxesByWireIdAndRejectsAmbiguity()
        {
            scene = EditorSceneManager.NewPreviewScene();
            var a = Spawn<ItemBox>("Box");
            var b = Spawn<ItemBox>("Box");
            a.gameplayId = "start";
            b.gameplayId = "finish";
            var boxes = new[] { b, a };
            var plan = new[] { new ItemBoxInfo { id = "start" }, new ItemBoxInfo { id = "finish" } };
            string Resolve(out ItemBox[] result) => StableOrder.Resolve(boxes, x => x.gameplayId, plan, x => x.id, "box", out result);
            Assert.IsNull(Resolve(out var resolved));
            Assert.AreSame(a, resolved[0]);
            Assert.AreSame(b, resolved[1]);
            plan[1].id = "arch";
            StringAssert.Contains("arch", Resolve(out _));
            plan[1].id = "start";
            StringAssert.Contains("start", Resolve(out _));
            plan[1].id = "finish";
            b.gameplayId = "start";
            StringAssert.Contains("start", Resolve(out _));
            b.gameplayId = "";
            StringAssert.Contains("Box", Resolve(out _));
        }
    }
}
