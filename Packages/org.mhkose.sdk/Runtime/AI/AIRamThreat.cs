using MHK.Core;
using MHK.Karts;
using MHK.Powerups;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Spots opponents about to ram a computer driver. Protected karts ignore them.</summary>
    internal sealed class AIRamThreat
    {
        const float LookSeconds = 2f, Margin = 0.5f;
        const float MinDodgeSpeed = 6f;

        readonly DifficultySettings difficulty;
        readonly int rollSeed;
        Vector3 rammerVelocity;

        public AIRamThreat(DifficultySettings difficulty, int rollSeed)
        {
            this.difficulty = difficulty;
            this.rollSeed = rollSeed;
        }

        /// <summary>The opponent that would hit first, or null.</summary>
        public Kart Rammer { get; private set; }
        /// <summary>Metres to keep from the rammer's centre.</summary>
        public float Danger { get; private set; }
        /// <summary>Metres to the right of the kart where the rammer would meet it, negative for the left.</summary>
        public float Side { get; private set; }

        public void Tick(Kart kart, float halfWidth)
        {
            Rammer = null;
            if (difficulty.aiAvoidRamChance <= 0f || kart.Effects.IsProtected) return;
            var p = kart.transform.position;
            var v = kart.Physics.Body.linearVelocity;
            var soonest = LookSeconds;
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var o = karts[i];
                if (!AIKartQueries.IsOpponent(kart, o)) continue;
                var ram = RamOf(o, out var reach);
                var q = o.transform.position;
                if (ram == null || Mathf.Abs(q.y - p.y) > AILanes.SameLevelHeight) continue;
                var danger = reach + halfWidth + Margin;
                var w = OnlineItems.VelocityOf(o);
                var t = ContactTime(p, v, q, w, danger, soonest);
                if (t > soonest || AIRolls.Once(rollSeed ^ AIRolls.RamSalt, ram) >= difficulty.aiAvoidRamChance) continue;
                soonest = t;
                Rammer = o;
                Danger = danger;
                rammerVelocity = w;
                Side = Vector3.Dot(Flat(q - p + (w - v) * t), Flat(kart.transform.right).normalized);
            }
        }

        /// <summary>Cuts <paramref name="reach"/> short where the kart would meet the rammer. Distances are in metres.</summary>
        public float Along(Vector3 from, Vector3 dir, float speed, float reach)
        {
            if (Rammer == null) return reach;
            speed = Mathf.Max(speed, MinDodgeSpeed);
            var t = ContactTime(from, dir * speed, Rammer.transform.position, rammerVelocity, Danger, LookSeconds);
            return float.IsPositiveInfinity(t) ? reach : Mathf.Min(reach, speed * t);
        }

        static KartEffects.ActiveEffect RamOf(Kart o, out float reach)
        {
            reach = 0f;
            KartEffects.ActiveEffect ram = null;
            var active = o.Effects.Active;
            for (var i = 0; i < active.Count; i++)
            {
                var def = active[i].Definition;
                if (def.auraEffect == null || !def.auraEffect.hostile || def.auraRadius <= reach) continue;
                ram = active[i];
                reach = def.auraRadius;
            }
            return ram;
        }

        static float ContactTime(Vector3 p, Vector3 v, Vector3 q, Vector3 w, float danger, float horizon)
        {
            var d = Flat(q - p);
            var dv = Flat(w - v);
            var b = Vector3.Dot(d, dv);
            var c = d.sqrMagnitude - danger * danger;
            if (c <= 0f) return b < 0f ? 0f : float.PositiveInfinity;
            var a = dv.sqrMagnitude;
            if (b >= 0f || a < 1e-4f) return float.PositiveInfinity;
            var disc = b * b - a * c;
            if (disc < 0f) return float.PositiveInfinity;
            var t = (-b - Mathf.Sqrt(disc)) / a;
            return t <= horizon ? t : float.PositiveInfinity;
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
