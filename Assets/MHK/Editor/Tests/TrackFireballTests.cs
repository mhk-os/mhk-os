using System.Collections.Generic;
using System.Reflection;
using MHK.Karts;
using MHK.Powerups;
using MHK.Race;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class TrackFireballTests
    {
        const int GroundLayer = 31;
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        // Isolate the solver's millimetre probes by height without losing horizontal float precision.
        static readonly Vector3 Origin = new(0f, 1000f, 0f);
        readonly List<Kart> karts = new();
        GameObject root;
        TrackRuntime track;
        TrackPath main;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("Routed fireball test");
            root.transform.position = Origin;
            track = root.AddComponent<TrackRuntime>();
            Invoke(track, "Awake");
            track.groundMask = 1 << GroundLayer;
            main = Path(true, new Vector3(0, 0, 0), new Vector3(0, 0, 100),
                new Vector3(100, 0, 100), new Vector3(100, 0, 0));
            Box(new Vector3(50, -0.5f, 50), new Vector3(250, 1, 250));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var kart in karts) Invoke(kart, "OnDisable");
            karts.Clear();
            Invoke(track, "OnDestroy");
            Object.DestroyImmediate(root);
        }

        [Test]
        public void StraightShotSweepsOnlyTheApproachAndExitAndDoesNotDrawAcrossTheGap()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(1f, 0f, 16.2f), 2);
            KartAt(new Vector3(31.5f, 0.6f, 48.5f), 1);
            // Beyond the entrance, within one unsplit step.
            Box(new Vector3(1f, 1f, 21f), new Vector3(3f, 2f, 0.1f));
            var shot = Item<StraightProjectile>();
            shot.speed = 4f / Time.fixedDeltaTime;
            Physics.SyncTransforms();
            shot.Launch(new PowerupContext(owner, null, false, 1));
            Tick(shot);
            Assert.IsTrue(shot.gameObject.activeSelf);
            Assert.That(Vector3.Distance(shot.NetPosition, Origin + new Vector3(62f, 0.6f, 79f)), Is.LessThan(0.002f));
            Assert.That(Vector3.Distance(shot.NetVelocity, Vector3.right * shot.speed), Is.LessThan(0.002f));
            Invoke(shot.GetComponent<PoseInterpolation>(), "Update");
            Assert.That(shot.transform.position.x, Is.InRange(59.999f, 62.001f));
            Assert.That(shot.transform.forward.x, Is.GreaterThan(0.999f));
        }

        [Test]
        public void ExitSideCorrectionPreservesEntryHeadingAndBlendsOnlyPhysicalDistance()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(0f, 0f, 16.2f), 1);
            var shot = Item<StraightProjectile>();
            shot.speed = 1f / Time.fixedDeltaTime;
            shot.Launch(new PowerupContext(owner, null, false, 1));
            shot.Correct(Origin + new Vector3(61f, 0.6f, 80f), Vector3.right * shot.speed);
            Tick(shot);
            Assert.That(Vector3.Distance(shot.NetPosition, Origin + new Vector3(0f, 0.6f, 19.6f)), Is.LessThan(0.002f));
            Tick(shot);
            Assert.That(Vector3.Distance(shot.NetPosition, Origin + new Vector3(61.08f, 0.6f, 80f)), Is.LessThan(0.002f));
            Assert.That(shot.NetVelocity.x, Is.EqualTo(shot.speed).Within(0.001f));
        }

        [Test]
        public void BouncingShotHitsTheExitWallInTheSameTick()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(0f, 0f, 16.2f), 1);
            Box(new Vector3(61.8f, 1f, 80f), new Vector3(0.1f, 2f, 8f));
            var shot = Item<ProjectilePowerup>();
            shot.speed = 4f / Time.fixedDeltaTime;
            shot.ignoreOwnerSpeed = true;
            typeof(ProjectilePowerup).GetField("wallBounces", PrivateInstance).SetValue(shot, 1);
            Physics.SyncTransforms();
            shot.Launch(new PowerupContext(owner, null, false, 1));
            Tick(shot);
            Assert.That(shot.NetPosition.x, Is.InRange(60.01f, 61.5f));
            Assert.That(shot.NetVelocity.x, Is.EqualTo(-shot.speed).Within(0.001f));
        }

        [Test]
        public void HomingShotAcquiresTheRacerVisibleThroughTheAperture()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(0f, 0f, 14f), 2);
            var leader = KartAt(new Vector3(67f, 0f, 80f), 1);
            var shot = Item<ProjectilePowerup>();
            shot.homing = true;
            shot.targetSelection = TargetSelection.NearestInFront;
            shot.Launch(new PowerupContext(owner, null, false, 1));
            Assert.AreSame(leader, shot.ChosenTarget);
            for (var i = 0; i < Mathf.CeilToInt(0.1f / Time.fixedDeltaTime); i++) Tick(shot);
            Assert.That(shot.NetPosition.x, Is.GreaterThan(60f));
            Assert.That(shot.NetPosition.z, Is.EqualTo(80f).Within(0.01f));
            Assert.AreSame(leader, shot.ChosenTarget);
        }

        [Test]
        public void DropBehindTheExitingKartSticksToTheApproachRoad()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(60.5f, 0f, 80f), 1);
            owner.transform.rotation = Quaternion.LookRotation(Vector3.right);
            var trap = Item<PlacementPowerup>();
            Physics.SyncTransforms();
            trap.Launch(new PowerupContext(owner, null, true, 1));
            Assert.IsTrue(trap.Landed);
            Assert.That(Vector3.Distance(trap.NetPosition, Origin + new Vector3(0f, 0.05f, 18.3f)), Is.LessThan(0.002f));
            Assert.That(trap.transform.forward.z, Is.GreaterThan(0.999f));
        }

        [Test]
        public void BackwardsThrowCanStartThroughTheReturnGateAndKeepsItsArc()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(60.5f, 0f, 80f), 1);
            owner.transform.rotation = Quaternion.LookRotation(Vector3.right);
            var trap = Item<PlacementPowerup>();
            trap.throwBackwards = true;
            trap.Launch(new PowerupContext(owner, null, true, 1));
            Assert.That(Vector3.Distance(trap.NetPosition, Origin + new Vector3(0f, 0.5f, 19f)), Is.LessThan(0.002f));
            Tick(trap);
            Assert.That(trap.NetVelocity.z, Is.EqualTo(-trap.throwSpeed).Within(0.001f));
            Assert.That(trap.NetVelocity.y, Is.EqualTo(trap.throwUpSpeed - trap.gravity * Time.fixedDeltaTime).Within(0.001f));
            Assert.That(trap.NetPosition.z, Is.LessThan(19f));
        }

        [Test]
        public void PhysicsBallTransfersSpinAndResidualStepWithoutHittingABystanderInTheGap()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(0f, 0f, 13f), 2);
            KartAt(new Vector3(30f, 1f, 48f), 1);
            var ball = Item<PhysicsBallPowerup>();
            ball.hitRadius = 0.5f;
            ball.Launch(new PowerupContext(owner, null, false, 1));
            var body = ball.GetComponent<Rigidbody>();
            body.angularVelocity = Vector3.right * 2f;
            body.position = Origin + new Vector3(0f, 1f, 21.5f);
            Tick(ball);
            Assert.That(Vector3.Distance(ball.NetPosition, Origin + new Vector3(61.5f, 1f, 80f)), Is.LessThan(0.002f));
            Assert.That(ball.NetVelocity.x, Is.EqualTo(ball.throwSpeed).Within(0.001f));
            Assert.That(body.angularVelocity.z, Is.EqualTo(-2f).Within(0.001f));
            Tick(ball);
            Assert.IsTrue(ball.Flying);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void MissileTracksOvertakesBeforeAndAfterLockOn(bool onlineUse)
        {
            var owner = KartAt(Vector3.zero, 3);
            var first = KartAt(Vector3.forward * 16f, 1);
            var second = KartAt(Vector3.forward * 14f, 2);
            var missile = Item<TrackHomingMissile>();
            typeof(TrackHomingMissile).GetField("armDelay", PrivateInstance).SetValue(missile, 0f);
            missile.Launch(new PowerupContext(owner, null, false, 1, 0, onlineUse ? first : null, onlineUse));
            Assert.AreSame(first, missile.Hunted);

            Rank(first, 2);
            Rank(second, 1);
            Tick(missile);
            Assert.AreSame(second, missile.Hunted);
            Assert.IsTrue(missile.Locked);

            Rank(second, 2);
            Rank(first, 1);
            Tick(missile);
            Assert.AreSame(first, missile.Hunted);
            Assert.IsTrue(missile.Locked);
        }

        [Test]
        public void LockedMissileChasesTheLeaderThroughTheApertureRatherThanTheVoid()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(0f, 0f, 14f), 2);
            var leader = KartAt(new Vector3(0f, 0f, 19f), 1);
            var missile = Item<TrackHomingMissile>();
            typeof(TrackHomingMissile).GetField("armDelay", PrivateInstance).SetValue(missile, 0f);
            missile.Launch(new PowerupContext(owner, null, false, 1));
            Tick(missile);
            Assert.IsTrue(missile.Locked);
            Move(leader, main.Project(Origin + new Vector3(100f, 0f, 80f)), 0f);
            for (var i = 0; i < Mathf.CeilToInt(0.12f / Time.fixedDeltaTime); i++) Tick(missile);
            Assert.AreSame(leader, missile.Hunted);
            Assert.That(missile.NetPosition.x, Is.GreaterThan(60f));
            Assert.That(missile.NetPosition.z, Is.EqualTo(80f).Within(0.01f));
        }

        [Test]
        public void FireballReprojectsAtTheExitAndReportsOnlyDistanceFlown()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(0f, 0f, 17.9f), 2);
            KartAt(new Vector3(100f, 0f, 80f), 1);
            var fireball = Launch(owner, speed: 1.5f / Time.fixedDeltaTime);
            Tick(fireball);
            Assert.That(fireball.NetPosition.x, Is.GreaterThan(60f));
            Assert.That(fireball.FollowedDistance, Is.GreaterThanOrEqualTo(main.Project(Origin + new Vector3(60f, 0f, 80f)) - 0.01f));
            Assert.That(fireball.NetVelocity.x, Is.GreaterThan(0f));
            Assert.That(fireball.NetVelocity.magnitude, Is.LessThanOrEqualTo(fireball.speed + 0.01f));
        }

        [Test]
        public void LobLandsItsRemainingRangeDownTheExitRoad()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(0f, 0f, 10f), 1);
            var lob = Item<TrackLobPowerup>();
            lob.throwDistance = 20f;
            lob.distancePerSpeed = 0f;
            Physics.SyncTransforms();
            lob.Launch(new PowerupContext(owner, null, false, 1));
            for (var i = 0; i < Mathf.CeilToInt(1.1f / Time.fixedDeltaTime); i++) Tick(lob);
            Assert.IsTrue(lob.Landed);
            Assert.That(lob.transform.position.x, Is.EqualTo(70f).Within(0.01f));
            Assert.That(lob.transform.position.z, Is.EqualTo(80f).Within(0.01f));
        }

        [Test]
        public void HighLobThroughABendFitsTheGateAndOnlyArmsOnTheExitFloor()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(2f, 0f, 4f), 1);
            // The landing road has already turned away from the aperture. The straight chord misses it.
            Box(new Vector3(120f, 0.25f, 56f), new Vector3(10f, 0.5f, 12f));
            Box(new Vector3(120f, 5f, 56f), new Vector3(10f, 0.5f, 12f));
            var lob = Item<TrackLobPowerup>();
            var trap = lob.gameObject.AddComponent<HazardTrap>();
            typeof(TrackLobPowerup).GetField("activateOnLanding", PrivateInstance).SetValue(lob, new Behaviour[] { trap });
            typeof(TrackLobPowerup).GetField("arcHeight", PrivateInstance).SetValue(lob, 30f);
            lob.throwDistance = 100f;
            lob.distancePerSpeed = 0f;
            Physics.SyncTransforms();
            var context = new PowerupContext(owner, null, false, 1);
            lob.Launch(context);
            trap.Launch(context);
            Assert.IsFalse(trap.enabled);
            for (var i = 0; i < Mathf.CeilToInt(2f / Time.fixedDeltaTime) && lob.NetPosition.x < 60f; i++) Tick(lob);
            Assert.IsTrue(lob.Flying);
            Assert.IsFalse(trap.enabled);
            Assert.That(lob.NetPosition.x, Is.InRange(60f, 63f));
            Assert.That(lob.NetPosition.y - Origin.y, Is.InRange(0f, 10f + lob.NetVelocity.y * Time.fixedDeltaTime));
            Assert.That(lob.NetVelocity.x, Is.GreaterThan(0f));
            for (var i = 0; i < Mathf.CeilToInt(2f / Time.fixedDeltaTime) && lob.Flying; i++) Tick(lob);
            Assert.IsTrue(lob.Landed);
            Assert.IsTrue(trap.enabled);
            Assert.That(Vector3.Distance(trap.Position, Origin + new Vector3(119f, 0.53f, 56f)), Is.LessThan(0.01f));
            Assert.AreEqual(Vector3.zero, lob.NetVelocity);
        }

        [Test]
        public void BackwardLobReleasedBeyondTheReturnGateKeepsItsRangeAndExitHeading()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(60.5f, 0f, 80f), 1);
            owner.transform.rotation = Quaternion.LookRotation(Vector3.right);
            var lob = Item<TrackLobPowerup>();
            lob.throwDistance = 15f;
            lob.distancePerSpeed = 0f;
            Physics.SyncTransforms();
            lob.Launch(new PowerupContext(owner, null, true, 1));
            Assert.That(Vector3.Distance(lob.NetPosition, Origin + new Vector3(0f, 1f, 19.3f)), Is.LessThan(0.002f));
            Assert.That(lob.NetVelocity.z, Is.LessThan(0f));
            for (var i = 0; i < Mathf.CeilToInt(1.1f / Time.fixedDeltaTime); i++) Tick(lob);
            Assert.IsTrue(lob.Landed);
            Assert.That(Vector3.Distance(lob.NetPosition, Origin + new Vector3(0f, 0.03f, 5.5f)), Is.LessThan(0.002f));
            Assert.That(lob.transform.forward.z, Is.LessThan(-0.999f));
        }

        [Test]
        public void EarlierRemoteLobCrossingCannotPullTheSplashBackToTheEntrance()
        {
            PortalRoad();
            var owner = KartAt(new Vector3(0f, 0f, 16f), 1);
            var lob = Item<TrackLobPowerup>();
            lob.throwDistance = 14f;
            lob.distancePerSpeed = 0f;
            Physics.SyncTransforms();
            lob.Launch(new PowerupContext(owner, null, false, 1));
            lob.Correct(Origin + new Vector3(61f, 4f, 80f), Vector3.right * 14f);
            Tick(lob);
            Assert.That(lob.NetPosition.x, Is.GreaterThan(61f));
            Assert.That(lob.NetVelocity.x, Is.GreaterThan(0f));
            var settled = Origin + new Vector3(72f, 0.03f, 80f);
            typeof(TrackLobPowerup).GetMethod("SettleRemote", PrivateInstance).Invoke(lob, new object[] { settled });
            Tick(lob);
            Assert.IsTrue(lob.Landed);
            Assert.AreEqual(settled, lob.NetPosition);
            Assert.AreEqual(Vector3.zero, lob.NetVelocity);
        }

        [Test]
        public void LobSpendsOneFastStepAcrossTwoGatesWithoutUsingEitherGap()
        {
            PortalRoad();
            Gate(new Vector3(63f, 3f, 80f), 90f, new Vector3(100f, 3f, 80f), 90f);
            var owner = KartAt(new Vector3(0f, 0f, 17f), 1);
            var lob = Item<TrackLobPowerup>();
            lob.throwDistance = 16f;
            lob.distancePerSpeed = 0f;
            Physics.SyncTransforms();
            lob.Launch(new PowerupContext(owner, null, false, 1));
            typeof(TrackLobPowerup).GetMethod("Step", PrivateInstance).Invoke(lob, new object[] { 0.5f });
            Assert.That(lob.transform.position.x, Is.InRange(100f, 110f));
            Assert.That(lob.NetVelocity.x, Is.GreaterThan(0f));
            for (var i = 0; i < Mathf.CeilToInt(0.6f / Time.fixedDeltaTime); i++) Tick(lob);
            Assert.That(Vector3.Distance(lob.NetPosition, Origin + new Vector3(110f, 0.03f, 80f)), Is.LessThan(0.01f));
        }

        T Item<T>() where T : PowerupBehaviour
        {
            var go = new GameObject(typeof(T).Name);
            go.transform.SetParent(root.transform, false);
            return go.AddComponent<T>();
        }

        void PortalRoad()
        {
            main.SetNodes(new[]
            {
                new TrackPath.Node { position = Vector3.zero, width = 8f },
                new TrackPath.Node { position = new Vector3(0f, 0f, 23f), width = 8f },
                new TrackPath.Node { position = new Vector3(57f, 0f, 80f), width = 8f },
                new TrackPath.Node { position = new Vector3(120f, 0f, 80f), width = 8f },
                new TrackPath.Node { position = new Vector3(120f, 0f, 0f), width = 8f }
            });
            track.InvalidateLines();
            var entry = new Vector3(0f, 3f, 20f);
            var exit = new Vector3(60f, 3f, 80f);
            Gate(entry, 0f, exit, 90f);
            Gate(exit, -90f, entry, 180f);
        }

        void Gate(Vector3 entry, float heading, Vector3 exit, float exitHeading)
        {
            var box = Box(entry, new Vector3(10f, 14f, 2f));
            box.isTrigger = true;
            box.transform.rotation = Quaternion.Euler(0f, heading, 0f);
            var gate = box.gameObject.AddComponent<TrackZone>();
            gate.kind = TrackZoneKind.Portal;
            var frame = new GameObject("Portal exit").transform;
            frame.SetParent(root.transform, false);
            frame.SetPositionAndRotation(Origin + exit, Quaternion.Euler(0f, exitHeading, 0f));
            gate.respawnPoint = frame;
        }

        [TestCase(false, 0f)]
        [TestCase(true, 0f)]
        [TestCase(false, 100f)]
        [TestCase(true, 180f)]
        public void LookBackAndWrongWayFacingCannotReverseTheFireball(bool backwards, float yaw)
        {
            var owner = KartAt(new Vector3(0, 0, 35), 2);
            owner.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            KartAt(new Vector3(0, 0, 90), 1);
            var fireball = Launch(owner, backwards);
            Assert.Greater(fireball.transform.position.z, owner.transform.position.z);
            Tick(fireball);
            Assert.Greater(fireball.NetVelocity.z, 0f);
        }

        [Test]
        public void OwnerIsTheTargetWhenLeadingAndRaceOrderChangesRetargetImmediately()
        {
            var owner = KartAt(new Vector3(0, 0, 5), 1);
            var other = KartAt(new Vector3(0, 0, 70), 2);
            var fireball = Launch(owner);
            Assert.AreSame(owner, fireball.ChosenTarget);
            Rank(owner, 2);
            Rank(other, 1);
            Tick(fireball);
            Assert.AreSame(other, fireball.ChosenTarget, "Not next-ahead, nearest or the launch-time leader.");
            other.enabled = false;
            Tick(fireball);
            Assert.AreSame(owner, fireball.ChosenTarget, "Inactive racers cannot remain the target.");
        }

        [Test]
        public void LeadingLauncherGetsForwardFlightBeforeSelfTargeting()
        {
            var owner = KartAt(new Vector3(0, 0, 10), 1);
            KartAt(new Vector3(0, 0, 90), 2);
            var fireball = Launch(owner, selfTargetDelay: 1f);
            fireball.speed = 36.125f;
            Assert.IsNull(fireball.ChosenTarget);
            var start = fireball.NetPosition;
            var dt = Time.fixedDeltaTime;
            var graceTicks = Mathf.FloorToInt(0.75f / dt);
            for (var i = 0; i < graceTicks; i++)
            {
                Tick(fireball);
                Assert.IsNull(fireball.ChosenTarget, "Release must not immediately lock onto the leading launcher.");
            }
            Assert.Greater(fireball.NetPosition.z - start.z, 20f, "The launch window drives forwards instead of waiting ahead.");
            for (var i = graceTicks; i < Mathf.CeilToInt(1.1f / dt); i++) Tick(fireball);
            Assert.AreSame(owner, fireball.ChosenTarget, "A leading launcher becomes eligible after the short launch window.");
        }

        [Test]
        public void LaunchWindowDelaysOnlyTheOwnerAndAdaptsToRankChanges()
        {
            var owner = KartAt(new Vector3(0, 0, 10), 2);
            var other = KartAt(new Vector3(0, 0, 90), 1);
            var fireball = Launch(owner, selfTargetDelay: 1f);
            Assert.AreSame(other, fireball.ChosenTarget, "Launching must not delay pursuit of another leader.");
            Rank(owner, 1);
            Rank(other, 2);
            Tick(fireball);
            Assert.IsNull(fireball.ChosenTarget, "Becoming leader during the launch window does not cancel its protection.");
            Rank(owner, 2);
            Rank(other, 1);
            Tick(fireball);
            Assert.AreSame(other, fireball.ChosenTarget, "Another leader is immediately eligible during that same window.");
        }

        [Test]
        public void BystandersInTheSweptFlightPathDoNotReplaceOrAbsorbTheLeader()
        {
            var owner = KartAt(new Vector3(0, 0, 35), 3);
            var leader = KartAt(new Vector3(0, 0, 90), 1);
            var bystander = KartAt(new Vector3(0, 0, 40), 2);
            var fireball = Launch(owner);
            var passed = bystander.transform.position.z + fireball.hitRadius;
            for (var i = 0; i < 60 && fireball.gameObject.activeSelf && fireball.NetPosition.z <= passed; i++) Tick(fireball);
            Assert.IsTrue(fireball.gameObject.activeSelf);
            Assert.AreSame(leader, fireball.ChosenTarget);
            Assert.Greater(fireball.NetPosition.z, passed, "Traverse the bystander's whole contact radius without consuming the shot.");
        }

        [Test]
        public void LaunchInsideAlternativeRouteProjectsOntoThatRoute()
        {
            var branch = Path(false, new Vector3(0, 0, 20), new Vector3(20, 0, 40), new Vector3(0, 0, 70));
            var owner = KartAt(new Vector3(20, 0, 40), 2);
            KartAt(new Vector3(80, 0, 100), 1);
            var fireball = Launch(owner);
            Assert.AreSame(branch, owner.Progress.CurrentBranch);
            Assert.AreSame(branch, fireball.FollowedPath);
            Assert.AreEqual(branch.Project(owner.transform.position), fireball.FollowedDistance, 0.1f);
        }

        [Test]
        public void LeaderOnLongerBranchIsPursuedThroughItsForkNotAcrossTerrain()
        {
            var branch = Path(false, new Vector3(0, 0, 30), new Vector3(20, 0, 50), new Vector3(0, 0, 80));
            var owner = KartAt(new Vector3(0, 0, 5), 2);
            var leader = KartAt(new Vector3(20, 0, 50), 1);
            var fireball = Launch(owner);
            Tick(fireball);
            Assert.AreSame(branch, leader.Progress.CurrentBranch);
            Assert.AreSame(branch, fireball.FollowedPath);
            Assert.Less(fireball.FollowedDistance, 0f, "Commit to the fork's approach before entering the route.");
            Assert.Less(fireball.transform.position.x - Origin.x, 3f,
                "Do not home diagonally across terrain at the leader already inside the branch.");
        }

        [Test]
        public void ShorterDrivableBranchIsChosenAndRejoinsMainWithoutTeleporting()
        {
            var branch = Path(false, new Vector3(0, 0, 80), new Vector3(20, 0, 100));
            var owner = KartAt(new Vector3(0, 0, 55), 2);
            KartAt(new Vector3(100, 0, 30), 1);
            var fireball = Launch(owner);
            Tick(fireball);
            Assert.AreSame(branch, fireball.FollowedPath);
            var entered = false;
            var merged = false;
            for (var i = 0; i < 150; i++)
            {
                var previous = fireball.transform.position;
                Tick(fireball);
                Assert.LessOrEqual(Vector3.Distance(previous, fireball.transform.position), fireball.speed * Time.fixedDeltaTime + 0.02f);
                entered |= fireball.FollowedPath == branch && fireball.FollowedDistance > 2f;
                if (entered && fireball.FollowedPath == main) { merged = true; break; }
            }
            Assert.IsTrue(entered, "Must actually enter the shortcut, not merely aim at its exit.");
            Assert.IsTrue(merged, "The route must hand navigation back to the main path at its merge.");
        }

        [Test]
        public void CommittedCornerEntryAdvancesOntoBranchBeforeMainForkProjection()
        {
            var branch = Path(false, new Vector3(0, 0, 50), new Vector3(100, 0, 50));
            var owner = KartAt(new Vector3(0, 0, 25), 2);
            KartAt(new Vector3(100, 0, 5), 1);
            var fireball = Launch(owner);
            Tick(fireball);
            fireball.Correct(Origin + new Vector3(4f, 1.2f, 46.5f), Vector3.right * fireball.speed);
            var enteredBeforeFork = false;
            for (var i = 0; i < 120; i++)
            {
                Tick(fireball);
                enteredBeforeFork |= fireball.FollowedPath == branch && fireball.FollowedDistance > 0.5f
                                     && main.Project(fireball.NetPosition) < 49.5f;
                if (fireball.FollowedPath == branch && fireball.FollowedDistance > 30f) break;
            }
            Assert.IsTrue(enteredBeforeFork, "The committed branch is reachable before crossing the raw main fork.");
            Assert.AreSame(branch, fireball.FollowedPath);
            Assert.Greater(fireball.FollowedDistance, 30f, "Do not orbit the approach's look-ahead point.");
        }

        [Test]
        public void CornerExitRejoinsMainBeforeRawBranchEndpoint()
        {
            var branch = Path(false, new Vector3(0, 0, 50), new Vector3(100, 0, 50));
            var owner = KartAt(new Vector3(75, 0, 50), 2);
            KartAt(new Vector3(100, 0, 5), 1);
            var fireball = Launch(owner);
            fireball.Correct(Origin + new Vector3(96.5f, 1.2f, 46f), Vector3.back * fireball.speed);
            for (var i = 0; i < 90 && fireball.FollowedPath != main; i++) Tick(fireball);
            Assert.AreSame(main, fireball.FollowedPath, "The solved exit must not wait at the raw branch endpoint.");
            Assert.Greater(main.Delta(track.BranchJoinEnd(0), fireball.FollowedDistance), 0f);
            Assert.Less(branch.Project(fireball.NetPosition), branch.Length - 0.5f,
                "The main road is already reached before the raw branch projection crosses its endpoint.");
        }

        [Test]
        public void SmoothedLunaKinksDoNotOrbitTheRawLookAheadPoint()
        {
            // Luna nodes 126-130, translated onto an isolated flat road with a return loop.
            main.SetNodes(new[]
            {
                new TrackPath.Node { position = new Vector3(100f, 0, 50f), width = 11.83741f },
                new TrackPath.Node { position = new Vector3(92.90473f, 0, 51.0959f), width = 18.85494f },
                new TrackPath.Node { position = new Vector3(84.95731f, 0, 47.6529f), width = 19.57404f },
                new TrackPath.Node { position = new Vector3(76.30126f, 0, 50.1465f), width = 14.84983f },
                new TrackPath.Node { position = new Vector3(67.4374f, 0, 49.3108f), width = 15.46578f },
                new TrackPath.Node { position = new Vector3(20f, 0, 50f), width = 16f },
                new TrackPath.Node { position = new Vector3(20f, 0, -40f), width = 16f },
                new TrackPath.Node { position = new Vector3(140f, 0, -40f), width = 16f },
                new TrackPath.Node { position = new Vector3(140f, 0, 50f), width = 16f }
            });
            track.InvalidateLines();
            var owner = KartAt(new Vector3(100f, 0, 50f), 2);
            var leader = KartAt(new Vector3(20f, 0, 20f), 1);
            leader.Effects.ProtectedUntilTick = int.MaxValue;
            var fireball = Launch(owner);
            fireball.speed = 36.125f;
            var travelled = 0f;
            for (var tick = 0; tick < 1600 && travelled < main.Length; tick++)
            {
                var previous = fireball.FollowedDistance;
                Tick(fireball);
                travelled += main.Delta(previous, fireball.FollowedDistance);
            }
            Assert.GreaterOrEqual(travelled, main.Length, "Round the real kink geometry and complete a lap, not orbit its steering target.");
            Assert.IsTrue(fireball.gameObject.activeSelf);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AngledReleaseReachesWallHesitatesThenRecoversWithoutCrossingIt(bool backwards)
        {
            var owner = KartAt(new Vector3(0, 0, 35), 2);
            owner.transform.rotation = Quaternion.Euler(0f, 55f, 0f);
            KartAt(new Vector3(0, 0, 90), 1);
            var wall = Box(new Vector3(1.8f, 2f, 50f), new Vector3(0.1f, 4f, 140f));
            var fireball = Launch(owner, backwards, speed: 36.125f);
            Assert.Greater(fireball.NetPosition.x - owner.transform.position.x, 0.8f,
                "The actual forward-facing kart angle survives release, including while looking back.");
            ReachWall(fireball, wall, true);
            var impact = fireball.NetPosition;
            var pausedTicks = 0;
            var resumed = false;
            for (var i = 0; i < Mathf.CeilToInt(2f / Time.fixedDeltaTime); i++)
            {
                var previous = fireball.NetPosition;
                Tick(fireball);
                var movement = Vector3.Distance(previous, fireball.NetPosition);
                if (!resumed && movement < 0.0001f) pausedTicks++;
                else if (movement > 0.01f) resumed = true;
                Assert.LessOrEqual(movement, fireball.speed * Time.fixedDeltaTime + 0.02f,
                    "Recovery is continuous swept motion, not a reposition to the racing line.");
                Assert.LessOrEqual(fireball.NetPosition.x, wall.bounds.min.x - 0.18f);
                Assert.IsTrue(fireball.gameObject.activeSelf, "A wall is neither a kart hit nor an expiry.");
            }
            Assert.GreaterOrEqual(pausedTicks * Time.fixedDeltaTime, 0.06f, "The impact needs a visible brief hesitation.");
            Assert.Less(pausedTicks * Time.fixedDeltaTime, 0.5f, "The hesitation is bounded.");
            Assert.IsTrue(resumed);
            Assert.Less(fireball.NetPosition.x, impact.x - 0.3f, "Escape reorients off the wall.");
            Assert.Greater(fireball.NetPosition.z, impact.z + 8f, "Pursuit resumes instead of staying pinned.");
        }

        [Test]
        public void HeadOnWallImpactRecoversAlongTheWallWithoutTunnellingOrDespawning()
        {
            var owner = KartAt(new Vector3(0, 0, 35), 2);
            KartAt(new Vector3(0, 0, 90), 1);
            var wall = Box(new Vector3(0, 2, 40), new Vector3(200, 4, 0.1f));
            var fireball = Launch(owner, speed: 36.125f);
            ReachWall(fireball, wall, false);
            var lateralTravel = 0f;
            for (var i = 0; i < Mathf.CeilToInt(2f / Time.fixedDeltaTime); i++)
            {
                var previous = fireball.NetPosition;
                Tick(fireball);
                lateralTravel += Mathf.Abs(fireball.NetPosition.x - previous.x);
                Assert.LessOrEqual(Vector3.Distance(previous, fireball.NetPosition), fireball.speed * Time.fixedDeltaTime + 0.02f);
                Assert.LessOrEqual(fireball.NetPosition.z, wall.bounds.min.z - 0.18f);
                Assert.IsTrue(fireball.gameObject.activeSelf);
            }
            Assert.Greater(lateralTravel, 2f, "A head-on impact must find a swept deflection, not repeatedly sit motionless.");
        }

        [Test]
        public void CorrectionDuringWallPauseAndRecoveryCannotCrossWallWhileLeaderRespawns()
        {
            var owner = KartAt(new Vector3(0, 0, 0), 2);
            var leader = KartAt(new Vector3(0, 0, 90), 1);
            var fireball = Launch(owner);
            var wall = Box(new Vector3(0, 2, 4), new Vector3(200, 4, 0.1f));
            Physics.SyncTransforms();
            leader.Effects.ProtectedUntilTick = int.MaxValue;
            ReachWall(fireball, wall, false);
            fireball.Correct(Origin + new Vector3(0, 1.2f, 30), Vector3.forward * fireball.speed);
            for (var i = 0; i < 20; i++) Tick(fireball);
            Assert.LessOrEqual(fireball.NetPosition.z, wall.bounds.min.z - 0.18f);
            Assert.IsTrue(fireball.gameObject.activeSelf);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UnavailableLeaderDoesNotStopTravelOrConsumeTheFireball(bool pendingRespawn)
        {
            var owner = KartAt(Vector3.zero, 2);
            var leader = KartAt(new Vector3(0, 0, 10), 1);
            MHK.Modding.StatusEffectDefinition death = null;
            try
            {
                if (pendingRespawn)
                {
                    death = ScriptableObject.CreateInstance<MHK.Modding.StatusEffectDefinition>();
                    death.duration = 10f;
                    death.hostile = false;
                    death.respawnOnEnd = true;
                    leader.Effects.Apply(death);
                }
                else leader.Effects.ProtectedUntilTick = int.MaxValue;
                var fireball = Launch(owner);
                for (var i = 0; i < 20; i++) Tick(fireball);
                Assert.Greater(fireball.NetPosition.z, leader.transform.position.z + 3f);
                Assert.AreSame(leader, fireball.ChosenTarget);
                Assert.IsTrue(fireball.gameObject.activeSelf, "Passing the unavailable leader must not consume it.");
            }
            finally
            {
                leader.Effects.ClearAll();
                if (death != null) Object.DestroyImmediate(death);
            }
        }

        [Test]
        public void AheadWaitingStepsForwardAndAcceleratesWhenTheLeaderApproaches()
        {
            var owner = KartAt(new Vector3(0, 0, 35), 2);
            var leader = KartAt(Vector3.zero, 1);
            var profile = CruisingProfile(leader);
            try
            {
                var fireball = Launch(owner);
                var start = fireball.NetPosition;
                var sawPause = false;
                var sawStep = false;
                var ticks = Mathf.CeilToInt(1f / Time.fixedDeltaTime);
                for (var i = 0; i < ticks; i++)
                {
                    Tick(fireball);
                    sawPause |= fireball.NetVelocity == Vector3.zero;
                    sawStep |= fireball.NetVelocity.z > 0f;
                }
                var farTravel = fireball.NetPosition.z - start.z;
                Assert.IsTrue(sawPause && sawStep, "Waiting consists of forward increments separated by pauses.");
                Move(leader, fireball.FollowedDistance - 2.5f, 0f);
                var nearStart = fireball.NetPosition;
                for (var i = 0; i < ticks; i++) Tick(fireball);
                Assert.Greater(fireball.NetPosition.z - nearStart.z, farTravel,
                    "The same waiting interval advances further when the leader is nearby.");
                leader.Effects.ProtectedUntilTick = int.MaxValue;
                Tick(fireball);
                Assert.Greater(fireball.NetVelocity.magnitude, leader.NormalTopSpeed,
                    "Respawn protection resumes full route traversal instead of the waiting steps.");
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void ApproachingLeaderResumesPressureImmediatelyDuringFarAheadCoast()
        {
            StraightApproachRoad();
            var owner = KartAt(new Vector3(0, 0, 350), 2);
            var leader = KartAt(Vector3.zero, 1);
            var profile = CruisingProfile(leader);
            try
            {
                var fireball = Launch(owner);
                fireball.speed = 36.125f;
                var sawStep = false;
                var coasted = false;
                for (var i = 0; i < Mathf.CeilToInt(1f / Time.fixedDeltaTime); i++)
                {
                    Tick(fireball);
                    sawStep |= fireball.NetVelocity.z > 0f;
                    if (sawStep && fireball.NetVelocity == Vector3.zero) { coasted = true; break; }
                }
                Assert.IsTrue(coasted, "The far-ahead setup must be in an actual coast pause.");
                for (var i = 0; i < Mathf.CeilToInt(0.75f / Time.fixedDeltaTime); i++)
                {
                    Move(leader, fireball.FollowedDistance - 6f, leader.NormalTopSpeed);
                    Tick(fireball);
                    Assert.Greater(fireball.NetVelocity.z, 0f,
                        "An approaching leader keeps pressure movement active, not gated by the old pulse phase.");
                }
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [TestCase(-2.8f)]
        [TestCase(2.8f)]
        public void PassingLeaderIsInterceptedFromTheRearQuarterBeforeItsRootGetsAhead(float lane)
        {
            var owner = KartAt(new Vector3(0, 0, 35), 2);
            var leader = KartAt(Vector3.zero, 1);
            var profile = CruisingProfile(leader);
            try
            {
                var fireball = Launch(owner);
                fireball.speed = 36.125f;
                fireball.hitRadius = 0f;
                Move(leader, main.Project(fireball.NetPosition) - 2f, leader.NormalTopSpeed, lane);
                var previous = fireball.NetPosition;
                Tick(fireball);
                Assert.Less(leader.Progress.RaceDistance, main.Project(previous),
                    "The leader is still behind: this must exercise the original rear-quarter cone.");
                Assert.Greater((fireball.NetPosition.x - previous.x) * Mathf.Sign(lane), 0f,
                    "Steer into the passing lane on the first physics step, not only after the root passes.");
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void LeaderDirectlyBehindWaitingFireballDoesNotCauseABackwardsTurn()
        {
            StraightApproachRoad();
            var owner = KartAt(new Vector3(0, 0, 350), 2);
            var leader = KartAt(Vector3.zero, 1);
            var profile = CruisingProfile(leader);
            try
            {
                var fireball = Launch(owner);
                Move(leader, fireball.FollowedDistance - 6f, leader.NormalTopSpeed);
                for (var i = 0; i < Mathf.CeilToInt(0.2f / Time.fixedDeltaTime); i++)
                {
                    Tick(fireball);
                    Assert.Greater(fireball.NetVelocity.z, 0f, "Pressure advances along the road, not back at a following kart.");
                }
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [TestCase(8f)]
        [TestCase(1.2f)]
        public void ClosePursuitMovesAcrossBothSidesOfCruisingLeaderWithinTheRoad(float roadWidth)
        {
            var nodes = new TrackPath.Node[main.Nodes.Count];
            for (var i = 0; i < nodes.Length; i++)
            {
                nodes[i] = main.Nodes[i];
                nodes[i].width = roadWidth;
            }
            main.SetNodes(nodes);
            track.InvalidateLines();
            var owner = KartAt(new Vector3(0, 0, 10), 2);
            var leader = KartAt(new Vector3(0, 0, 13), 1);
            var profile = CruisingProfile(leader);
            try
            {
                var fireball = Launch(owner);
                fireball.speed = 36.125f;
                fireball.hitRadius = 0f;
                var distance = 13f;
                var cruise = leader.NormalTopSpeed;
                var dt = Time.fixedDeltaTime;
                var left = float.PositiveInfinity;
                var right = float.NegativeInfinity;
                for (var i = 0; i < Mathf.CeilToInt(2.8f / dt); i++)
                {
                    distance += cruise * dt;
                    Move(leader, distance, cruise);
                    var previous = fireball.NetPosition;
                    Tick(fireball);
                    var lateral = Vector3.Dot(fireball.NetPosition - leader.transform.position, leader.transform.right);
                    left = Mathf.Min(left, lateral);
                    right = Mathf.Max(right, lateral);
                    Assert.LessOrEqual(Mathf.Abs(lateral), 1f, "The visible weave stays mild.");
                    var lane = main.GetRoadLane(fireball.NetPosition, fireball.FollowedDistance,
                        main.GetWidth(fireball.FollowedDistance));
                    Assert.That(lane, Is.InRange(0f, 1f), "The physical projectile stays inside the road, including on a narrow track.");
                    Assert.LessOrEqual(Vector3.Distance(previous, fireball.NetPosition), fireball.speed * dt + 0.02f);
                }
                Assert.Less(left, -0.15f, "The moving projectile must visibly pass to the leader's left.");
                Assert.Greater(right, 0.15f, "The moving projectile must visibly pass to the leader's right.");
                Assert.Greater(fireball.NetPosition.z, 50f, "Side changes happen during forward pursuit, not stationary oscillation.");
                Assert.Less(fireball.NetPosition.z, leader.transform.position.z, "Cruising pursuit remains behind the leader.");
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void ClosePursuitWeavesAgainstASolidSideWallWithoutCrossingIt()
        {
            var owner = KartAt(new Vector3(0, 0, 10), 2);
            var leader = KartAt(new Vector3(0, 0, 16), 1);
            var profile = CruisingProfile(leader);
            try
            {
                var fireball = Launch(owner);
                fireball.speed = 36.125f;
                fireball.hitRadius = 0f;
                Tick(fireball);
                var wall = Box(new Vector3(0.4f, 2f, 50f), new Vector3(0.04f, 4f, 140f));
                Physics.SyncTransforms();
                var start = fireball.NetPosition;
                var distance = 16f;
                var cruise = leader.NormalTopSpeed;
                var dt = Time.fixedDeltaTime;
                var nearest = float.NegativeInfinity;
                var left = float.PositiveInfinity;
                for (var i = 0; i < Mathf.CeilToInt(2.8f / dt); i++)
                {
                    distance += cruise * dt;
                    Move(leader, distance, cruise);
                    Tick(fireball);
                    nearest = Mathf.Max(nearest, fireball.NetPosition.x);
                    left = Mathf.Min(left, fireball.NetPosition.x - leader.transform.position.x);
                    Assert.LessOrEqual(fireball.NetPosition.x, wall.bounds.min.x - 0.18f,
                        "Every weaving tick must keep the projectile's collision volume on the original side of the thin wall.");
                    Assert.IsTrue(fireball.gameObject.activeSelf);
                }
                Assert.Greater(nearest, wall.bounds.min.x - 0.27f, "The weave must actually approach the wall, not avoid exercising collision.");
                Assert.Less(left, -0.15f, "A wall on one side must not suppress the clear half of the weave.");
                Assert.Greater(fireball.NetPosition.z - start.z, 50f, "Wall contact must allow continued forward pursuit.");
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [TestCase(0f, -2f, 0f, -1f)]
        [TestCase(1.25f, 0.25f, 1f, 0f)]
        public void LeaderContactRecognizesBodyTouchesOutsideTheRootRadius(
            float x, float z, float outwardX, float outwardZ)
        {
            var owner = KartAt(Vector3.zero, 2);
            var leader = KartAt(new Vector3(0f, 0f, 20f), 1);
            var profile = ContactProfile(leader);
            try
            {
                var fireball = Launch(owner);
                fireball.hitRadius = 0.3f;
                var touch = leader.transform.TransformPoint(new Vector3(x, 1.2f, z));
                var clear = touch + new Vector3(outwardX, 0f, outwardZ) * 0.1f;
                Physics.SyncTransforms();

                Assert.Greater(Vector3.Distance(touch, leader.transform.position), fireball.hitRadius,
                    "The rear/side body touch must exercise a hit the old root-centre test missed.");
                Assert.That(Vector3.Distance(touch, leader.Physics.Chassis.ClosestPoint(touch)),
                    Is.EqualTo(0.25f).Within(0.001f));
                Assert.IsFalse(Contact(fireball, leader, clear, clear),
                    "Being near the chassis is not enough when the whole sphere is clear.");
                Assert.IsTrue(Contact(fireball, leader, touch, touch),
                    "A stationary sphere touching the locked leader's body hits immediately.");
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void LeaderContactSweepsThroughTheChassisWhenBothEndpointsMiss()
        {
            var owner = KartAt(Vector3.zero, 2);
            var leader = KartAt(new Vector3(0f, 0f, 20f), 1);
            var profile = ContactProfile(leader);
            try
            {
                var fireball = Launch(owner);
                fireball.hitRadius = 0.3f;
                var from = leader.transform.TransformPoint(new Vector3(-3f, 1.2f, 0.25f));
                var to = leader.transform.TransformPoint(new Vector3(3f, 1.2f, 0.25f));
                Physics.SyncTransforms();

                Assert.IsFalse(Contact(fireball, leader, from, from));
                Assert.IsFalse(Contact(fireball, leader, to, to));
                Assert.IsTrue(Contact(fireball, leader, from, to),
                    "A full-step crossing cannot tunnel through the leader between clear endpoints.");
                Assert.IsTrue(Contact(fireball, leader, to, from),
                    "Swept body contact must not depend on which side the projectile approaches.");
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void LeaderContactUsesTheRotatedAndScaledBodyRatherThanItsWorldBounds()
        {
            var owner = KartAt(Vector3.zero, 2);
            var leader = KartAt(new Vector3(0f, 0f, 20f), 1);
            var profile = ContactProfile(leader);
            try
            {
                leader.transform.rotation = Quaternion.Euler(0f, 37f, 0f);
                leader.transform.localScale = new Vector3(1.5f, 0.8f, 0.6f);
                var fireball = Launch(owner);
                fireball.hitRadius = 0.3f;
                var touch = leader.transform.TransformPoint(new Vector3(1.15f, 1.2f, 0.25f));
                var clear = leader.transform.TransformPoint(new Vector3(1.25f, 1.2f, 0.25f));
                Physics.SyncTransforms();

                Assert.That(Vector3.Distance(touch, leader.Physics.Chassis.ClosestPoint(touch)),
                    Is.EqualTo(0.225f).Within(0.001f));
                Assert.IsTrue(leader.Physics.Chassis.bounds.Contains(clear),
                    "The clear control must lie inside the enclosing AABB, but outside the actual oriented box.");
                Assert.IsFalse(Contact(fireball, leader, clear, clear),
                    "World bounds cannot stand in for the rotated chassis.");
                Assert.IsTrue(Contact(fireball, leader, touch, touch),
                    "Body contacts follow both rotation and nonuniform scale.");
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void LeaderContactCannotReachTheChassisThroughAnInterveningSolidWall()
        {
            var owner = KartAt(Vector3.zero, 2);
            var leader = KartAt(new Vector3(0f, 0f, 20f), 1);
            var profile = ContactProfile(leader);
            try
            {
                var fireball = Launch(owner);
                fireball.hitRadius = 0.3f;
                var from = leader.transform.TransformPoint(new Vector3(0f, 1.2f, -5f));
                var to = leader.transform.TransformPoint(new Vector3(0f, 1.2f, -2f));
                Physics.SyncTransforms();
                Assert.IsTrue(Contact(fireball, leader, from, to),
                    "The unobstructed sweep reaches the rear chassis.");

                var wall = Box(new Vector3(0f, 1.2f, 17f), new Vector3(4f, 3f, 0.1f));
                Physics.SyncTransforms();
                Assert.IsFalse(Contact(fireball, leader, from, to),
                    "A solid wall before body contact blocks the hit, even though the capsule reaches the chassis.");

                wall.enabled = false;
                Physics.SyncTransforms();
                Assert.IsTrue(Contact(fireball, leader, from, to),
                    "Removing the obstruction restores the same body contact.");
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void ClosePursuitReachesContactRangeAfterOneBriefPartialSlowdown()
        {
            var owner = KartAt(Vector3.zero, 2);
            var leader = KartAt(new Vector3(0, 0, 20), 1);
            var profile = CruisingProfile(leader);
            try
            {
                var fireball = Launch(owner);
                fireball.speed = 36.125f;
                // Measure pursuit independently of the runtime-only Destroy/boiling lifecycle.
                var contactRadius = fireball.hitRadius;
                fireball.hitRadius = 0f;
                var distance = 20f;
                var cruise = leader.NormalTopSpeed;
                var dt = Time.fixedDeltaTime;
                for (var i = 0; i < Mathf.CeilToInt(2f / dt); i++)
                {
                    distance += cruise * dt;
                    Move(leader, distance, cruise);
                    Tick(fireball);
                    Assert.Greater(ChassisDistance(leader, fireball.NetPosition), contactRadius,
                        "Every normal cruising step must remain clear of the actual chassis.");
                }
                Assert.Greater(ChassisDistance(leader, fireball.NetPosition),
                    contactRadius, "Cruising normally is not an unavoidable hit.");
                var closest = float.PositiveInfinity;
                for (var i = 0; i < Mathf.CeilToInt(0.4f / dt); i++)
                {
                    distance += cruise * 0.8f * dt;
                    Move(leader, distance, cruise * 0.8f);
                    Tick(fireball);
                    closest = Mathf.Min(closest, ChassisDistance(leader, fireball.NetPosition));
                }
                Assert.Less(closest, contactRadius,
                    "A 20% slowdown for 0.4 seconds reaches contact range without stopping the leader.");
            }
            finally { Object.DestroyImmediate(profile); }
        }

        [Test]
        public void AheadWaitingStepsRemainBlockedBySolidWalls()
        {
            var owner = KartAt(new Vector3(0, 0, 35), 2);
            KartAt(Vector3.zero, 1);
            var fireball = Launch(owner);
            var wall = Box(new Vector3(0, 2, 38), new Vector3(200, 4, 0.1f));
            Physics.SyncTransforms();
            for (var i = 0; i < Mathf.CeilToInt(8f / Time.fixedDeltaTime); i++)
            {
                Tick(fireball);
                Assert.LessOrEqual(fireball.NetPosition.z, wall.bounds.min.z - 0.18f);
            }
            Assert.IsTrue(fireball.gameObject.activeSelf);
        }

        [TestCase(1.6f)]
        [TestCase(2.4f)]
        [TestCase(3f)]
        public void LowRoofDoesNotLiftTheFireballIntoIt(float roofHeight)
        {
            var owner = KartAt(Vector3.zero, 2);
            KartAt(new Vector3(0, 0, 95), 1);
            // A thin roof whose top is inside the ground probe's start height, like Rome's arcades.
            Box(new Vector3(0, roofHeight + 0.05f, 35), new Vector3(20, 0.1f, 50));
            var fireball = Launch(owner, speed: 36.125f);
            var dt = Time.fixedDeltaTime;
            for (var i = 0; i < Mathf.CeilToInt(2f / dt) && fireball.NetPosition.z < 65f; i++)
            {
                Tick(fireball);
                var position = fireball.NetPosition;
                if (position.z > 10.5f && position.z < 59.5f)
                    Assert.AreEqual(1.2f, position.y - Origin.y, 0.01f, "Under the roof the shot keeps hovering over the road.");
            }
            Assert.Greater(fireball.NetPosition.z, 65f, "The shot drives through instead of pinning itself to the roof.");
        }

        [Test]
        public void GapIsCrossedLevel()
        {
            // Replace the solid floor by a road with a 6 m gap the karts jump, above a deep pit floor.
            Object.DestroyImmediate(root.GetComponentInChildren<BoxCollider>().gameObject);
            Box(new Vector3(0, -0.5f, 10), new Vector3(20, 1, 40));
            Box(new Vector3(0, -0.5f, 70), new Vector3(20, 1, 68));
            Box(new Vector3(0, -3.5f, 50), new Vector3(20, 1, 200));
            var owner = KartAt(Vector3.zero, 2);
            KartAt(new Vector3(0, 0, 95), 1);
            var fireball = Launch(owner, speed: 36.125f);
            var dt = Time.fixedDeltaTime;
            for (var i = 0; i < Mathf.CeilToInt(2f / dt) && fireball.NetPosition.z < 60f; i++)
            {
                Tick(fireball);
                Assert.AreEqual(1.2f, fireball.NetPosition.y - Origin.y, 0.01f, "Gaps keep the road's hover height.");
            }
            Assert.Greater(fireball.NetPosition.z, 60f, "The shot crosses instead of dropping in and pinning at the far edge.");
        }

        [Test]
        public void LongDropIsFollowedDown()
        {
            // The road continues 3 m lower with no far edge within a kart jump.
            Object.DestroyImmediate(root.GetComponentInChildren<BoxCollider>().gameObject);
            Box(new Vector3(0, -0.5f, 10), new Vector3(20, 1, 40));
            Box(new Vector3(0, -3.5f, 115), new Vector3(20, 1, 170));
            var owner = KartAt(Vector3.zero, 2);
            KartAt(new Vector3(0, -3, 95), 1);
            var fireball = Launch(owner, speed: 36.125f);
            var dt = Time.fixedDeltaTime;
            for (var i = 0; i < Mathf.CeilToInt(2f / dt) && fireball.NetPosition.z < 60f; i++) Tick(fireball);
            Assert.Greater(fireball.NetPosition.z, 60f);
            Assert.AreEqual(-1.8f, fireball.NetPosition.y - Origin.y, 0.01f, "Past a kart jump the shot hovers over the lower road.");
        }

        [Test]
        public void MissingLeaderKeepsFollowingTrack()
        {
            var owner = KartAt(Vector3.zero, 2);
            var leader = KartAt(new Vector3(0, 0, 90), 1);
            var fireball = Launch(owner);
            owner.enabled = false;
            leader.enabled = false;
            var before = fireball.NetPosition;
            for (var i = 0; i < 10; i++) Tick(fireball);
            Assert.IsNull(fireball.ChosenTarget);
            Assert.Greater(fireball.NetPosition.z, before.z + 5f);
        }

        void StraightApproachRoad()
        {
            // Keep these forward-pressure assertions well away from the solved line's corner approaches.
            main.SetNodes(new[]
            {
                new TrackPath.Node { position = Vector3.zero, width = 8f },
                new TrackPath.Node { position = new Vector3(0, 0, 1000), width = 8f },
                new TrackPath.Node { position = new Vector3(1000, 0, 1000), width = 8f },
                new TrackPath.Node { position = new Vector3(1000, 0, 0), width = 8f }
            });
            track.InvalidateLines();
            Box(new Vector3(500, -0.5f, 500), new Vector3(2500, 1, 2500));
        }

        TrackPath Path(bool closed, params Vector3[] positions)
        {
            var go = new GameObject(closed ? "Main" : "Route");
            go.transform.SetParent(root.transform, false);
            var path = go.AddComponent<TrackPath>();
            path.closed = closed;
            var nodes = new TrackPath.Node[positions.Length];
            for (var i = 0; i < positions.Length; i++) nodes[i] = new TrackPath.Node { position = positions[i], width = 8f };
            path.SetNodes(nodes);
            track.InvalidateLines();
            return path;
        }

        Kart KartAt(Vector3 position, int rank)
        {
            var go = new GameObject("Racer");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = position;
            var kart = go.AddComponent<Kart>();
            Invoke(kart, "Awake");
            Invoke(kart.Physics, "Awake");
            Invoke(kart.Effects, "Awake");
            Invoke(kart.Progress, "Awake");
            Invoke(kart, "OnEnable");
            karts.Add(kart);
            kart.Progress.Begin(track, 3);
            // These fixtures are racing on lap one, not the grid's nearest side of the start/finish line.
            kart.Progress.ApplyRemote(1, kart.Progress.PathDistance);
            Rank(kart, rank);
            return kart;
        }

        static KartPhysicsProfile CruisingProfile(Kart kart)
        {
            kart.gameObject.layer = MHK.Core.GameLayers.Kart;
            var profile = ScriptableObject.CreateInstance<KartPhysicsProfile>();
            kart.Physics.Profile = profile;
            kart.Physics.SpeedScale = KartPhysics.SpeedScaleFor(profile, kart.Physics.ClassFactor, 26f, 1f);
            return profile;
        }

        static KartPhysicsProfile ContactProfile(Kart kart)
        {
            kart.gameObject.layer = MHK.Core.GameLayers.Kart;
            var profile = ScriptableObject.CreateInstance<KartPhysicsProfile>();
            // Profile axes are forward/up/side. The resulting box is 2 m wide and 4 m long.
            profile.chassisSize = new Vector3(2f, 0.5f, 1f);
            profile.chassisCollOffset = new Vector3(0.25f, 1.2f, 0f);
            kart.Physics.Profile = profile;
            return profile;
        }

        static float ChassisDistance(Kart kart, Vector3 position) =>
            Vector3.Distance(position, kart.Physics.Chassis.ClosestPoint(position));

        static bool Contact(TrackFireball fireball, Kart target, Vector3 from, Vector3 to)
        {
            var method = typeof(TrackFireball).GetMethod("LeaderContact", PrivateInstance);
            Assert.IsNotNull(method, "TrackFireball must expose its side-effect-free private contact query.");
            return (bool)method.Invoke(fireball, new object[] { target, from, to, Vector3.zero });
        }

        void Move(Kart kart, float distance, float speed, float lateral = 0f)
        {
            // Keep the profile-backed chassis above the road, as in an actual race.
            var tangent = main.GetFlatTangent(distance);
            kart.transform.SetPositionAndRotation(main.GetPoint(distance) + Vector3.up * 0.4f
                + Vector3.Cross(Vector3.up, tangent) * lateral, Quaternion.LookRotation(tangent));
            kart.Physics.Body.position = kart.transform.position;
            kart.Physics.Body.rotation = kart.transform.rotation;
            kart.Physics.Body.linearVelocity = kart.transform.forward * speed;
            kart.Progress.Begin(track, 3);
            kart.Progress.ApplyRemote(1, distance);
            Physics.SyncTransforms();
        }

        static void Rank(Kart kart, int rank) => typeof(RacerProgress).GetProperty("Position").SetValue(kart.Progress, rank);

        TrackFireball Launch(Kart owner, bool backwards = false, float selfTargetDelay = 0f, float speed = 72.25f)
        {
            var go = new GameObject("Fireball");
            go.transform.SetParent(root.transform, false);
            var fireball = go.AddComponent<TrackFireball>();
            fireball.speed = speed;
            fireball.lifetime = 30f;
            fireball.hitRadius = 1f;
            typeof(TrackFireball).GetField("selfTargetDelay", PrivateInstance).SetValue(fireball, selfTargetDelay);
            Physics.SyncTransforms();
            fireball.Launch(new PowerupContext(owner, null, backwards, 0));
            return fireball;
        }

        void ReachWall(TrackFireball fireball, BoxCollider wall, bool sideWall)
        {
            Physics.SyncTransforms();
            for (var i = 0; i < Mathf.CeilToInt(0.75f / Time.fixedDeltaTime); i++)
            {
                Tick(fireball);
                var gap = sideWall ? wall.bounds.min.x - fireball.NetPosition.x : wall.bounds.min.z - fireball.NetPosition.z;
                if (gap <= 0.225f)
                {
                    Assert.AreEqual(Vector3.zero, fireball.NetVelocity, "Impact begins with a stop, not immediate sliding.");
                    return;
                }
            }
            Assert.Fail("The released fireball must actually reach the wall before checking recovery.");
        }

        BoxCollider Box(Vector3 centre, Vector3 size)
        {
            var go = new GameObject("Solid world collider") { layer = GroundLayer };
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = centre;
            var box = go.AddComponent<BoxCollider>();
            box.size = size;
            return box;
        }

        static void Tick(PowerupBehaviour item) => typeof(PowerupBehaviour).GetMethod("StepOnce", PrivateInstance).Invoke(item, null);
        static void Invoke(object component, string method) => component.GetType().GetMethod(method, PrivateInstance).Invoke(component, null);
    }
}
