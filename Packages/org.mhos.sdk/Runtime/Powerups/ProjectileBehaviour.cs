using MHK.Modding;
using UnityEngine;
using UnityEngine.Serialization;

namespace MHK.Powerups
{
    /// <summary>Settings shared by all shots that fly under their own power.</summary>
    public abstract class ProjectileBehaviour : PowerupBehaviour
    {
        [Header("Flight")]
        [Tooltip("Flight speed in m/s.")]
        public float speed = 40f;
        [Tooltip("Seconds until the shot ends on its own.")]
        public float lifetime = 10f;
        [Tooltip("Speed in m/s that the shot loses every second. 0 keeps the speed constant.")]
        public float deceleration;
        [Tooltip("Distance in metres from the kart at which the shot starts, in the direction it flies.")]
        [SerializeField] protected float spawnDistance = 1.8f;
        [Tooltip("Layers that count as track and scenery for the shot.")]
        [SerializeField] protected LayerMask worldMask = ~0;

        [Header("Hits")]
        [Tooltip("Status effect given to a kart that is hit.")]
        [SerializeField] protected StatusEffectDefinition hitEffect;
        internal StatusEffectDefinition HitEffect => hitEffect;
        [Tooltip("Distance in metres from the flight path at which a kart is hit.")]
        public float hitRadius = 1.1f;

        [Header("Props")]
        [Tooltip("Loose props within this distance in metres of the explosion are thrown away from it. 0 leaves props alone.")]
        [SerializeField] protected float propBlastRadius;
        [Tooltip("Speed in m/s of props thrown from close to the explosion. It drops to half at the edge of Prop Blast Radius.")]
        [SerializeField] protected float propBlastSpeed = 12f;

        [Header("Sounds")]
        [Tooltip("Played where the shot starts. In a burst, every shot plays it.")]
        [SerializeField] protected AudioClip launchSound;
        [Tooltip("Loop that follows the shot while it flies.")]
        [SerializeField] protected Audio.LoopSound flightLoop = new();
        [Tooltip("Played at each kart the shot hits.")]
        [FormerlySerializedAs("impactSound"), SerializeField] protected AudioClip hitSound;
        [Tooltip("Played where the shot ends on a wall or steep ground.")]
        [SerializeField] protected AudioClip terrainSound;
        [Tooltip("Played where the shot ends because its lifetime ran out.")]
        [SerializeField] protected AudioClip expireSound;

        /// <summary>Seconds flown so far. Only advances in <see cref="TickLifetime"/>.</summary>
        protected float Age { get; private set; }

        protected void PlayLaunch()
        {
            PlaySfx(launchSound, transform.position);
            Effects.EffectLoopSound.Play(gameObject, flightLoop);
        }

        protected void Decelerate(float dt)
        {
            if (deceleration > 0f) speed = Mathf.Max(0f, speed - deceleration * dt);
        }

        protected void BlastProps(Vector3 at) => Race.PropKnock.Blast(gameObject.scene.GetPhysicsScene(), at, propBlastRadius, propBlastSpeed);

        /// <summary>Advances <see cref="Age"/>. Removes the shot and returns true once its lifetime is over.</summary>
        protected bool TickLifetime(float dt, GameObject expireVfx)
        {
            Age += dt;
            if (Age <= lifetime) return false;
            Despawn(expireVfx, transform.position, expireSound);
            return true;
        }
    }
}
