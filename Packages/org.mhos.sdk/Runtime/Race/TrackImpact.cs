using MHK.Audio;
using MHK.Core;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// Drops a projectile on a random spot beside the racing line again and again and lets it burst into fire. Use it with
    /// one Track Hazard for both the projectile and the fire.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    [AddComponentMenu("MHK/Track/Track Impact")]
    public sealed class TrackImpact : MonoBehaviour
    {
        [Tooltip("Track event that starts the impacts. Required.")]
        public TrackEvent startEvent;
        [Tooltip("Racing line along which the projectiles land.")]
        public TrackPath path;
        [Tooltip("Stretch of the path where projectiles land, in metres from its first node. Leave out places such as landings after a jump.")]
        public float fromDistance, toDistance;
        [Tooltip("Seconds per cycle. There is one impact in each.")]
        [Min(3f)] public float period = 6.4f;
        [Tooltip("Radius in metres within which the falling projectile hits karts.")]
        [Min(.1f)] public float projectileRadius = 1.55f;
        [Tooltip("Radius in metres that the fire grows to.")]
        [Min(.1f)] public float blastRadius = 6.4f;
        [Tooltip("Collider of the Track Hazard. Its object is moved to the impact and must hold the projectile, the fire and the fragments.")]
        public SphereCollider hit;
        [Tooltip("Visible objects of the falling projectile and of the fire. The fire's mesh must have a radius of 1 metre.")]
        public Transform projectile, fire;
        [Tooltip("Pieces that fly up from the impact.")]
        public Transform[] fragments;
        [Tooltip("Sound of the impact. Can be empty.")]
        public AudioClip impactSound;
        [Tooltip("How far the sound carries.")]
        public SoundRange range = new() { fullVolumeDistance = 9f, fadeDistance = 76f };

        const float FallTime = 1.15f;
        const float BurnTime = .8f;
        uint seed;
        int cycle = -1;
        float impactTime;
        Vector3 landing, approach;
        Quaternion slope, flight;
        bool burning;

        void Awake()
        {
            var race = RaceManager.Current;
            uint salt = 0;
            if (race != null && race.Online != null) salt = unchecked((uint)race.Online.RaceId);
            else if (race != null && race.Session.mode != GameMode.TimeTrial && !race.Session.IsReplay)
                salt = unchecked((uint)System.Environment.TickCount);
            seed = RaceClock.Seed(this, salt);
        }

        void PickLanding(int index)
        {
            cycle = index;
            var sample = index * 6;
            impactTime = Mathf.Lerp(FallTime, period - BurnTime, RaceClock.Value01(seed, sample));
            var d = Mathf.Lerp(fromDistance, toDistance, RaceClock.Value01(seed, sample + 1));
            var forward = path.GetTangent(d);
            var right = TrackPath.RightOf(forward);
            var side = RaceClock.Value01(seed, sample + 2) < .5f ? -1f : 1f;
            var offset = Mathf.Lerp(.27f, .52f, RaceClock.Value01(seed, sample + 3));
            landing = path.GetPoint(d) + right * (side * path.GetWidth(d) * offset) + Vector3.up * .15f;
            slope = Quaternion.LookRotation(forward, Vector3.up);
            var yaw = RaceClock.Value01(seed, sample + 4) * 360f;
            var slant = Mathf.Lerp(.55f, 1.1f, RaceClock.Value01(seed, sample + 5));
            approach = (Vector3.up + Quaternion.AngleAxis(yaw, Vector3.up) * Vector3.forward * slant) * 48f;
            flight = Quaternion.FromToRotation(Vector3.up, approach);
        }

        void FixedUpdate()
        {
            var race = RaceManager.Current;
            if (race != null && !race.Session.IsReplay) Sample(RaceClock.Seconds);
        }

        void Update()
        {
            var race = RaceManager.Current;
            if (race != null && race.Session.IsReplay) Sample(RaceClock.RenderSeconds);
        }

        void Sample(double seconds)
        {
            if (!startEvent.Started) return;
            var elapsed = seconds - startEvent.StartSeconds;
            if (elapsed < 0) return;
            var index = (int)(elapsed / period);
            if (cycle != index) PickLanding(index);
            var t = (float)(elapsed - index * (double)period) - impactTime;
            var actor = hit.gameObject;
            if (t < -FallTime || t >= BurnTime)
            {
                if (actor.activeSelf) actor.SetActive(false);
                return;
            }

            var blast = t >= 0f;
            if (!actor.activeSelf || blast != burning)
            {
                burning = blast;
                projectile.gameObject.SetActive(!blast);
                fire.gameObject.SetActive(blast);
                foreach (var piece in fragments) piece.gameObject.SetActive(blast);
                if (blast && t < RaceClock.Step && impactSound != null)
                    AudioManager.PlaySfx(impactSound, landing, .86f, 1f, range);
            }
            if (!blast)
            {
                actor.transform.position = landing + Vector3.up * projectileRadius - approach * t;
                projectile.rotation = flight * Quaternion.AngleAxis(300f * t, Vector3.up);
                hit.radius = projectileRadius;
            }
            else
            {
                actor.transform.position = landing;
                var u = t / BurnTime;
                var radius = Mathf.Lerp(projectileRadius, blastRadius, Mathf.SmoothStep(0f, 1f, u * 2f));
                hit.radius = radius;
                fire.rotation = slope;
                fire.localScale = new Vector3(radius, radius * Mathf.Clamp01((1f - u) * 4f), radius);
                for (var i = 0; i < fragments.Length; i++)
                {
                    var piece = fragments[i];
                    var angle = (i % 2 == 0 ? 1f : -1f) * u * 90f;
                    piece.localPosition = Vector3.up * (u * (1f - u) * (14f + i * 5f));
                    piece.localRotation = Quaternion.AngleAxis(angle, Vector3.up);
                    piece.localScale = Vector3.one * (u * Mathf.Clamp01((1f - u) * 6f));
                }
            }
            if (!actor.activeSelf) actor.SetActive(true);
        }
    }
}
