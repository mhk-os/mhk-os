using System.Collections.Generic;
using MHK.Karts;
using MHK.Modding;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Lets other karts run over the kart that carries it, for example while it is shrunk. Put it on the Attached Vfx
    /// Prefab of a status effect, so that it lasts as long as the effect.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Crush On Kart Contact")]
    public partial class CrushOnKartContact : MonoBehaviour
    {
        [Tooltip("Status effect given to the kart that is run over.")]
        [SerializeField] StatusEffectDefinition crushEffect;
        [Tooltip("Smallest difference in speed between the two karts that counts as a run-over, in m/s at normal kart speed.")]
        [SerializeField] float minRelativeSpeed = 0.5f;
        [Tooltip("Largest distance in metres between the two karts' centres that the server accepts as a run-over. Only used online.")]
        [SerializeField, Min(0.1f)] float contactRadius = 2.5f;
        internal StatusEffectDefinition Reaction => crushEffect;
        internal float MinRelativeSpeed => minRelativeSpeed;
        internal float ContactRadius => contactRadius;

        [AutoStaticsCleanup] static readonly List<CrushOnKartContact> crushable = new();

        Kart kart;

        /// <summary>True when other karts can run over this one. Computer drivers don't steer around it then.</summary>
        public static bool IsCrushable(Kart k) => Find(k) != null;

        static CrushOnKartContact Find(Kart k)
        {
            for (var i = 0; i < crushable.Count; i++)
                if (crushable[i].kart == k) return crushable[i];
            return null;
        }

        void Report(Kart attacker)
        {
            foreach (var effect in kart.Effects.Active)
                if (effect.Vfx != null && transform.IsChildOf(effect.Vfx.transform))
                {
                    Online.OnlineRace.Current.ReportContact(attacker, kart, effect.Usage);
                    return;
                }
        }

        bool FastEnough(Kart other)
        {
            var threshold = minRelativeSpeed * kart.Physics.SpeedScale;
            return threshold <= 0f || (OnlineItems.VelocityOf(other) - OnlineItems.VelocityOf(kart)).sqrMagnitude >= threshold * threshold;
        }

        void OnEnable()
        {
            kart = GetComponentInParent<Kart>();
            if (kart == null) return;
            kart.Collided += OnCollided;
            if (OnlineItems.Active) kart.Effects.Ended += OnEffectEnded;
            crushable.Add(this);
        }

        void OnDisable()
        {
            crushable.Remove(this);
            if (kart == null) return;
            kart.Collided -= OnCollided;
            if (kart.Effects != null) kart.Effects.Ended -= OnEffectEnded;
        }

        void OnEffectEnded(StatusEffectDefinition effect)
        {
            if (GetComponentInParent<Effects.FadeOut>() != null) enabled = false;
        }

        void OnCollided(Kart self, Collision c)
        {
            if (self.IsRemote || crushEffect == null || self.Effects.Has(crushEffect)) return;
            var other = Kart.FromCollider(c.collider);
            if (other == null || other == self || other.Eliminated) return;
            if (OnlineItems.Active && (other.Effects.PloughActive || other.Effects.Ghost || other.Effects.RunOverActive)) return;
            if (c.relativeVelocity.magnitude < minRelativeSpeed * self.Physics.SpeedScale) return;
            if (OnlineItems.Active) Report(other);
            else KartReactions.Apply(self, crushEffect, other);
        }

        void FixedUpdate()
        {
            if (!OnlineItems.Active || kart == null || kart.Effects.Refuses(crushEffect) || kart.Effects.Has(crushEffect)) return;
            var body = kart.Physics.Body;
            if (kart.IsRemote && !body.detectCollisions) return;
            var all = Kart.All;
            for (var i = 0; i < all.Count; i++)
            {
                var other = all[i];
                if (other == kart || other.Eliminated || other.Effects.Ghost || other.Effects.PloughActive ||
                    other.Effects.RunOverActive || !other.Physics.Body.detectCollisions || kart.IsRemote && other.IsRemote) continue;
                if (Touches(other)) Report(other);
            }
        }

        bool Touches(Kart other)
        {
            if (!FastEnough(other)) return false;
            var body = kart.Physics.Body;
            var position = kart.IsRemote ? kart.Physics.RemoteContactPosition(other.Physics.Body.position) : body.position;
            var at = other.IsRemote ? other.Physics.RemoteContactPosition(position) : other.Physics.Body.position;
            return Physics.ComputePenetration(kart.Physics.Chassis, position, body.rotation,
                other.Physics.Chassis, at, other.Physics.Body.rotation, out _, out _);
        }
    }
}
