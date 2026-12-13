using MHK.Audio;
using MHK.Core;
using UnityEngine;

namespace MHK.Race
{
    /// <summary>
    /// A falling hazard that picks a fresh landing point along a stretch of road each cycle.
    /// The projectile and the expanding fire share a single TrackHazard trigger. The ring mesh
    /// must have unit radius. The path distances exclude protected stretches such as landings.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class TrackImpact : MonoBehaviour
    {
        public TrackEvent startEvent;
        public TrackPath path;
        public float fromDistance, toDistance;
        [Min(3f)] public float period = 6.4f;
        [Min(.1f)] public float projectileRadius = 1.55f;
        [Min(.1f)] public float blastRadius = 6.4f;
        public SphereCollider hit;
        public Transform projectile, fire;
        public Transform[] fragments;
        public AudioClip impactSound;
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
            // Online peers share a race ID. Time trials and their ghosts repeat the same pattern.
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
            // A paused replay can seek without stepping physics.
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
