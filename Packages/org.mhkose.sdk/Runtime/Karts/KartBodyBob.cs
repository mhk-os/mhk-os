using MHK.Modding;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Moves a kart's body up, down and sideways for status effects with a body bob. Only the look changes.</summary>
    public sealed class KartBodyBob
    {
        const float MinForwardSpeed = 1f;

        BodyBob shown;
        float cycle, weight;

        /// <summary>Offset of the body in metres, in the kart's space.</summary>
        public Vector3 Offset { get; private set; }

        public Quaternion Rotation { get; private set; } = Quaternion.identity;

        /// <summary>
        /// Pass null when no active effect bobs. The bob also fades out at low speed and while another hit animates
        /// the kart.
        /// </summary>
        public void Update(float dt, BodyBob active, float forwardSpeed, bool hitAnimating)
        {
            if (active != null) shown = active;
            if (shown == null || dt <= 0f) return;
            var target = active != null && forwardSpeed > MinForwardSpeed && !hitAnimating ? 1f : 0f;
            var fade = target > weight ? shown.fadeIn : shown.fadeOut;
            weight = fade > 0f ? Mathf.MoveTowards(weight, target, dt / fade) : target;
            if (weight <= 0f && active == null)
            {
                Reset();
                return;
            }
            cycle += dt * shown.frequency;
            cycle -= Mathf.Floor(cycle);
            Pose(Mathf.SmoothStep(0f, 1f, weight));
        }

        /// <summary>Stops the bob at once, without a fade.</summary>
        public void Reset()
        {
            shown = null;
            cycle = weight = 0f;
            Offset = Vector3.zero;
            Rotation = Quaternion.identity;
        }

        void Pose(float w)
        {
            var angle = 2f * Mathf.PI * cycle;
            Offset = w * new Vector3(shown.sway * Mathf.Sin(angle), shown.raise + shown.height * shown.Lift(cycle), 0f);
            Rotation = Quaternion.Euler(w * shown.pitch * Mathf.Sin(angle), 0f, w * shown.roll * Mathf.Cos(angle));
        }
    }
}
