using MHK.Modding;

namespace MHK.Karts
{
    /// <summary>
    /// The one path for hitting a kart. Powerups, track hazards and props apply their reaction (a
    /// <see cref="StatusEffectDefinition"/>, usually based on a shared core.reaction.* definition) through it. A
    /// reaction's driver animation and the kart's motion belong together. Knock-outs (blast, flatten, fall) stop the
    /// kart dead, and every effect that plays a knock-out animation does so (<see cref="StatusEffectDefinition.HoldsKart"/>).
    /// The other reactions let the kart move on with the driver shaken.
    /// </summary>
    public static class KartReactions
    {
        /// <summary>Stopped by an explosion, burnt look, respawn (rocket, missile, the pumpkin fire ring without the respawn).</summary>
        public const string Blast = "core.reaction.blast";
        /// <summary>Squashed flat and held, other karts drive over it, put back on the track (hammer, 16-t, stompers).</summary>
        public const string Flatten = "core.reaction.flatten";
        /// <summary>Spins out with locked controls while it coasts to a stop (rammed, panzer, water bomb, banana).</summary>
        public const string SpinOut = "core.reaction.spinout";
        /// <summary>Electric shock: almost stopped, no control (electroshock, shocker).</summary>
        public const string Stun = "core.reaction.stun";
        /// <summary>Held in place (frozen, magnet).</summary>
        public const string Freeze = "core.reaction.freeze";
        /// <summary>Stuck and coasting with locked controls (chewing gum, x-field).</summary>
        public const string Slide = "core.reaction.slide";
        /// <summary>Low grip, the kart slides around (soap, oil slick).</summary>
        public const string Slip = "core.reaction.slip";
        /// <summary>Falls into a hole and respawns (black hole).</summary>
        public const string Fall = "core.reaction.fall";
        /// <summary>Vanishes (not drawn, intangible) and respawns (MHK Extra firework rocket).</summary>
        public const string Vanish = "core.reaction.vanish";

        /// <summary>
        /// Applies <paramref name="reaction"/> to <paramref name="victim"/> on behalf of <paramref name="source"/> (null for
        /// hazards). False when nothing landed: no victim or reaction, shield, ghost, respawn protection, already flattened.
        /// <paramref name="usage"/> is the powerup use the hit belongs to (<see cref="Powerups.PowerupContext.usage"/>, 0 =
        /// none). A victim loses health once per use, while every hit still applies the reaction. A ghost kart
        /// (<see cref="Kart.IsGhost"/>) takes no reaction from another kart.
        /// </summary>
        public static bool Apply(Kart victim, StatusEffectDefinition reaction, Kart source = null, float durationOverride = -1f, int usage = 0)
        {
            if (victim == null || reaction == null || (victim.IsGhost && source != null && source != victim)) return false;
            if (!victim.IsRemote && Powerups.OnlineItems.Active && Online.OnlineRace.Current.IsShrinkSource(reaction))
                return Powerups.OnlineItems.ReportShrink(victim, reaction, source, usage);
            if (!victim.Effects.Apply(reaction, source, durationOverride, usage)) return false;
            // A stand-in only reported a sighting. Its owner's HitApplied decides whether the hit landed.
            if (reaction.hostile && !victim.IsRemote) Race.RaceManager.KartHit(victim, source, usage);
            return true;
        }

        /// <summary>
        /// Applies a stage hazard's <paramref name="reaction"/> (MHK3 and TINcan stompers, crushers, rolling boulders:
        /// <see cref="Race.TrackHazard"/>) to <paramref name="victim"/> like <see cref="Apply"/> without a source. A new
        /// hostile hit, not one keeping a running effect going, costs the kart health as a hit by an opponent's item does
        /// (the reaction's damage, else <see cref="Core.GameConfig.defaultHitDamage"/>) and credits no kart with it. Only
        /// the kart's own client decides (remote racers and mirrored AI karts are left to theirs). Other track effects
        /// (zones, surfaces, falls) never cost health.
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
