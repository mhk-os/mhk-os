using MHK.Cameras;
using MHK.Core;
using MHK.Modding;
using MHK.Race;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Samples the field after remote poses arrive (-80), before the drivers and their physics (0).</summary>
    [DefaultExecutionOrder(-50)]
    internal sealed class SlipstreamField : MonoBehaviour
    {
        const float WindDistance = 45f, LowWindDistance = 20f;
        RaceManager race;
        StatusEffectDefinition boost;
        bool running;
        SlipstreamWind wind;

        internal static void Attach(RaceManager race)
        {
            if (race == null || race.Session == null || race.Session.mode == GameMode.TimeTrial || race.IsAttract
                || race.TryGetComponent<SlipstreamField>(out _)) return;
            var field = race.gameObject.AddComponent<SlipstreamField>();
            field.race = race;
            field.boost = GameRoot.Instance.Content.Get<StatusEffectDefinition>(KartSlipstream.EffectId);
        }

        void FixedUpdate()
        {
            var active = race.Phase == RacePhase.Racing && race.ClockRunning && (!race.Paused || race.IsOnline)
                         && race.Session.slipstream && race.Session.mode != GameMode.TimeTrial;
            if (!active && !running) return;
            running = active;
            var field = race.Karts;
            var mask = race.TrackRuntime.ObstacleMask;
            var charge = KartSlipstream.ChargeTicks(Time.fixedDeltaTime);
            var cooldown = KartSlipstream.CooldownTicks(Time.fixedDeltaTime);
            for (var i = 0; i < field.Count; i++)
                if (field[i] != null) field[i].Slipstream.Sample(field[i], active, boost);
            for (var i = 0; i < field.Count; i++)
                if (field[i] != null) field[i].Slipstream.Advance(field[i], field, mask, boost, charge, cooldown);
        }

        // Also after the race, so a wind that was blowing at the finish dies down.
        void LateUpdate()
        {
            var field = race.Karts;
            var dt = Time.deltaTime;
            for (var i = 0; i < field.Count; i++)
                if (field[i] != null) field[i].Slipstream.UpdateWind(dt);
        }

        // Each chase view submits its own geometry after positioning the camera, including in split screen.
        internal void DrawWind(Camera cam, ChaseCamera view)
        {
            if (!running) return;
            var eye = cam.transform.position;
            var forward = cam.transform.forward;
            var reach = GraphicsQuality.Tier == GraphicsPreset.Low ? LowWindDistance : WindDistance;
            var field = race.Karts;
            for (var i = 0; i < field.Count; i++)
            {
                var kart = field[i];
                if (kart == null || kart.Slipstream.WindStrength <= 0f || kart.Effects.Hidden || kart.LeaveFade <= 0f) continue;
                var strength = kart.Slipstream.WindStrength * kart.LeaveFade;
                var boosting = kart.Slipstream.Tunnel;
                var target = ReferenceEquals(view.Target, kart);
                if (target && view.CurrentMode == ChaseCamera.Mode.Chase && !kart.CurrentInput.lookBack)
                {
                    wind ??= new SlipstreamWind();
                    wind.ShowChase(cam, kart.transform, view.HidesKart(kart), boosting, strength);
                    continue;
                }

                var delta = kart.transform.position - eye;
                if (delta.sqrMagnitude > reach * reach || view.HidesKart(kart)) continue;
                // A follower can pass right through the leader's chase camera. Don't give that view its tunnel.
                if (!target)
                {
                    strength *= Mathf.InverseLerp(2.2f, 3.8f, Vector3.Dot(delta, forward));
                    if (strength <= 0f) continue;
                }
                wind ??= new SlipstreamWind();
                wind.ShowWorld(cam, kart.transform, boosting, strength);
            }
        }

        void OnDestroy() => wind?.Dispose();
    }
}
