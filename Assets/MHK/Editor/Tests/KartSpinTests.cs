using System.Reflection;
using MHK.Karts;
using MHK.Modding;
using NUnit.Framework;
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
            puddle.steadySpin = true;
            banana = Spin("mhkt.hit.banana", 3f, 2f);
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
            Tick(1.875f);
            Render(1.8125f);
            Assert.IsTrue(effects.ControlsLocked);
            Assert.That(Turn(0.0625f), Is.EqualTo(135f).Within(0.001f));
            Assert.AreNotEqual(0f, effects.SpinAngle);

            Tick(0.125f);
            Assert.IsFalse(effects.ControlsLocked);
            Assert.AreEqual(0f, effects.SpinAngle);
            Render(0.0625f);
            Assert.AreEqual(0f, effects.SpinAngle);
        }

        [Test]
        public void BananaSpinsThroughReducedSteeringThenSlowsToFaceForward()
        {
            effects.Apply(banana);
            Tick(2.875f);
            Render(2.8125f);
            Assert.IsFalse(effects.ControlsLocked);
            Assert.AreEqual(0.1f, effects.SteeringMultiplier);
            var step = Turn(0.0625f);
            Assert.That(step, Is.EqualTo(45f).Within(0.001f));

            var before = effects.SpinAngle;
            Tick(0.125f);
            Assert.AreEqual(1f, effects.SteeringMultiplier);
            Assert.AreEqual(before, effects.SpinAngle);
            var first = Turn(0.0625f);
            Assert.That(first, Is.InRange(step * 0.9f, step));
            var previous = first;
            for (var i = 0; i < 32; i++)
            {
                var turned = Turn(0.0625f);
                Assert.That(turned, Is.InRange(0f, previous));
                previous = turned;
            }
            Assert.AreEqual(0f, previous);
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
            Render(0.125f);
            var before = effects.SpinAngle;
            effects.Apply(puddle, durationOverride: 0.25f);
            Assert.AreEqual(before, effects.SpinAngle);
            Tick(0.1875f);
            Assert.That(Turn(0.0625f), Is.EqualTo(135f).Within(0.001f));

            before = effects.SpinAngle;
            Tick(0.0625f);
            Assert.IsFalse(effects.Has(puddle));
            Assert.IsTrue(effects.ControlsLocked);
            Assert.AreEqual(before, effects.SpinAngle);
            Assert.That(Turn(0.0625f), Is.EqualTo(45f).Within(0.001f));
        }

        [Test]
        public void NewHitTakesOverEaseOutAndRejectedUseStopsIt()
        {
            effects.Apply(banana, durationOverride: 0.25f);
            Render(0.125f);
            Tick(0.25f);
            Render(0.0625f);
            var before = effects.SpinAngle;
            Assert.AreNotEqual(0f, before);
            effects.Apply(puddle, usage: 7);
            Assert.AreEqual(before, effects.SpinAngle);
            Assert.That(Turn(0.0625f), Is.EqualTo(135f).Within(0.001f));
            effects.RemoveUsage(7);
            Render(0.0625f);
            Assert.AreEqual(0f, effects.SpinAngle);
        }

        [Test]
        public void RespawnResumesSurvivingSpinAndEliminationClearsEvenTheEaseOut()
        {
            banana.freezeKart = true;
            effects.Apply(banana);
            Render(0.125f);
            effects.ClearForRespawn();
            Assert.AreEqual(0f, effects.SpinAngle);
            Assert.IsTrue(effects.ControlsLocked);
            Assert.That(Turn(0.0625f), Is.EqualTo(45f).Within(0.001f));
            Tick(3f);
            Assert.Greater(Turn(0.0625f), 0f);
            effects.ClearAll();
            Render(0.0625f);
            Assert.AreEqual(0f, effects.SpinAngle);
        }

        [Test]
        public void UnrelatedFreezeDoesNotProlongPuddle()
        {
            banana.spinTurns = 0f;
            banana.freezeKart = true;
            effects.Apply(banana);
            effects.Apply(puddle);
            Render(0.125f);
            Tick(2f);
            Assert.IsTrue(effects.ControlsLocked);
            Render(0.0625f);
            Assert.AreEqual(0f, effects.SpinAngle);
        }

        [Test]
        public void RemotePuddleKeepsTurningPastNominalEndUntilSnapshotDropsIt()
        {
            typeof(Kart).GetProperty(nameof(Kart.IsRemote)).SetValue(kart, true);
            effects.ShowRemote(puddle);
            Tick(1.875f);
            Render(1.875f);
            var before = effects.SpinAngle;
            effects.SyncRemote(new[] { puddle });
            Assert.AreEqual(before, effects.SpinAngle);
            Tick(0.1875f);
            Assert.That(Turn(0.0625f), Is.EqualTo(135f).Within(0.001f));
            effects.SyncRemote(System.Array.Empty<StatusEffectDefinition>());
            Assert.AreEqual(0f, effects.SpinAngle);
            Assert.IsFalse(effects.ControlsLocked);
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

        // The fixed timer and the rendered pose do not have to advance together.
        void Tick(float seconds) => Invoke(effects, "Tick", seconds);
        void Render(float seconds) => Invoke(effects, "AdvanceSpin", seconds);

        float Turn(float seconds)
        {
            var before = effects.SpinAngle;
            Render(seconds);
            return Mathf.DeltaAngle(before, effects.SpinAngle);
        }

        static void Invoke(object target, string method, params object[] args) =>
            target.GetType().GetMethod(method, PrivateInstance).Invoke(target, args);
    }
}
