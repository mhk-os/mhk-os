using MHK.Karts;
using MHK.Modding;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// Opens a hole in the ground that swallows the first kart to drive into it, then closes. Add a
    /// <see cref="PlacementPowerup"/> to drop or throw it.
    /// </summary>
    [AddComponentMenu("MHK/Powerups/Black Hole Trap")]
    public class BlackHoleTrap : PowerupBehaviour, IPlantedHazard
    {
        const float MinShrinkTime = 0.01f;

        [Tooltip("Status effect given to the kart that falls in.")]
        [SerializeField] StatusEffectDefinition effect;
        [Tooltip("Model shown while the item flies. It is hidden when the hole opens.")]
        [SerializeField] GameObject flightModel;
        [Tooltip("Ground Decal that draws the hole.")]
        [SerializeField] GroundDecal hole;
        [Tooltip("Radius in metres of the open hole.")]
        [SerializeField] float openRadius = 2.5f;
        [Tooltip("Speed in m/s at which the hole's radius grows while it opens.")]
        [SerializeField] float openSpeed = 10f;
        [Tooltip("Distance in metres from the middle of the hole at which a kart falls in.")]
        [SerializeField] float triggerRadius = 1.6f;
        [Tooltip("Largest height in metres above or below the hole at which a kart falls in.")]
        [SerializeField] float triggerHeight = 2f;
        [Tooltip("Seconds from catching a kart until the hole is gone.")]
        [SerializeField] float closeTime = 2f;
        [Tooltip("Seconds the hole takes to shrink to nothing, at the end of the Close Time.")]
        [SerializeField] float shrinkTime = 0.25f;
        [Tooltip("How fast the Flight Model spins, in degrees per second around each axis.")]
        [SerializeField] Vector3 flightSpin;

        [Header("Sounds")]
        [Tooltip("Played when the hole opens.")]
        [SerializeField] AudioClip openSound;
        [Tooltip("Loop played while the open hole waits for a kart.")]
        [SerializeField] Audio.LoopSound idleLoop = new();
        [Tooltip("Played when the hole starts to shrink.")]
        [SerializeField] AudioClip closeSound;

        float radius, closing = -1f;
        bool open, closeSoundPlayed;
        Effects.EffectLoopSound loop;

        public Vector3 Position => transform.position;
        public float DangerRadius => open && closing < 0f ? triggerRadius : 0f;
        public bool LooksLikeItemBox => false;

        protected override void OnLaunch()
        {
            if (flightModel != null) flightModel.SetActive(true);
            if (hole != null) hole.Radius = 0f;
        }

        void OnEnable() => PlantedHazards.Register(this);
        void OnDisable() => PlantedHazards.Unregister(this);

        void Update()
        {
            if (!open && InFlight && flightModel != null) flightModel.transform.Rotate(flightSpin * Time.deltaTime, Space.Self);
        }

        protected override void Step(float dt)
        {
            if (!open)
            {
                if (InFlight) return;
                Open();
            }
            if (closing >= 0f)
            {
                TickClosing(dt);
                return;
            }
            radius = Mathf.MoveTowards(radius, openRadius, openSpeed * dt);
            SetRadius(radius);
            TrySwallowNearby();
        }

        protected internal override float NetHitReach => triggerRadius;

        protected internal override void OnNetHit(Kart victim)
        {
            if (!open || closing >= 0f) return;
            closing = 0f;
            Effects.EffectLoopSound.Stop(ref loop);
        }

        void TickClosing(float dt)
        {
            closing += dt;
            var left = closeTime - closing;
            if (left <= shrinkTime)
            {
                if (!closeSoundPlayed)
                {
                    closeSoundPlayed = true;
                    PlaySfx(closeSound, transform.position);
                }
                SetRadius(radius * Mathf.Clamp01(left / Mathf.Max(MinShrinkTime, shrinkTime)));
            }
            if (left <= 0f) Remove();
        }

        void TrySwallowNearby()
        {
            var p = transform.position;
            var up = transform.up;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (OwnerImmune(k) || !IsTangible(k)) continue;
                var d = k.transform.position - p;
                var h = Vector3.Dot(d, up);
                if (Mathf.Abs(h) > triggerHeight) continue;
                if ((d - up * h).sqrMagnitude > triggerRadius * triggerRadius) continue;
                Swallow(k);
                return;
            }
        }

        void Open()
        {
            open = true;
            if (flightModel != null) flightModel.SetActive(false);
            PlaySfx(openSound, transform.position);
            loop = Effects.EffectLoopSound.Play(gameObject, idleLoop);
        }

        void SetRadius(float r)
        {
            if (hole != null) hole.Radius = r;
        }

        void Swallow(Kart k)
        {
            HitKart(k, effect);
            closing = 0f;
            Effects.EffectLoopSound.Stop(ref loop);
        }
    }
}
