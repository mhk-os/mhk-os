using MHK.Karts;
using MHK.Powerups;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Turns the steering and pedal wishes of a computer driver into key presses like a player's.</summary>
    internal sealed class AIKeys
    {
        const float Tolerance = 0.04f;

        int steerKey;
        bool throttleKey, brakeKey;
        float steerHeld, throttleHeld, brakeHeld;

        /// <summary>
        /// <paramref name="dig"/> is null above ground. <paramref name="minHold"/> is the shortest time in seconds
        /// between key changes.
        /// </summary>
        public void Press(KartPhysics physics, MolehillPowerup dig, ref KartInput input, float dt, float minHold)
        {
            steerHeld += dt;
            throttleHeld += dt;
            brakeHeld += dt;

            var wheel = dig != null ? dig.SteerShare : physics.SteerCommand01;
            var releaseStep = dig != null ? dig.SteerShareStep(minHold) : ReleaseStep(physics.Profile, minHold);
            var steer = SteerKeyFor(Mathf.Clamp(input.steer, -1f, 1f), wheel, steerKey, releaseStep);
            if (steer != steerKey && steerHeld >= minHold)
            {
                steerKey = steer;
                steerHeld = 0f;
            }

            var brakeWish = Mathf.Clamp01(input.brake);
            var throttleWish = brakeWish > 0f ? 0f : Mathf.Clamp01(input.throttle);
            Tap(ref brakeKey, ref brakeHeld, brakeWish, physics.Reversing ? physics.Throttle : physics.BrakeAmount, minHold);
            Tap(ref throttleKey, ref throttleHeld, throttleWish, physics.Reversing ? physics.BrakeAmount : physics.Throttle, minHold);

            input.steer = steerKey;
            input.brake = brakeKey ? 1f : 0f;
            input.throttle = throttleKey && !brakeKey ? 1f : 0f;
        }

        static int SteerKeyFor(float wish, float wheel, int current, float releaseStep)
        {
            if (wheel * wish < 0f && Mathf.Abs(wheel) > Tolerance) return 0;
            if (Mathf.Abs(wish) > Mathf.Abs(wheel) + Tolerance) return wish > 0f ? 1 : -1;
            if (Mathf.Abs(wish) < Mathf.Abs(wheel) - Tolerance)
                return Mathf.Abs(wish) <= Tolerance || Mathf.Abs(wheel) - Mathf.Abs(wish) >= releaseStep ? 0 : wheel > 0f ? -1 : 1;
            return current;
        }

        static float ReleaseStep(KartPhysicsProfile p, float minHold) =>
            p != null && p.maxSteeringAngle > 0f ? p.steeringRestSpeed * minHold / p.maxSteeringAngle : 1f;

        static void Tap(ref bool key, ref float held, float wish, float current, float minHold)
        {
            bool want;
            if (wish <= 0f) want = false;
            else if (wish >= 1f - Tolerance) want = true;
            else if (current < wish - Tolerance) want = true;
            else if (current > wish + Tolerance) want = false;
            else want = key;
            if (want == key || held < minHold) return;
            key = want;
            held = 0f;
        }
    }
}
