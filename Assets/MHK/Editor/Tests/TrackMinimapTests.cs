using MHK.Race;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class TrackMinimapTests
    {
        GameObject root;
        TrackPath path;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Portal map test");
            path = root.AddComponent<TrackPath>();
            path.closed = true;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(root);

        [TestCase(false)]
        [TestCase(true)]
        public void TransfersCutBothSidesOfTheLoopWithoutSplittingTheGrid(bool reverse)
        {
            // One transfer contains a node. The other lies entirely on the closing edge.
            var nodes = new[] { Node(50, 0), Node(0, 0), Node(0, 60), Node(0, 160), Node(50, 160) };
            if (reverse) System.Array.Reverse(nodes, 1, nodes.Length - 1);
            path.SetNodes(nodes);
            var map = new TrackMinimap(path, new[] { Gate(50, 120), Gate(0, 32), Gate(50, 32), Gate(0, 120) });

            Assert.IsFalse(map.Closed);
            Assert.AreEqual(2, map.SegmentCount);
            Assert.AreEqual(4, map.PointCount(0));
            Assert.AreEqual(4, map.PointCount(1));
            var first = reverse ? 0 : 50;
            var last = 50 - first;
            AssertPoint(map, 0, 0, first, 32);
            AssertPoint(map, 0, 1, first, 0);
            AssertPoint(map, 0, 2, last, 0);
            AssertPoint(map, 0, 3, last, 32);
            AssertPoint(map, 1, 0, last, 120);
            AssertPoint(map, 1, 3, first, 120);
            Assert.AreEqual(0, map.SegmentAt(new Vector3(49, 0, 0)));
            Assert.AreEqual(0, map.SegmentAt(new Vector3(50, 0, 1)));
            Assert.AreEqual(0, map.SegmentAt(new Vector3(3, 1, 32)));
            Assert.AreEqual(-1, map.SegmentAt(new Vector3(0, 1, 60)));
            Assert.AreEqual(1, map.SegmentAt(new Vector3(-3, 1, 120)));
            Assert.AreEqual(1, map.SegmentAt(new Vector3(50, 1, 121)));
            Assert.AreEqual(-1, map.SegmentAt(new Vector3(50, 1, 70)));
        }

        [Test]
        public void GatesOnNodesCutOneStripWithoutDoublingTheEndpoints()
        {
            path.SetNodes(new[] { Node(0, 0), Node(0, 32), Node(0, 120), Node(0, 160), Node(50, 160), Node(50, 0) });
            var map = new TrackMinimap(path, new[] { Gate(0, 120), Gate(0, 32) });

            Assert.IsFalse(map.Closed);
            Assert.AreEqual(6, map.PointCount(0));
            AssertPoint(map, 0, 0, 0, 120);
            AssertPoint(map, 0, 5, 0, 32);
            Assert.AreEqual(-1, map.SegmentAt(new Vector3(0, 1, 80)));
            Assert.AreEqual(0, map.SegmentAt(new Vector3(50, 1, 80)));
        }

        [Test]
        public void UnpairedAndOffRoutePortalsLeaveTheLoopClosed()
        {
            path.SetNodes(new[] { Node(0, 0), Node(0, 160), Node(50, 160), Node(50, 0) });
            var map = new TrackMinimap(path, new[] { Gate(0, 32), Gate(25, 32), Gate(25, 120) });

            Assert.IsTrue(map.Closed);
            Assert.AreEqual(4, map.PointCount(0));
            Assert.AreEqual(0, map.SegmentAt(new Vector3(0, 1, 80)));
        }

        static TrackPath.Node Node(float x, float z) => new() { position = new Vector3(x, 0, z), width = 8f };

        static void AssertPoint(TrackMinimap map, int segment, int index, float x, float z) =>
            Assert.Less(Vector3.Distance(map.GetPoint(segment, index), new Vector3(x, 0, z)), 0.001f);

        TrackZone Gate(float x, float z)
        {
            var go = new GameObject("Gate");
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(new Vector3(x, 2, z), Quaternion.Euler(0, z == 32 ? 0 : 180, 0));
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(12, 8, 4);
            box.isTrigger = true;
            var gate = go.AddComponent<TrackZone>();
            gate.kind = TrackZoneKind.Portal;
            gate.respawnPoint = new GameObject("Exit").transform;
            gate.respawnPoint.SetParent(go.transform, false);
            gate.respawnPoint.position = new Vector3(x, 2, z == 32 ? 120 : 32);
            return gate;
        }
    }
}
