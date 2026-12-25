using MHK.Karts;
using MHK.Modding;
using UnityEngine;
using UnityEngine.Serialization;

namespace MHK.Powerups
{
    /// <summary>
    /// Swings a hammer at the nearest opponent and hits karts close to its head. The hammer model needs a
    /// <see cref="HeldItemAnimation"/>.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Hammer Swing Powerup")]
    public class HammerSwingPowerup : PowerupBehaviour
    {
        const float ReturnYawTolerance = 1f;
        const float ReturnReachTolerance = 0.02f;
        const float MaxOvertime = 1f;
        const float MinAimSqr = 0.01f;

        [Header("Model")]
        [Tooltip("The hammer model, a child with a Held Item Animation.")]
        [SerializeField, FormerlySerializedAs("addOn")] HeldItemAnimation model;
        [Tooltip("Time in seconds in the animation at which the head hits the ground.")]
        [SerializeField] float strikeTime = 0.38f;
        [Tooltip("Speed of the whole swing. 2 is twice as fast as the animation.")]
        [SerializeField, Min(0.01f)] float playbackSpeed = 1f;
        [Tooltip("Position of the head at the strike in metres, relative to the model.")]
        [SerializeField] Vector3 strikePoint = new(0f, 0.3f, 1.2f);
        [Tooltip("How far in metres the hammer may pull back to hit a kart that is very close, as a negative number.")]
        [SerializeField] float minReachAdjust = -0.6f;
        [Tooltip("How fast the hammer turns towards its target, in degrees per second.")]
        [SerializeField] float aimTurnRate = 1080f;
        [Tooltip("Speed in m/s at which the hammer reaches out or pulls back.")]
        [SerializeField] float reachSpeed = 12f;
        [Tooltip("Seconds the head stays on the ground after the strike.")]
        [SerializeField] float restAfterStrike = 0.12f;

        [Header("Hit")]
        [Tooltip("Horizontal distance in metres within which the nearest kart becomes the target.")]
        public float radius = 3.2f;
        [Tooltip("Largest height difference in metres to a kart that can be hit.")]
        [SerializeField] float maxHeightDifference = 2.5f;
        [Tooltip("Distance in metres from the head within which other karts are hit too.")]
        [SerializeField] float splashRadius = 1f;
        [Tooltip("Status effect given to every kart that is hit.")]
        [SerializeField] StatusEffectDefinition effect;
        [Tooltip("Played at the strike when a kart was hit.")]
        [SerializeField] AudioClip hitSound;
        [Tooltip("Played at the strike when no kart was hit or every kart refused the effect.")]
        [SerializeField] AudioClip missSound;
        [Tooltip("Seconds until the next charge is ready after a swing that hit nobody. After a hit, the item's Use Cooldown counts.")]
        [SerializeField, Min(0f)] float missCooldown = 0.5f;
        internal float MissCooldown => missCooldown;
        [Tooltip("Effect prefab spawned where the head hits the ground.")]
        [SerializeField] GameObject impactVfx;

        Kart target;
        Vector3 basePosition;
        float yaw, reach, t;
        bool struck;

        protected override void OnLaunch()
        {
            transform.SetParent(KartMounts.Frame(Owner), false);
            transform.SetLocalPositionAndRotation(KartMounts.Point(Owner, HeldMountOr(HeldMount.Front)), Quaternion.identity);
            if (model != null)
            {
                basePosition = model.transform.localPosition;
                model.Sample(0f);
            }
            if (Owner.Inventory != null) Owner.Inventory.HideHeldVisual(model != null ? model.Length / playbackSpeed : 0f);
            target = Context.targetGiven ? Context.target : FindTarget();
            ChosenTarget = target;
        }

        Kart FindTarget()
        {
            Kart best = null;
            var bestDist = radius * radius;
            var origin = Owner.transform.position;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (k == null || k == Owner || k.Eliminated) continue;
                var d = k.transform.position - origin;
                if (Mathf.Abs(d.y) > maxHeightDifference) continue;
                d.y = 0f;
                if (d.sqrMagnitude > bestDist) continue;
                bestDist = d.sqrMagnitude;
                best = k;
            }
            return best;
        }

        protected override void Step(float dt)
        {
            if (Owner == null || model == null)
            {
                Vanish();
                return;
            }
            dt *= playbackSpeed;
            t += dt;
            DesiredAim(out var desiredYaw, out var desiredReach);
            ApplyAim(desiredYaw, desiredReach, dt);
            if (!struck && t >= strikeTime)
            {
                model.Sample(t);
                Strike();
            }
            if (Returned || t > model.Length + MaxOvertime) Vanish();
        }

        void Update()
        {
            if (model != null) model.Sample(t + PoseInterpolation.StepShare * Time.fixedDeltaTime * playbackSpeed);
        }

        bool Returned => t >= model.Length && Mathf.Abs(yaw) < ReturnYawTolerance && Mathf.Abs(reach) < ReturnReachTolerance;

        void DesiredAim(out float desiredYaw, out float desiredReach)
        {
            desiredYaw = 0f;
            desiredReach = 0f;
            if (struck && t < strikeTime + restAfterStrike)
            {
                desiredYaw = yaw;
                desiredReach = reach;
                return;
            }
            if (struck || target == null || !target.isActiveAndEnabled) return;
            var pivot = transform.TransformPoint(basePosition);
            var local = transform.InverseTransformVector(target.transform.position - pivot);
            local.y = 0f;
            if (local.sqrMagnitude <= MinAimSqr) return;
            desiredYaw = Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg;
            var unadjusted = new Vector2(strikePoint.x, strikePoint.z).magnitude * model.transform.localScale.z;
            desiredReach = Mathf.Clamp(local.magnitude - unadjusted, minReachAdjust, Mathf.Max(0f, radius - unadjusted));
        }

        void ApplyAim(float desiredYaw, float desiredReach, float dt)
        {
            yaw = Mathf.MoveTowardsAngle(yaw, desiredYaw, aimTurnRate * dt);
            reach = Mathf.MoveTowards(reach, desiredReach, reachSpeed * dt);
            var rot = Quaternion.Euler(0f, yaw, 0f);
            model.transform.SetLocalPositionAndRotation(basePosition + rot * new Vector3(0f, 0f, reach), rot);
        }

        void Strike()
        {
            struck = true;
            var head = model.transform.TransformPoint(strikePoint);
            var origin = Owner.transform.position;
            var hitAny = false;
            for (var i = Kart.All.Count - 1; i >= 0; i--)
            {
                var k = Kart.All[i];
                if (k == null || k == Owner || k.Eliminated) continue;
                var fromOwner = k.transform.position - origin;
                var fromHead = k.transform.position - head;
                fromOwner.y = 0f;
                fromHead.y = 0f;
                var isTarget = k == target && fromOwner.sqrMagnitude <= radius * radius;
                if (!isTarget && fromHead.sqrMagnitude > splashRadius * splashRadius) continue;
                if (Mathf.Abs(k.transform.position.y - head.y) > maxHeightDifference) continue;
                if (HitKart(k, effect)) hitAny = true;
            }
            PowerupFx.Spawn(impactVfx, head, hitAny ? hitSound : missSound, soundVolume);
            if (!hitAny && Owner.Inventory != null) Owner.Inventory.ShortenCooldown(missCooldown);
        }
    }
}
