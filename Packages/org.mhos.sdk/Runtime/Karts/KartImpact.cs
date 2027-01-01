using MHK.Modding;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>How hard and on which side a kart was hit in a collision.</summary>
    public readonly struct KartImpact
    {
        /// <summary>Seconds after an impact in which further ones are ignored.</summary>
        public const float CooldownSeconds = 0.2f;
        const float ScratchShare = 0.75f;
        const float FrontThreshold = 10f, BackThreshold = 7f, SideThreshold = 5f;

        /// <summary>Change of speed in metres per second, without the speed scale of the engine class.</summary>
        public readonly float deltaV;
        /// <summary>The collision animation for the side that was hit.</summary>
        public readonly CharacterAnimRole side;
        public readonly ContactPoint contact;
        readonly float threshold;

        KartImpact(float deltaV, CharacterAnimRole side, float threshold, ContactPoint contact)
        {
            this.deltaV = deltaV;
            this.side = side;
            this.threshold = threshold;
            this.contact = contact;
        }

        /// <summary>A light hit that shakes the driver without counting as a crash.</summary>
        public bool IsScratch => deltaV < threshold;

        /// <summary>Returns false when the hit is too soft to count.</summary>
        public static bool TryClassify(Kart kart, Collision c, out KartImpact impact)
        {
            impact = default;
            if (c.contactCount == 0) return false;
            var contact = c.GetContact(0);
            var dv = c.impulse.magnitude / Mathf.Max(1f, kart.Physics.Body.mass);
            if (dv <= 0f) dv = Mathf.Abs(Vector3.Dot(c.relativeVelocity, contact.normal));
            dv = kart.Physics.ToOriginalSpeed(dv);
            var local = kart.transform.InverseTransformDirection(contact.point - kart.transform.position);
            CharacterAnimRole side;
            float threshold;
            if (Mathf.Abs(local.z) > Mathf.Abs(local.x))
            {
                side = local.z > 0f ? CharacterAnimRole.CollideFront : CharacterAnimRole.CollideBack;
                threshold = local.z > 0f ? FrontThreshold : BackThreshold;
            }
            else
            {
                side = local.x > 0f ? CharacterAnimRole.CollideRight : CharacterAnimRole.CollideLeft;
                threshold = SideThreshold;
            }
            if (dv < ScratchShare * threshold) return false;
            impact = new KartImpact(dv, side, threshold, contact);
            return true;
        }
    }
}
