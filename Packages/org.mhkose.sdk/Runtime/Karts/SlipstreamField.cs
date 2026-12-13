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
        bool running, showing;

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

        void LateUpdate()
        {
            if (!running && !showing) return;
            showing = running;
            var cam = race.RaceCamera;
            if (cam == null) return;
            var eye = cam.transform.position;
            var reach = GraphicsQuality.Tier == GraphicsPreset.Low ? LowWindDistance : WindDistance;
            var field = race.Karts;
            for (var i = 0; i < field.Count; i++)
            {
                var kart = field[i];
                if (kart == null) continue;
                var seen = running && kart.Slipstream.Visible && !kart.Effects.Hidden && kart.LeaveFade > 0f
                           && (race.ChaseCamera == null || !race.ChaseCamera.HidesKart(kart))
                           && (kart.transform.position - eye).sqrMagnitude <= reach * reach;
                kart.Slipstream.ShowWind(kart, seen);
            }
        }
    }
}
