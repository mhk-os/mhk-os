using System.Collections.Generic;
using MHK.Karts;
using UnityEngine;

namespace MHK.Validation
{
    /// <summary>A stretch of a recorded run to simulate again, with one entry per tick.</summary>
    public sealed class ResimWindow
    {
        public KartValidator owner;
        public KartSpec spec;
        public float tickSeconds;
        /// <summary>Tick of the first entry.</summary>
        public int firstTick;
        /// <summary>Ticks that follow the recorded poses before the kart drives freely, so that its physics can settle.</summary>
        public int warmup;
        public Vector3[] position, velocity, angularVelocity;
        public Quaternion[] rotation;
        public KartKeys[] keys;
        public float[] steerCommand;
        /// <summary>Entry whose position is compared. It lies before the end if something pushed the recorded kart.</summary>
        public int compareIndex;

        public int Count => position.Length;
        /// <summary>Metres driven freely up to an entry.</summary>
        public float TravelledTo(int end)
        {
            var d = 0f;
            for (var i = warmup + 2; i <= end && i < Count; i++) d += Vector3.Distance(position[i - 1], position[i]);
            return d;
        }
    }

    /// <summary>Result of one <see cref="ResimWindow"/>.</summary>
    public readonly struct ResimOutcome
    {
        /// <summary>Metres between the simulated and the recorded position.</summary>
        public readonly float error;
        /// <summary>Entry of the window that was compared.</summary>
        public readonly int index;
        /// <summary>The comparison stopped early because one of the karts hit something.</summary>
        public readonly bool touched;

        public ResimOutcome(float error, int index, bool touched)
        {
            this.error = error;
            this.index = index;
            this.touched = touched;
        }
    }

    /// <summary>
    /// Drives a kart with the recorded keys and measures how far it ends up from the recorded position. Each
    /// <see cref="Step"/> simulates one tick, so the work can be spread over frames.
    /// </summary>
    public sealed class Resimulator
    {
        readonly TrackContext track;
        readonly Queue<ResimWindow> queue = new();
        ResimWindow current;
        ResimKart kart;
        int index;

        public Resimulator(TrackContext track) => this.track = track;

        public void Enqueue(ResimWindow window) => queue.Enqueue(window);

        /// <summary>Returns false when there is nothing left to do.</summary>
        public bool Step()
        {
            if (current == null)
            {
                if (queue.Count == 0) return false;
                current = queue.Dequeue();
                kart = track.KartFor(current.spec);
                index = 1;
            }
            var w = current;
            var phys = kart.physics;
            if (index >= w.compareIndex)
            {
                var at = w.compareIndex;
                Finish(Vector3.Distance(phys.Body.position, w.position[at]), at, at < w.Count - 1);
                return true;
            }
            var h = w.tickSeconds;
            if (index <= w.warmup + 1) Drive(w, phys);
            phys.Step(Input(w, index), h);
            if (index == w.warmup + 1) kart.contacts.Touched = false;
            if (index > w.warmup)
            {
                track.Physics.Simulate(h);
                if (kart.contacts.Touched)
                {
                    Finish(Vector3.Distance(phys.Body.position, w.position[index + 1]), index + 1, true);
                    return true;
                }
            }
            index++;
            return true;
        }

        void Finish(float error, int at, bool touched)
        {
            var w = current;
            current = null;
            w.owner.ReportWindow(w, new ResimOutcome(error, at, touched));
        }

        /// <summary>
        /// Puts the kart on the recorded pose. The transform must be set as well as the rigidbody, or it pulls the body back
        /// when the simulation syncs transforms.
        /// </summary>
        void Drive(ResimWindow w, KartPhysics phys)
        {
            if (index == 1)
            {
                phys.Teleport(w.position[1], w.rotation[1]);
                var k = w.keys[1];
                phys.PrimeInput(w.steerCommand[1], (k & KartKeys.Throttle) != 0, (k & (KartKeys.Brake | KartKeys.Parked)) != 0);
            }
            phys.transform.SetPositionAndRotation(w.position[index], w.rotation[index]);
            var body = phys.Body;
            body.position = w.position[index];
            body.rotation = w.rotation[index];
            body.linearVelocity = w.velocity[index];
            body.angularVelocity = w.angularVelocity[index];
        }

        static KartInput Input(ResimWindow w, int i) => new KartSample { keys = w.keys[i] }.Input;
    }
}
