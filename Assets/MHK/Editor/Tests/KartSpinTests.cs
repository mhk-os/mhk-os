using System.Reflection;
using MHK.Ghosts;
using MHK.Karts;
using MHK.Modding;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MHK.Tests
{
    public class KartSpinTests
    {
        const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
        Kart kart;
        KartEffects effects;
        StatusEffectDefinition puddle, banana;

        [SetUp]
        public void SetUp()
        {
            kart = new GameObject("Spin test").AddComponent<Kart>();
            Invoke(kart, "Awake");
            Invoke(kart.Physics, "Awake");
            effects = kart.Effects;
            Invoke(effects, "Awake");

            puddle = Spin("mhke.hit.waterbomb", 2f, 6f);
            puddle.lockControls = true;
            banana = Spin("mhkt.hit.banana", 1f, 2f);
            banana.steeringMultiplier = 0.1f;
            banana.maxSpeedMultiplier = 0.2f;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(kart.gameObject);
            Object.DestroyImmediate(puddle);
            Object.DestroyImmediate(banana);
        }

        [Test]
        public void PuddleKeepsFullSpeedUntilUnlockAndSnapsForward()
        {
            effects.Apply(puddle);
            Assert.That(Turn(0.0625f), Is.EqualTo(135f).Within(0.001f));
            Tick(1.8125f);
            Assert.IsTrue(effects.ControlsLocked);
            Assert.That(Turn(0.0625f), Is.EqualTo(135f).Within(0.001f));
            Assert.AreNotEqual(0f, effects.SpinAngle);

            Tick(0.0625f);
            Assert.IsFalse(effects.ControlsLocked);
            Assert.AreEqual(0f, effects.SpinAngle);
        }

        [TestCase(2f, 45f)]
        [TestCase(6f, 135f)]
        public void BananaSpinsAtFullRateUntilSteeringReturns(float turnsPerSecond, float step)
        {
            banana.spinTurnsPerSecond = turnsPerSecond;
            effects.Apply(banana);
            Assert.That(Turn(0.0625f), Is.EqualTo(step).Within(0.001f));
            Tick(banana.duration - 3 * 0.0625f);
            Assert.IsFalse(effects.ControlsLocked);
            Assert.AreEqual(0.1f, effects.SteeringMultiplier);
            Assert.That(Turn(0.0625f), Is.EqualTo(step).Within(0.001f));
            Assert.AreNotEqual(0f, effects.SpinAngle);

            Tick(0.0625f);
            Assert.AreEqual(1f, effects.SteeringMultiplier);
            Assert.AreEqual(0f, effects.SpinAngle);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void RefreshedPuddleHandsBackToLongerSpinWithoutJumping(bool puddleFirst)
        {
            banana.lockControls = true;
            if (puddleFirst) effects.Apply(puddle, durationOverride: 0.25f);
            effects.Apply(banana);
            if (!puddleFirst) effects.Apply(puddle, durationOverride: 0.25f);
            Tick(0.125f);
            var before = effects.SpinAngle;
            effects.Apply(puddle, durationOverride: 0.25f);
            Assert.AreEqual(before, effects.SpinAngle);
            Tick(0.125f);
            Assert.That(Turn(0.0625f), Is.EqualTo(135f).Within(0.001f));

            before = effects.SpinAngle;
            Tick(0.0625f);
            Assert.IsFalse(effects.Has(puddle));
            Assert.IsTrue(effects.ControlsLocked);
            Assert.That(Mathf.DeltaAngle(before, effects.SpinAngle), Is.EqualTo(135f).Within(0.001f));
            Assert.That(Turn(0.0625f), Is.EqualTo(45f).Within(0.001f));
        }

        [Test]
        public void DurationOverrideEndsMidTurnAndRejectedHitAlsoSnapsForward()
        {
            effects.Apply(banana, durationOverride: 0.1875f);
            Tick(0.125f);
            Assert.AreNotEqual(0f, effects.SpinAngle);
            Tick(0.0625f);
            Assert.AreEqual(0f, effects.SpinAngle);
            effects.Apply(puddle, usage: 7);
            Assert.That(Turn(0.0625f), Is.EqualTo(135f).Within(0.001f));
            effects.RemoveUsage(7);
            Assert.AreEqual(0f, effects.SpinAngle);
        }

        [Test]
        public void RespawnResumesSurvivingSpinAndEliminationClearsIt()
        {
            banana.freezeKart = true;
            effects.Apply(banana);
            Tick(0.125f);
            effects.ClearForRespawn();
            Assert.AreEqual(0f, effects.SpinAngle);
            Assert.IsTrue(effects.ControlsLocked);
            Assert.That(Turn(0.0625f), Is.EqualTo(45f).Within(0.001f));
            effects.ClearAll();
            Assert.AreEqual(0f, effects.SpinAngle);
        }

        [TestCase(true, false, -4f)]
        [TestCase(false, false, 0f)]
        [TestCase(true, true, 0f)]
        public void AHeldKartInTheAirDropsOnlyWhenNothingElseHoldsItUp(bool falls, bool alsoFrozen, float expectedFall)
        {
            banana.freezeKart = true;
            banana.fallsWhileHeld = falls;
            puddle.freezeKart = alsoFrozen;
            effects.Apply(banana);
            if (alsoFrozen) effects.Apply(puddle);
            kart.Physics.Body.linearVelocity = new Vector3(9f, -4f, 7f);
            Tick(0.02f);
            Assert.AreEqual(new Vector3(0f, expectedFall, 0f), kart.Physics.Body.linearVelocity);
        }

        [Test]
        public void UnrelatedFreezeDoesNotProlongPuddle()
        {
            banana.spinTurns = 0f;
            banana.duration = 3f;
            banana.freezeKart = true;
            effects.Apply(banana);
            effects.Apply(puddle);
            Tick(1.875f);
            Assert.AreNotEqual(0f, effects.SpinAngle);
            Tick(0.125f);
            Assert.IsTrue(effects.ControlsLocked);
            Assert.AreEqual(0f, effects.SpinAngle);
        }

        [Test]
        public void RemotePuddleKeepsTurningPastNominalEndUntilSnapshotDropsIt()
        {
            typeof(Kart).GetProperty(nameof(Kart.IsRemote)).SetValue(kart, true);
            effects.ShowRemote(puddle);
            Tick(1.875f);
            var before = effects.SpinAngle;
            effects.SyncRemote(new[] { puddle });
            Assert.AreEqual(before, effects.SpinAngle);
            Tick(0.125f);
            Assert.That(Turn(0.0625f), Is.EqualTo(135f).Within(0.001f));
            effects.SyncRemote(System.Array.Empty<StatusEffectDefinition>());
            Assert.AreEqual(0f, effects.SpinAngle);
            Assert.IsFalse(effects.ControlsLocked);
        }

        [Test]
        public void GhostTurnsThroughZeroButDoesNotRewindIntoASnap()
        {
            var data = new GhostData
            {
                header = new GhostHeader { tickSeconds = 0.0625f },
                frames = new[]
                {
                    new GhostFrame { rotation = Quaternion.identity, flags = GhostFrameFlags.Spinning, spinAngle = 315f },
                    new GhostFrame { rotation = Quaternion.identity, flags = GhostFrameFlags.Spinning },
                    new GhostFrame { rotation = Quaternion.identity, flags = GhostFrameFlags.Spinning, spinAngle = 45f },
                    new GhostFrame { rotation = Quaternion.identity },
                },
            };
            data.Sample(0.03125, out var beforeWrap);
            data.Sample(0.15625, out var beforeSnap);
            data.Sample(0.1875, out var afterSnap);
            Assert.AreEqual(337.5f, beforeWrap.spinAngle);
            Assert.AreEqual(67.5f, beforeSnap.spinAngle);
            Assert.AreEqual(0f, afterSnap.spinAngle);
        }

        [TestCase(0f, 1f)]
        [TestCase(0.5f, -1f)]
        public void OilSwingsTheNoseAndSlidesSidewaysWithoutSteering(float elapsed, float direction)
        {
            var oil = ScriptableObject.CreateInstance<StatusEffectDefinition>();
            var ground = new GameObject("Oil test road");
            var physics = kart.Physics;
            try
            {
                oil.useCharacterAnimation = false;
                oil.gripMultiplier = 0.25f;
                oil.fishtail = 1f;
                physics.Profile = AssetDatabase.LoadAssetAtPath<KartPhysicsProfile>("Packages/org.mhkose.sdk/Settings/DefaultKartPhysics.asset");
                ground.transform.position = new Vector3(20000f, 500f, 20000f);
                ground.AddComponent<BoxCollider>().size = new Vector3(10f, 1f, 10f);
                var position = ground.transform.position + Vector3.up * (0.499f + physics.RestHeight);
                physics.Teleport(position, Quaternion.identity);
                Physics.SyncTransforms();

                effects.Apply(oil);
                if (elapsed > 0f) Tick(elapsed);
                physics.Body.linearVelocity = Vector3.forward * 20f;
                physics.Step(default, Time.fixedDeltaTime);
                Assert.Greater(physics.Body.angularVelocity.y * direction, 0.05f);
                Assert.Less(physics.Body.linearVelocity.x * direction, -0.05f);

                Tick(oil.duration);
                physics.Teleport(position, Quaternion.identity);
                physics.Body.linearVelocity = Vector3.forward * 20f;
                physics.Step(default, Time.fixedDeltaTime);
                Assert.That(physics.Body.angularVelocity.y, Is.EqualTo(0f).Within(0.001f));
                Assert.That(physics.Body.linearVelocity.x, Is.EqualTo(0f).Within(0.001f));
            }
            finally
            {
                Invoke(physics, "OnDisable");
                Invoke(physics, "OnDestroy");
                Object.DestroyImmediate(ground);
                Object.DestroyImmediate(oil);
            }
        }

        static StatusEffectDefinition Spin(string id, float duration, float speed)
        {
            var effect = ScriptableObject.CreateInstance<StatusEffectDefinition>();
            effect.name = id;
            effect.duration = duration;
            effect.characterAnimation = CharacterAnimRole.Shake;
            effect.spinTurns = 1f;
            effect.spinTurnsPerSecond = speed;
            return effect;
        }

        void Tick(float seconds) => Invoke(effects, "Tick", seconds);

        float Turn(float seconds)
        {
            var before = effects.SpinAngle;
            Tick(seconds);
            return Mathf.DeltaAngle(before, effects.SpinAngle);
        }

        static void Invoke(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, PrivateInstance).Invoke(target, args);
    }
}
