using System.Collections.Generic;
using System.Reflection;
using MHK.Core;
using MHK.Karts;
using MHK.Race;
using NUnit.Framework;
using UnityEngine;

namespace MHK.Tests
{
    public class TrackEventTests
    {
        GameObject root, ground, storm;
        TrackEvent timeline;
        RaceManager race, previous;
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [SetUp]
        public void SetUp()
        {
            previous = RaceManager.Current;
            root = new GameObject("Test track");
            race = root.AddComponent<RaceManager>();
            Invoke(race, "Awake");
            Set(nameof(RaceManager.Session), new GameSession());
            Set(nameof(RaceManager.Laps), 2);
            Set(nameof(RaceManager.ClockRunning), true);
            ground = Child("Bridge");
            storm = Child("Storm");
            timeline = Child("Event").AddComponent<TrackEvent>();
            timeline.changes = new[]
            {
                new TrackEvent.Change { target = storm, active = true },
                new TrackEvent.Change { target = ground, active = false, delay = 1 }
            };
            Invoke(timeline, "Awake");
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(root);
            typeof(RaceManager).GetProperty(nameof(RaceManager.Current)).SetValue(null, previous);
        }

        [TestCase(1, 1)]
        [TestCase(5, 3)]
        [TestCase(6, 3)]
        public void ADriverCountsOnceAndTheWarningPrecedesTheDrop(int field, int required)
        {
            for (int i = 0; i < field; i++) AddDriver();
            for (int i = 0; i < required; i++)
            {
                Step(100 + i);
                Assert.IsFalse(storm.activeSelf);
                race.Karts[i].Progress.LapTimes.Add(82f);
                // A fast driver finishes before the others even reach the gate.
                if (i == 0) race.Karts[i].Progress.LapTimes.Add(77f);
            }
            Step(120);
            Assert.IsTrue(storm.activeSelf);
            Assert.IsTrue(ground.activeSelf);
            Step(120 + Mathf.CeilToInt(1.1f / Time.fixedDeltaTime));
            Assert.IsFalse(ground.activeSelf);
        }

        [Test]
        public void NoSecondLapInASingleLapTrialOrBattle()
        {
            AddDriver().Progress.LapTimes.Add(54f);
            Set(nameof(RaceManager.Laps), 1);
            race.Session.mode = GameMode.TimeTrial;
            Step(5000);
            Assert.IsFalse(storm.activeSelf);
            race.Session.mode = GameMode.Battle;
            Set(nameof(RaceManager.Laps), int.MaxValue);
            Step(10000);
            Assert.IsFalse(storm.activeSelf);
        }

        [Test]
        public void SeekBackRestoresTheBridgeBeforeCancellingTheStorm()
        {
            var sample = typeof(TrackEvent).GetMethod("SetTime", Private);
            void Seek(double time) => sample.Invoke(timeline, new object[] { time, false });
            Seek(12.0);
            Assert.IsFalse(ground.activeSelf);
            Seek(.4);
            Assert.IsTrue(ground.activeSelf);
            Assert.IsTrue(storm.activeSelf);
            Seek(-1.0);
            Assert.IsFalse(storm.activeSelf);
            Seek(1.0);
            Assert.IsFalse(ground.activeSelf);
            Assert.IsTrue(storm.activeSelf);
        }

        GameObject Child(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            return go;
        }

        Kart AddDriver()
        {
            var kart = Child("Kart").AddComponent<Kart>();
            typeof(Kart).GetProperty(nameof(Kart.Progress)).SetValue(kart, kart.GetComponent<RacerProgress>());
            ((List<Kart>)race.Karts).Add(kart);
            return kart;
        }

        void Step(int tick)
        {
            Set(nameof(RaceManager.RaceTicks), tick);
            Invoke(timeline, "FixedUpdate");
        }

        static void Invoke(object instance, string method) => instance.GetType().GetMethod(method, Private).Invoke(instance, null);
        void Set(string property, object value) => typeof(RaceManager).GetProperty(property).SetValue(race, value);
    }
}
