using MHK.Modding;

namespace MHK.Karts
{
    /// <summary>Applies hits to karts, whatever caused them.</summary>
    public static class KartReactions
    {
        /// <summary>Blown up and put back on the track.</summary>
        public const string Blast = "core.reaction.blast";
        /// <summary>Squashed flat and held. Other karts can drive over it.</summary>
        public const string Flatten = "core.reaction.flatten";
        /// <summary>Spins without control until it stops.</summary>
        public const string SpinOut = "core.reaction.spinout";
        /// <summary>Almost stopped without control.</summary>
        public const string Stun = "core.reaction.stun";
        /// <summary>Held in place.</summary>
        public const string Freeze = "core.reaction.freeze";
        /// <summary>Rolls on without control.</summary>
        public const string Slide = "core.reaction.slide";
        /// <summary>Slides around with little grip.</summary>
        public const string Slip = "core.reaction.slip";
        /// <summary>Falls into a hole and is put back on the track.</summary>
        public const string Fall = "core.reaction.fall";
        /// <summary>Disappears and is put back on the track.</summary>
        public const string Vanish = "core.reaction.vanish";

        /// <summary>
        /// Returns false when the hit did not land. The source is null for hazards. A powerup use costs health only
        /// once, however often it hits.
        /// </summary>
        public static bool Apply(Kart victim, StatusEffectDefinition reaction, Kart source = null, float durationOverride = -1f, int usage = 0)
        {
            if (victim == null || reaction == null || (victim.IsGhost && source != null && source != victim)) return false;
            if (!victim.IsRemote && Powerups.OnlineItems.Active && Online.OnlineRace.Current.IsShrinkSource(reaction))
                return Powerups.OnlineItems.ReportShrink(victim, reaction, source, usage);
            if (!victim.Effects.Apply(reaction, source, durationOverride, usage)) return false;
            if (reaction.hostile && !victim.IsRemote) Race.RaceManager.KartHit(victim, source, usage);
            return true;
        }

        /// <summary>
        /// Applies the reaction of a track hazard. It costs health like a hit by an item, but no kart gets credit for
        /// it.
        /// </summary>
        public static bool ApplyHazard(Kart victim, StatusEffectDefinition reaction)
        {
            if (victim == null || reaction == null) return false;
            var running = victim.Effects.Has(reaction);
            if (!Apply(victim, reaction)) return false;
            if (running || !reaction.hostile || victim.IsRemote || Powerups.OnlineItems.IsMirror(victim)) return true;
            victim.Effects.LastAttacker = null;
            victim.TakeDamage(reaction.damage >= 0 ? reaction.damage : Core.GameRoot.Instance.Config.defaultHitDamage, null);
            return true;
        }
    }
}
