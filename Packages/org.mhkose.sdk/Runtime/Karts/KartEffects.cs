using System;
using System.Collections.Generic;
using MHK.Audio;
using MHK.Modding;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>
    /// Data-driven status effects on a kart (<see cref="StatusEffectDefinition"/>): applies, times and ends them and
    /// aggregates their modifiers for physics and visuals (MHK2 rules: one exclusive buff, hits cancel buffs).
    /// </summary>
    [RequireComponent(typeof(Kart))]
    public class KartEffects : MonoBehaviour
    {
        /// <summary>One running effect instance.</summary>
        public sealed class ActiveEffect
        {
            public StatusEffectDefinition Definition { get; }
            /// <summary>The effect's attached visual (<see cref="StatusEffectDefinition.attachedVfxPrefab"/>), or null.</summary>
            public GameObject Vfx { get; }
            public float TimeLeft { get; internal set; }
            public float Duration { get; internal set; }
            public float Progress => Duration > 0 ? 1f - TimeLeft / Duration : 1f;
            /// <summary>Seconds since the effect started (or was last extended by a refresh).</summary>
            public float Elapsed => Duration - TimeLeft;
            /// <summary>
            /// The powerup use (<see cref="Powerups.PowerupContext.usage"/>) that last applied or refreshed this effect, 0 =
            /// none. Hits by its aura count as that use (<see cref="Kart.TakeDamage"/>).
            /// </summary>
            public int Usage { get; internal set; }

            // The new AI host uses the original deadline.
            internal int NetworkExpiry;

            internal ActiveEffect(StatusEffectDefinition definition, float duration, GameObject vfx, int usage)
            {
                Definition = definition;
                TimeLeft = duration;
                Duration = duration;
                Vfx = vfx;
                Usage = usage;
            }
        }

        // A remote kart's effect missing from its state is ended only once it has run this long (s): a hit shown at once
        // (HitApplied) waits for the state that lists it.
        const float RemoteSyncGrace = 0.5f;
        // Effects a remote kart's state lists run at least this much longer (s), so they never end before the state drops them.
        const float RemoteKeepAlive = 0.25f;

        readonly List<ActiveEffect> active = new();
        readonly List<ActiveEffect> expired = new();
        readonly List<StatusEffectDefinition> landingEffects = new();
        Kart kart;
        StatusEffectDefinition spin;
        float spinSpeed, spinDeceleration;

        public IReadOnlyList<ActiveEffect> Active => active;

        /// <summary>The modifiers of all active effects combined (recomputed whenever effects change and every tick).</summary>
        public StatusModifiers Modifiers { get; private set; } = StatusModifiers.Identity;

        public float AccelerationMultiplier => Modifiers.acceleration;
        public float MaxSpeedMultiplier => Modifiers.maxSpeed;
        public float SteeringMultiplier => Modifiers.steering;
        public float GripMultiplier => Modifiers.grip;
        public float ScaleMultiplier => Modifiers.scale;
        public bool ControlsLocked => Modifiers.controlsLocked;
        public bool SteeringInverted => Modifiers.steeringInverted;
        public bool Shielded => Modifiers.shielded;
        public bool Frozen => Modifiers.frozen;
        public bool ForceThrottle => Modifiers.forceThrottle;
        public bool ThrottleBlocked => Modifiers.throttleBlocked;
        public bool ItemUseBlocked => Modifiers.itemUseBlocked;
        public float VerticalScale => Modifiers.verticalScale;
        public float DamageDealtMultiplier => Modifiers.damageDealt;
        public float DamageTakenMultiplier => Modifiers.damageTaken;
        public bool Burned => Modifiers.burned;
        /// <summary>Strongest <see cref="StatusEffectDefinition.modelTint"/> of the active effects, alpha 0 = none.</summary>
        public Color ModelTint => Modifiers.modelTint;
        /// <summary>An effect with <see cref="StatusEffectDefinition.hideWheels"/> is active: the model's wheels are not drawn.</summary>
        public bool WheelsHidden => Modifiers.wheelsHidden;
        /// <summary>An effect with <see cref="StatusEffectDefinition.glitchVisual"/> is active, so the kart model glitches like a jammed TV picture.</summary>
        public bool Glitched => Modifiers.glitched;
        /// <summary>A star effect (<see cref="StatusEffectDefinition.starVisual"/>) is active, the kart flashes in rainbow colours.</summary>
        public bool Starred => Modifiers.starred;
        /// <summary>
        /// An effect with <see cref="StatusEffectDefinition.ploughsThrough"/> is active. Other karts pass through the kart
        /// (<see cref="KartPhysics.RunOver"/>) and it knocks props out of its way. Hazard protection is separate.
        /// </summary>
        public bool PloughActive => Modifiers.plough;
        /// <summary>
        /// Speed (m/s) props in the kart's way fly off with (<see cref="StatusEffectDefinition.propKnockSpeed"/>), 0 when no
        /// effect knocks props.
        /// </summary>
        public float PropKnockSpeed => Modifiers.propKnockSpeed;
        /// <summary>Strongest body bob of the active effects (<see cref="StatusEffectDefinition.bodyBob"/>), null when none bobs.</summary>
        public BodyBob BodyBob
        {
            get
            {
                BodyBob strongest = null;
                foreach (var e in active) strongest = BodyBob.Stronger(strongest, e.Definition.bodyBob);
                return strongest;
            }
        }
        public Color ScreenOverlay => Modifiers.screenOverlay;
        /// <summary>Product of the active effects' gravity multipliers (wings: 0.5).</summary>
        public float GravityMultiplier => Modifiers.gravity;
        /// <summary>A ghost effect (<see cref="StatusEffectDefinition.ghost"/>) is active.</summary>
        public bool GhostActive => Modifiers.ghost;
        /// <summary>
        /// Intangible: a ghost effect is active, or one just ended while the kart is still inside something it passed
        /// through (<see cref="KartPhysics.Intangible"/>). Most powerups and hazards ignore such karts; homing missiles
        /// still pursue and explode on them, but their hostile effects are blocked.
        /// </summary>
        public bool Ghost => GhostActive || (kart != null && kart.Physics != null && kart.Physics.Intangible);
        /// <summary>A run-over effect (<see cref="StatusEffectDefinition.runOver"/>, flattened) is active: other karts drive through it.</summary>
        public bool RunOverActive => Modifiers.runOver;
        /// <summary>Lowest <see cref="StatusEffectDefinition.opacity"/> of the active effects (1 = opaque).</summary>
        public float Opacity => Modifiers.opacity;
        /// <summary>A vanish effect (<see cref="StatusEffectDefinition.hideKart"/>) has hidden the kart: not drawn, no item pickups.</summary>
        public bool Hidden => Modifiers.hidden;
        /// <summary>
        /// Visual yaw offset (degrees, 0–360) of the spin-out (<see cref="StatusEffectDefinition.Spins"/>), advanced every
        /// rendered frame. Visual only.
        /// </summary>
        public float SpinAngle { get; private set; }
        /// <summary>
        /// Hostile effects are ignored before this race tick (<see cref="Race.RaceClock.Ticks"/>, respawn protection).
        /// Ticks, not seconds: a hit right at its end lands on the same step in every run.
        /// </summary>
        public int ProtectedUntilTick { get; set; }
        /// <summary>The kart whose hostile effect last cost this kart health (battle: who eliminated it). Null = none or a stage hazard.</summary>
        public Kart LastAttacker { get; internal set; }

        /// <summary>Every successful <see cref="Apply"/>, including refreshes of a running effect (ghost recording replays these).</summary>
        public event Action<StatusEffectDefinition, Kart> Applied;
        /// <summary>
        /// An effect began on this kart (a new instance, not a refresh). Once-per-hit reactions (driver animation, hit
        /// voice, <see cref="StatusEffectDefinition.applySound"/>) use this.
        /// </summary>
        public event Action<StatusEffectDefinition, Kart> Started;
        public event Action<StatusEffectDefinition> Ended;

        void Awake() => kart = GetComponent<Kart>();

        /// <summary>Hostile effects are blocked: shield, ghost or respawn protection.</summary>
        public bool IsProtected => Shielded || Ghost || RespawnProtected;

        /// <summary>Inside the protection after a respawn (<see cref="ProtectedUntilTick"/>), shield and ghost aside.</summary>
        public bool RespawnProtected => Race.RaceClock.Ticks < ProtectedUntilTick;

        /// <summary>
        /// Applies an effect. Returns false if a shield / protection blocked it, or if it flattens
        /// (<see cref="StatusEffectDefinition.verticalScale"/> &lt; 1) a kart that is already flattened or waiting to
        /// respawn (<see cref="HasRespawnPending"/>): nothing is applied, refreshed or extended then.
        /// <paramref name="usage"/> is the powerup use the hit comes from (<see cref="Powerups.PowerupContext.usage"/>, 0 =
        /// none): it costs this kart health only once per use (<see cref="Kart.TakeDamage"/>).
        /// Online, a remote kart (another racer's, or an AI kart another client hosts) is never changed by a hit seen
        /// here: its own client decides (<see cref="Powerups.OnlineItems"/>); its own buffs only show.
        /// </summary>
        public bool Apply(StatusEffectDefinition def, Kart source = null, float durationOverride = -1f, int usage = 0) =>
            Apply(def, source, durationOverride, usage, false);

        // A second pad is a distinct hit even if the kart is still boosted by the first one.
        internal void ApplySpeedPad(StatusEffectDefinition def) => Apply(def, kart, -1f, 0, true);

        bool Apply(StatusEffectDefinition def, Kart source, float durationOverride, int usage, bool soundOnRefresh)
        {
            if (kart != null && kart.IsRemote) return ApplyToRemote(def, source, durationOverride, usage);
            if (Refuses(def)) return false;
            var duration = ResolveDuration(def, durationOverride);
            EndConflictingBuffs(def);
            var existing = def.refreshOnReapply ? Find(def) : null;
            if (existing != null)
            {
                existing.TimeLeft = Mathf.Max(existing.TimeLeft, duration);
                existing.Duration = Mathf.Max(existing.Duration, duration);
                if (usage != 0) existing.Usage = usage;
            }
            else active.Add(new ActiveEffect(def, duration, SpawnAttachedVfx(def), usage));

            ApplyImpulses(def);
            ApplyHealthAndInventory(def, source, usage);
            if (existing == null || soundOnRefresh) PlayApplySound(def);

            Recalculate();
            // After Recalculate: the top speed includes this effect's maxSpeedMultiplier (within its start grace).
            if (def.snapToTopSpeed) SnapToTopSpeed();
            Applied?.Invoke(def, source);
            if (existing == null) Started?.Invoke(def, source);
            if (def.hostile) Powerups.OnlineItems.OnLocalHit(kart, def, source, usage, existing == null);
            return true;
        }

        // A hit on a remote racer is reported as seen and lands only visually once its client confirms it (HitApplied).
        bool ApplyToRemote(StatusEffectDefinition def, Kart source, float durationOverride, int usage)
        {
            if (Refuses(def)) return false;
            if (def.hostile)
            {
                Powerups.OnlineItems.OnRemoteHit(kart, def, source, usage);
                return true;
            }
            ShowRemote(def, source, durationOverride, usage);
            return true;
        }

        /// <summary>
        /// Shows <paramref name="def"/> on a remote racer's kart as its client applied it (HitApplied, its state): visuals,
        /// sounds and reactions only. Its motion, health and item come from its client.
        /// </summary>
        public void ShowRemote(StatusEffectDefinition def, Kart source = null, float durationOverride = -1f, int usage = 0)
        {
            if (def == null || kart == null || !kart.IsRemote || (kart.Eliminated && !kart.IsGhost)) return;
            var duration = ResolveDuration(def, durationOverride);
            var existing = Find(def);
            if (existing != null)
            {
                existing.TimeLeft = Mathf.Max(existing.TimeLeft, duration);
                existing.Duration = Mathf.Max(existing.Duration, duration);
                if (usage != 0) existing.Usage = usage;
            }
            else
            {
                if (def.exclusiveBuff)
                    for (var i = active.Count - 1; i >= 0; i--)
                        if (active[i].Definition.exclusiveBuff) End(i, false);
                active.Add(new ActiveEffect(def, duration, SpawnAttachedVfx(def), usage));
                PlayApplySound(def);
            }
            Recalculate();
            Applied?.Invoke(def, source);
            if (existing == null) Started?.Invoke(def, source);
        }

        // A second pass through Apply would charge the shrinking shot twice or reject its squash.
        internal void ApplyContact(StatusEffectDefinition def, Kart source, int usage, int expires, int now, bool restore)
        {
            if (expires <= now)
            {
                EndContact(def.Id, usage);
                return;
            }
            // A remote copy never performs the owner's respawn. End a shrink at the same
            // deadline there too, including a handover in the middle of the squash.
            if (def.respawnOnEnd)
                foreach (var e in active)
                    if (e.NetworkExpiry > expires && e.Definition.endOnRespawn) e.NetworkExpiry = expires;
            var existing = Find(def);
            var predicted = existing != null && existing.Usage == usage;
            if (!predicted && !restore) EndConflictingBuffs(def);
            var remaining = (expires - now) / (float)Online.RaceProtocol.TickRate;
            var instance = existing;
            if (instance == null)
            {
                instance = new ActiveEffect(def, remaining, SpawnAttachedVfx(def), usage);
                active.Add(instance);
            }
            instance.NetworkExpiry = expires;
            instance.Usage = usage;
            instance.Duration = Mathf.Max(def.duration, remaining);
            instance.TimeLeft = remaining;
            if (!predicted && !restore && !kart.IsRemote) ApplyImpulses(def);
            Recalculate();
            if (predicted || restore) return;
            if (!kart.IsRemote && def.snapToTopSpeed) SnapToTopSpeed();
            if (existing == null) PlayApplySound(def);
            Applied?.Invoke(def, source);
            if (existing == null) Started?.Invoke(def, source);
        }

        internal void EndContact(string effectId, int usage)
        {
            for (var i = active.Count - 1; i >= 0; i--)
            {
                var e = active[i];
                if (e.Usage != usage || !string.Equals(e.Definition.Id, effectId, StringComparison.OrdinalIgnoreCase)) continue;
                End(i, false, false);
                Recalculate(cancelled: true);
                return;
            }
        }

        internal void ClearContacts()
        {
            for (var i = active.Count - 1; i >= 0; i--)
                if (active[i].NetworkExpiry != 0 || Online.OnlineRace.Current.IsContactSource(active[i].Definition))
                    End(i, false, false);
            Recalculate(cancelled: true);
        }

        /// <summary>
        /// Makes a remote racer's effects those its latest state lists: missing ones start (<see cref="ShowRemote"/>),
        /// listed ones keep running, others end once they had <see cref="RemoteSyncGrace"/> to appear in a state.
        /// </summary>
        public void SyncRemote(IReadOnlyList<StatusEffectDefinition> listed)
        {
            if (kart == null || !kart.IsRemote || listed == null) return;
            for (var i = active.Count - 1; i >= 0; i--)
            {
                var e = active[i];
                if (e.NetworkExpiry != 0) continue;
                if (Listed(listed, e.Definition)) e.TimeLeft = Mathf.Max(e.TimeLeft, RemoteKeepAlive);
                else if (e.Elapsed > RemoteSyncGrace) End(i, true);
            }
            for (var i = 0; i < listed.Count; i++)
                if (listed[i] != null && Find(listed[i]) == null &&
                    (!Powerups.OnlineItems.Active || !Online.OnlineRace.Current.IsContactEffect(listed[i]))) ShowRemote(listed[i]);
            Recalculate();
        }

        static bool Listed(IReadOnlyList<StatusEffectDefinition> listed, StatusEffectDefinition def)
        {
            for (var i = 0; i < listed.Count; i++)
                if (Same(listed[i], def)) return true;
            return false;
        }

        /// <summary>Ends the effects a powerup use applied or refreshed last (an online use the server rejected).</summary>
        public void RemoveUsage(int usage)
        {
            if (usage == 0) return;
            for (var i = active.Count - 1; i >= 0; i--)
                if (active[i].Usage == usage) End(i, false);
            Recalculate(cancelled: true);
        }

        /// <summary>
        /// <see cref="Apply"/> would refuse <paramref name="def"/> now: no effect, an eliminated kart that is no ghost, a
        /// hostile effect on a protected kart (<see cref="IsProtected"/>) or on a ghost (<see cref="Kart.IsGhost"/>), or a
        /// flattening one on a kart already flattened or waiting to respawn.
        /// </summary>
        public bool Refuses(StatusEffectDefinition def)
        {
            if (def == null || (kart != null && kart.Eliminated && !kart.IsGhost)) return true;
            if (def.hostile && kart != null && kart.IsGhost) return true;
            if (def.hostile && IsProtected) return true;
            return def.verticalScale < 1f && (VerticalScale < 1f || HasRespawnPending);
        }

        float ResolveDuration(StatusEffectDefinition def, float durationOverride)
        {
            var duration = durationOverride > 0 ? durationOverride : def.duration;
            if (def.durationFromAnimation && kart != null && def.useCharacterAnimation
                && kart.AnimationDuration(def.characterAnimation) is var animLength && animLength > 0f)
                duration = animLength;
            return duration;
        }

        void EndConflictingBuffs(StatusEffectDefinition def)
        {
            // Plain loops, no lambdas capturing 'def': fields re-apply their effect every frame.
            if (def.exclusiveBuff)
            {
                for (var i = active.Count - 1; i >= 0; i--)
                    if (active[i].Definition.exclusiveBuff && active[i].Definition != def) End(i, false);
                Recalculate();
            }
            if (def.hostile && def.cancelsBuffs) EndWhere(e => !e.Definition.hostile && !e.Definition.survivesHits);
        }

        GameObject SpawnAttachedVfx(StatusEffectDefinition def)
        {
            if (def.attachedVfxPrefab == null) return null;
            var parent = def.attachToVisual && kart != null ? Powerups.KartMounts.Parent(kart) : transform;
            var vfx = Instantiate(def.attachedVfxPrefab, parent);
            if (def.attachMount != HeldMount.Origin && kart != null)
                vfx.transform.localPosition += Powerups.KartMounts.Point(kart, def.attachMount);
            return vfx;
        }

        // A fall plays the fall sound of the kart's game (KartAudio) and its own sound only when no game has one. A
        // squash always goes through KartAudio.PlaySquash, which picks the sound of the driver's game.
        void PlayApplySound(StatusEffectDefinition def)
        {
            if (def.IsFall && TryGetComponent<KartAudio>(out var audio) && audio.PlayFall()) return;
            if (def.Squashes && TryGetComponent(out audio))
            {
                audio.PlaySquash(def);
                return;
            }
            if (def.applySound != null) AudioManager.PlaySfx(def.applySound, transform);
        }

        void ApplyImpulses(StatusEffectDefinition def)
        {
            if (kart == null || kart.Physics == null) return;
            var rb = kart.Physics.Body;
            if (!Mathf.Approximately(def.velocityRetain, 1f))
                rb.linearVelocity = Vector3.Scale(rb.linearVelocity, new Vector3(def.velocityRetain, 1f, def.velocityRetain));
            if (def.HoldsKart)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            if (def.forwardImpulse != 0f) rb.linearVelocity += transform.forward * (def.forwardImpulse * kart.Physics.SpeedScale);
            if (def.upwardImpulse != 0f) rb.linearVelocity += Vector3.up * def.upwardImpulse;
        }

        /// <summary>
        /// Raises the forward component of the kart's velocity to <see cref="KartPhysics.MaxSpeed"/> under the current
        /// modifiers (<see cref="StatusEffectDefinition.snapToTopSpeed"/>). Sideways and vertical velocity stay.
        /// </summary>
        void SnapToTopSpeed()
        {
            if (kart == null || kart.Physics == null) return;
            var rb = kart.Physics.Body;
            var fwd = transform.forward;
            var missing = kart.Physics.MaxSpeed() - Vector3.Dot(rb.linearVelocity, fwd);
            if (missing > 0f) rb.linearVelocity += fwd * missing;
        }

        void ApplyHealthAndInventory(StatusEffectDefinition def, Kart source, int usage)
        {
            if (def.dropsHeldItem && kart != null && kart.Inventory != null) kart.Inventory.Clear();
            if (kart == null) return;
            if (def.heal > 0) kart.Heal(def.heal);
            if (!def.hostile || source == null || source == kart || source.IsGhost) return;
            LastAttacker = source;
            kart.TakeDamage(def.damage >= 0 ? def.damage : Core.GameRoot.Instance.Config.defaultHitDamage, source, usage);
        }

        public bool Has(StatusEffectDefinition def) => Find(def) != null;

        // Same object or a definition with the same id: a mod's prefab holds its own copy of a core effect.
        ActiveEffect Find(StatusEffectDefinition def)
        {
            for (var i = 0; i < active.Count; i++)
                if (Same(active[i].Definition, def)) return active[i];
            return null;
        }

        static bool Same(StatusEffectDefinition a, StatusEffectDefinition b) => a == b || (a != null && b != null && a.Id == b.Id);

        public bool HasRespawnPending => active.Exists(a => a.Definition.respawnOnEnd);

        /// <summary>
        /// A hostile effect (a hit: flattened, frozen, spun out, shrunk...) is running: the kart's own respawn
        /// (<see cref="Kart"/>'s respawn input, AI stuck recovery) must not cut it short.
        /// </summary>
        public bool HasHostileEffect => active.Exists(a => a.Definition.hostile);

        public void Remove(StatusEffectDefinition def)
        {
            for (var i = active.Count - 1; i >= 0; i--)
                if (Same(active[i].Definition, def)) End(i, false);
            Recalculate(cancelled: true);
        }

        /// <summary>Ends all effects without triggering their end-of-effect respawn (eliminations).</summary>
        public void ClearAll()
        {
            for (var i = active.Count - 1; i >= 0; i--) End(i, false);
            StopSpin();
            Recalculate();
        }

        /// <summary>
        /// Respawn: ends the buffs (MHK2: buffs cancelled), the hits waiting for this respawn
        /// (<see cref="StatusEffectDefinition.respawnOnEnd"/>) and the effects that end on any respawn
        /// (<see cref="StatusEffectDefinition.endOnRespawn"/>), without their end-of-effect respawn. Other hostile effects
        /// run on with the time they have left: a forced respawn (kill zone, fall, AI recovery) never shortens a hit.
        /// </summary>
        public void ClearForRespawn()
        {
            // The teleport cuts to forward. A hit that survives it still spins for its remaining time.
            StopSpin();
            EndWhere(e => !e.Definition.hostile || e.Definition.respawnOnEnd || e.Definition.endOnRespawn);
        }

        /// <summary>Ends exclusive buffs (MHK2: using any item ends shield / blue light / turbo).</summary>
        public void EndExclusiveBuffs() => EndWhere(e => e.Definition.exclusiveBuff);

        void EndWhere(Predicate<ActiveEffect> match)
        {
            for (var i = active.Count - 1; i >= 0; i--)
                if (match(active[i])) End(i, false);
            Recalculate(cancelled: true);
        }

        void End(int index, bool natural, bool notify = true)
        {
            var e = active[index];
            var d = e.Definition;
            active.RemoveAt(index);
            if (notify && !natural && Powerups.OnlineItems.Active) Online.OnlineRace.Current.CancelContactEffect(kart, e);
            if (natural && d.endVfxPrefab != null)
                Powerups.PowerupFx.Spawn(d.endVfxPrefab, e.Vfx != null ? e.Vfx.transform.position : transform.position);
            // The visual fades out instead of vanishing. Its live particles finish, also after a respawn moved the kart.
            if (e.Vfx != null) Effects.FadeOut.Begin(e.Vfx);
            if (natural && d.endSound != null) AudioManager.PlaySfx(d.endSound, transform);
            Ended?.Invoke(d);
            if (natural && d.respawnOnEnd && kart != null && !kart.IsRemote) kart.RespawnBehind(d.respawnBackDistance);
        }

        void FixedUpdate()
        {
            if (active.Count != 0) Tick(Time.fixedDeltaTime);
        }

        void Tick(float dt)
        {
            TickTimers(dt);
            if (kart != null && kart.Physics != null && kart.Physics.JustLanded) Land();
            Recalculate();
            if (kart == null || !kart.IsRemote) ApplyContinuous(dt);
            ApplyAuras();
        }

        void TickTimers(float dt)
        {
            expired.Clear();
            foreach (var e in active)
            {
                var before = e.TimeLeft;
                if (e.NetworkExpiry != 0 && Powerups.OnlineItems.Active)
                    e.TimeLeft = (e.NetworkExpiry - Online.OnlineRace.Current.Tick) / (float)Online.RaceProtocol.TickRate;
                else e.TimeLeft -= dt;
                var lead = e.Definition.expiringSoundLead;
                if (e.Definition.expiringSound != null && before > lead && e.TimeLeft <= lead)
                    AudioManager.PlaySfx(e.Definition.expiringSound, transform);
                if (e.TimeLeft <= 0f) expired.Add(e);
            }
            // Ending can respawn the kart, which clears the list: resolve indices one at a time.
            foreach (var e in expired)
            {
                var idx = active.IndexOf(e);
                if (idx >= 0) End(idx, true);
            }
        }

        void Land()
        {
            landingEffects.Clear();
            for (var i = active.Count - 1; i >= 0; i--)
            {
                var d = active[i].Definition;
                if (d.landingEffect != null) landingEffects.Add(d.landingEffect);
                if (d.endOnLanding) End(i, true);
            }
            foreach (var d in landingEffects) Apply(d, kart);
        }

        void ApplyAuras()
        {
            foreach (var e in active)
            {
                var aura = e.Definition.auraEffect;
                if (aura == null) continue;
                var r2 = e.Definition.auraRadius * e.Definition.auraRadius;
                var ram = aura.hostile && Powerups.OnlineItems.Active;
                if (ram && (e.Usage == 0 || kart.IsRemote && !kart.Physics.Body.detectCollisions)) continue;
                var karts = Kart.All;
                for (var i = 0; i < karts.Count; i++)
                {
                    var other = karts[i];
                    if (other == kart || other.Effects.Has(aura) || other.Effects.Ghost) continue;
                    if (ram && other.IsRemote && (kart.IsRemote || !other.Physics.Body.detectCollisions)) continue;
                    var target = ram && other.IsRemote ? other.Physics.RemoteContactPosition(transform.position) : other.transform.position;
                    var origin = ram && kart.IsRemote ? kart.Physics.RemoteContactPosition(target) : transform.position;
                    if ((target - origin).sqrMagnitude >= r2) continue;
                    if (ram) Online.OnlineRace.Current.ReportContact(kart, other, e.Usage);
                    else KartReactions.Apply(other, aura, kart, -1f, e.Usage);
                }
            }
        }

        void ApplyContinuous(float dt)
        {
            if (kart == null || kart.Physics == null) return;
            var rb = kart.Physics.Body;
            var damping = 0f;
            foreach (var e in active) damping += e.Definition.velocityDamping;
            if (Frozen)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            else if (damping > 0f)
            {
                var k = Mathf.Exp(-damping * dt);
                var v = rb.linearVelocity;
                rb.linearVelocity = new Vector3(v.x * k, v.y, v.z * k);
            }
        }

        void Update()
        {
            if (spinSpeed > 0f) AdvanceSpin(Time.deltaTime);
        }

        void AdvanceSpin(float dt)
        {
            var nextSpeed = spinSpeed - spinDeceleration * dt;
            if (nextSpeed <= 0f)
            {
                StopSpin();
                return;
            }
            SpinAngle = Mathf.Repeat(SpinAngle + (spinSpeed + nextSpeed) * (0.5f * dt), 360f);
            spinSpeed = nextSpeed;
        }

        void StopSpin()
        {
            spin = null;
            spinSpeed = spinDeceleration = SpinAngle = 0f;
        }

        void SetSpin(StatusEffectDefinition next, bool cancelled)
        {
            if (spin == next) return;
            if (next != null)
            {
                // A new hit, even during ease-out, carries on from the angle already on screen.
                spinSpeed = 360f * (next.spinTurnsPerSecond > 0f ? next.spinTurnsPerSecond : Core.GameRoot.Instance.Config.spinTurnsPerSecond);
                spinDeceleration = 0f;
            }
            else if (cancelled || spin.steadySpin) StopSpin();
            else
            {
                // With constant braking, distance = initial speed × time / 2. Pick the nearest forward
                // finish in the direction of travel and solve for braking, keeping the release speed.
                var aim = SpinAngle + spinSpeed * (0.5f * spin.spinSeconds);
                var finish = Mathf.Max(1f, Mathf.Round(aim / 360f)) * 360f;
                spinDeceleration = spinSpeed * spinSpeed / (2f * (finish - SpinAngle));
            }
            spin = next;
        }

        void Recalculate(bool cancelled = false)
        {
            var forwardSpeed = kart != null && kart.Physics != null ? kart.Physics.ForwardSpeedOriginal : 0f;
            var m = StatusModifiers.Identity;
            StatusEffectDefinition nextSpin = null;
            foreach (var e in active)
            {
                m.Accumulate(e, forwardSpeed);
                // Only a spinning hit drives yaw. This includes a partial lock (Thunder banana), but not
                // an unrelated stun or freeze that happens to outlast a spin.
                var d = e.Definition;
                if (d.Spins && (nextSpin == null || d.steadySpin)) nextSpin = d;
            }
            // An item can be used after the kart's Step but before PhysX simulates this same tick.
            if (m.hazardBurst != null && Modifiers.hazardBurst == null && kart != null && !kart.IsRemote && kart.Physics != null)
                kart.Physics.BeginHazardPassage(m.hazardBurst);
            Modifiers = m;
            SetSpin(nextSpin, cancelled);
        }

        /// <summary>
        /// Whether <paramref name="t"/> belongs to the attached visual of an active effect or one still fading out (stays
        /// opaque when the kart fades).
        /// </summary>
        public bool IsEffectAttachment(Transform t)
        {
            foreach (var e in active)
                if (e.Vfx != null && t.IsChildOf(e.Vfx.transform)) return true;
            return t.GetComponentInParent<Effects.FadeOut>() != null;
        }
    }
}
