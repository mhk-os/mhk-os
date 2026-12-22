using System.Collections.Generic;
using System.Reflection;
using MHK.Karts;
using MHK.Modding;
using MHK.Powerups;
using MHK.Race;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MHK.Tests
{
    public class HazardPassageTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly Vector3 Origin = new(20000, 500, 20000);
        readonly List<TrackHazard> hazards = new();
        GameObject root;
        Kart kart;
        StatusEffectDefinition buff, squash, spin;
        Transform fx, oldFx;
        int oldCount;
        PropAnimator group;
        AnimationClip clip;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Hazard test");
            root.transform.position = Origin;
            kart = Child("Kart").AddComponent<Kart>();
            Invoke(kart, "Awake");
            Invoke(kart.Physics, "Awake");
            Invoke(kart.Effects, "Awake");
            kart.Physics.Profile = AssetDatabase.LoadAssetAtPath<KartPhysicsProfile>("Packages/org.mhkose.sdk/Settings/DefaultKartPhysics.asset");
            buff = ScriptableObject.CreateInstance<StatusEffectDefinition>();
            buff.name = "Pass";
            buff.hostile = false;
            buff.hazardBurst = Child("Burst");
            squash = ScriptableObject.CreateInstance<StatusEffectDefinition>();
            squash.name = "Squash";
            squash.hostile = false;
            squash.verticalScale = 0.3f;
            oldFx = (Transform)typeof(PowerupFx).GetField("root", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            fx = PowerupFx.Root;
            oldCount = fx.childCount;
        }

        [TearDown]
        public void TearDown()
        {
            Invoke(kart.Physics, "OnDisable");
            Invoke(kart.Physics, "OnDestroy");
            if (group != null) Invoke(group, "OnDisable");
            foreach (var h in hazards) Invoke(h, "OnDisable");
            hazards.Clear();
            if (fx != oldFx)
            {
                Object.DestroyImmediate(fx.gameObject);
                typeof(PowerupFx).GetField("root", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, oldFx);
            }
            else while (fx.childCount > oldCount) Object.DestroyImmediate(fx.GetChild(oldCount).gameObject);
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(buff);
            Object.DestroyImmediate(squash);
            if (spin != null) Object.DestroyImmediate(spin);
            if (clip != null) Object.DestroyImmediate(clip);
        }

        [TestCase(HazardKind.Stomp)]
        [TestCase(HazardKind.Solid)]
        public void SolidPairsAreIgnoredOnlyForTheProtectedKartUntilClear(HazardKind kind)
        {
            var h = Machine("Press", kind);
            var press = h.GetComponent<BoxCollider>();
            var wall = Child("Wall").AddComponent<BoxCollider>();
            wall.gameObject.AddComponent<TrackSurface>().kind = SurfaceKind.Wall;
            var ordinary = Child("Other kart").AddComponent<BoxCollider>();
            ordinary.gameObject.AddComponent<Rigidbody>();
            var chassis = kart.Physics.Chassis;
            kart.Effects.Apply(buff);
            Assert.IsTrue(Physics.GetIgnoreCollision(chassis, press));
            Assert.IsFalse(Physics.GetIgnoreCollision(chassis, wall));
            Assert.IsFalse(Physics.GetIgnoreCollision(ordinary, press));
            Step();
            kart.Effects.Remove(buff);
            Step();
            Assert.IsTrue(Physics.GetIgnoreCollision(chassis, press));
            Assert.AreEqual(1, fx.childCount - oldCount);
            kart.Physics.Teleport(Origin + Vector3.forward * 10, Quaternion.identity);
            Step();
            Assert.IsFalse(Physics.GetIgnoreCollision(chassis, press));
        }

        [Test]
        public void WheelsStopRidingTheMachineButStillRestOnTheRoad()
        {
            var h = Machine("Lift", HazardKind.Solid);
            h.GetComponent<BoxCollider>().size = new Vector3(10, 1, 10);
            // Put both faces just inside the tyre so the test doesn't depend on speculative contact impulses.
            h.transform.position = Origin - Vector3.up * (kart.Physics.RestHeight + 0.48f);
            Step();
            Assert.Greater(kart.Physics.ContactCount, 0);
            kart.Effects.Apply(buff);
            Step();
            Assert.AreEqual(0, kart.Physics.ContactCount);
            var road = Child("Road").AddComponent<BoxCollider>();
            road.size = new Vector3(10, 1, 10);
            road.transform.position = h.transform.position - Vector3.up * 0.005f;
            Step();
            Assert.Greater(kart.Physics.ContactCount, 0);
        }

        [Test]
        public void TouchSkipsSquashUntilExitThenHitsAnUnprotectedKart()
        {
            var h = Machine("Roller", HazardKind.Touch);
            typeof(TrackHazard).GetField("effect", Private).SetValue(h, squash);
            typeof(TrackHazard).GetField("effectResolved", Private).SetValue(h, true);
            kart.Effects.Apply(buff);
            Step();
            Invoke(h, "Touch", kart.Physics.Chassis);
            Assert.AreEqual(1f, kart.Effects.VerticalScale);
            kart.Effects.Remove(buff);
            Step();
            Invoke(h, "Touch", kart.Physics.Chassis);
            Assert.AreEqual(1f, kart.Effects.VerticalScale);
            kart.Physics.Teleport(Origin + Vector3.right * 5, Quaternion.identity);
            Step();
            kart.Physics.Teleport(Origin, Quaternion.identity);
            Step();
            Invoke(h, "Touch", kart.Physics.Chassis);
            Assert.AreEqual(squash.verticalScale, kart.Effects.VerticalScale);
        }

        [Test]
        public void RespawnGivesTimeToClearOnlyTheRollerThatHitYou()
        {
            var first = Machine("First", HazardKind.Touch);
            var second = Machine("Second", HazardKind.Touch);
            squash.respawnOnEnd = true;
            foreach (var roller in hazards)
            {
                typeof(TrackHazard).GetField("effect", Private).SetValue(roller, squash);
                typeof(TrackHazard).GetField("effectResolved", Private).SetValue(roller, true);
            }

            Invoke(first, "Touch", kart.Physics.Chassis);
            Assert.IsTrue(kart.Effects.HasRespawnPending);
            Invoke(kart.Physics, "UpdateHazardPassage", null, 3f);
            kart.Effects.ClearForRespawn();
            Invoke(kart.Physics, "UpdateHazardPassage", null, 1f);
            Invoke(first, "Touch", kart.Physics.Chassis);
            Assert.IsFalse(kart.Effects.HasRespawnPending);

            Invoke(kart.Physics, "UpdateHazardPassage", null, 2f);
            Invoke(first, "Touch", kart.Physics.Chassis);
            Assert.IsTrue(kart.Effects.HasRespawnPending);
            kart.Effects.ClearForRespawn();
            Invoke(second, "Touch", kart.Physics.Chassis);
            Assert.IsTrue(kart.Effects.HasRespawnPending);
        }

        [Test]
        public void BumperOnlyChangesOutwardSpeedAndDoesNotStackKicks()
        {
            var post = Machine("Bumper", HazardKind.Solid);
            post.effectId = "";
            post.knockback = 16f;
            kart.Physics.Body.linearVelocity = new Vector3(-12f, -2f, 9f);
            Invoke(post, "Rebound", kart.Physics.Chassis, Vector3.right);
            Invoke(post, "Rebound", kart.Physics.Chassis, Vector3.right);
            Assert.AreEqual(new Vector3(16f, -2f, 9f), kart.Physics.Body.linearVelocity);
            Assert.IsEmpty(kart.Effects.Active);
        }

        [Test]
        public void FlipperSpinsOnImpactUnlessProtected()
        {
            var paddle = Machine("Paddle", HazardKind.Solid);
            paddle.knockback = 12f;
            spin = ScriptableObject.CreateInstance<StatusEffectDefinition>();
            spin.duration = 0.2f;
            spin.spinTurns = 1f;
            spin.spinTurnsPerSecond = 5f;
            spin.lockControls = true;
            spin.useCharacterAnimation = false;
            typeof(TrackHazard).GetField("effect", Private).SetValue(paddle, spin);
            typeof(TrackHazard).GetField("effectResolved", Private).SetValue(paddle, true);
            kart.Effects.Apply(buff);
            Invoke(paddle, "Rebound", kart.Physics.Chassis, Vector3.forward);
            Assert.AreEqual(Vector3.zero, kart.Physics.Body.linearVelocity);
            Assert.IsFalse(kart.Effects.Has(spin));
            kart.Effects.Remove(buff);
            Invoke(paddle, "Rebound", kart.Physics.Chassis, Vector3.forward);
            Assert.AreEqual(Vector3.forward * 12f, kart.Physics.Body.linearVelocity);
            Invoke(kart.Effects, "Tick", 0.1f);
            Assert.IsTrue(kart.Effects.ControlsLocked);
            Assert.AreEqual(180f, kart.Effects.SpinAngle);
            Invoke(kart.Effects, "Tick", 0.1f);
            Assert.IsFalse(kart.Effects.ControlsLocked);
            Assert.AreEqual(0f, kart.Effects.SpinAngle);
        }

        [Test]
        public void EachMachineBurstsOncePerPassEvenWhenActivatedMidBuff()
        {
            Machine("A", HazardKind.Touch);
            kart.Effects.Apply(buff);
            Step();
            var second = Machine("B", HazardKind.Solid);
            Step();
            Step();
            Assert.IsTrue(Physics.GetIgnoreCollision(kart.Physics.Chassis, second.GetComponent<Collider>()));
            Assert.AreEqual(2, fx.childCount - oldCount);
            kart.Physics.Teleport(Origin + Vector3.forward * 10, Quaternion.identity);
            Step();
            kart.Physics.Teleport(Origin, Quaternion.identity);
            Step();
            Assert.AreEqual(4, fx.childCount - oldCount);
        }

        [Test]
        public void SharedClipAcceleratesOnlyTheStruckPictureAndRejoinsWithoutMovingEitherBody()
        {
            var a = Machine("A", HazardKind.Stomp);
            var b = Machine("B", HazardKind.Stomp);
            var first = a.GetComponent<Rigidbody>();
            var second = b.GetComponent<Rigidbody>();
            var aMesh = a.gameObject.AddComponent<MeshRenderer>();
            var bMesh = b.gameObject.AddComponent<MeshRenderer>();
            a.gameObject.AddComponent<MeshFilter>();
            b.gameObject.AddComponent<MeshFilter>();
            group = Child("Grouped presses").AddComponent<PropAnimator>();
            a.transform.SetParent(group.transform, false);
            b.transform.SetParent(group.transform, false);
            clip = new AnimationClip();
            clip.SetCurve("A", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 0, 10, 10));
            clip.SetCurve("B", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 20, 10, 30));
            group.clip = clip;
            group.bodies = new[] { first, second };
            Invoke(group, "OnEnable");
            var start = RaceClock.RenderSeconds;
            var aPosition = first.position;
            var bPosition = second.position;
            kart.Physics.Teleport(aPosition, Quaternion.identity);
            kart.Effects.Apply(buff);
            Step();
            Invoke(group, "DrawPreviews", start + 0.2);
            Assert.IsTrue(aMesh.forceRenderingOff);
            Assert.IsFalse(bMesh.forceRenderingOff);
            MeshRenderer picture = null;
            foreach (var r in group.GetComponentsInChildren<MeshRenderer>())
                if (r != aMesh && r != bMesh) picture = r;
            Assert.IsNotNull(picture);
            var travel = RaceClock.Cycle(picture.transform.localPosition.x - start, 10f, false);
            Assert.That(travel, Is.InRange(0.3f, 1f));
            Assert.AreEqual(aPosition, first.position);
            Assert.AreEqual(bPosition, second.position);
            kart.Physics.Teleport(bPosition, Quaternion.identity);
            Step();
            Invoke(group, "DrawPreviews", start + 0.4);
            Assert.IsTrue(aMesh.forceRenderingOff);
            Assert.IsTrue(bMesh.forceRenderingOff);
            Assert.AreEqual(bPosition, second.position);
            Invoke(group, "DrawPreviews", start + 2);
            Assert.IsFalse(bMesh.forceRenderingOff);
            Assert.IsFalse(aMesh.forceRenderingOff);
            Assert.IsFalse(picture.gameObject.activeInHierarchy);
        }

        GameObject Child(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            return go;
        }

        TrackHazard Machine(string name, HazardKind kind)
        {
            var go = Child(name);
            go.AddComponent<Rigidbody>().isKinematic = true;
            go.AddComponent<BoxCollider>();
            var h = go.AddComponent<TrackHazard>();
            h.kind = kind;
            Invoke(h, "Awake");
            Invoke(h, "OnEnable");
            hazards.Add(h);
            return h;
        }

        void Step()
        {
            Physics.SyncTransforms();
            kart.Physics.Step(default, Time.fixedDeltaTime);
        }

        static void Invoke(object target, string name, params object[] args) =>
            target.GetType().GetMethod(name, Private).Invoke(target, args);
    }
}
