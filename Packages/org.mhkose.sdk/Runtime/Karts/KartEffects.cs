using System;
using System.Collections.Generic;
using MHK.Audio;
using MHK.Modding;
using UnityEngine;

namespace MHK.Karts
{
    /// <summary>Runs the status effects on a kart and combines what they change.</summary>
    [RequireComponent(typeof(Kart))]
    public class KartEffects : MonoBehaviour
    {
        public sealed class ActiveEffect
        {
            public StatusEffectDefinition Definition { get; }
            /// <summary>Null when the effect has no attached visual.</summary>
            public GameObject Vfx { get; }
            public float TimeLeft { get; internal set; }
            public float Duration { get; internal set; }
            public float Progress => Duration > 0 ? 1f - TimeLeft / Duration : 1f;
            /// <summary>Seconds since the effect started or was refreshed.</summary>
            public float Elapsed => Duration - TimeLeft;
            /// <summary>The powerup use the effect came from, 0 for none.</summary>
            public int Usage { get; internal set; }

            /// <summary>Race tick at which the effect ends, 0 when it runs on its own time.</summary>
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

        /// <summary>Seconds a new effect on a remote kart may be missing from the received state before it is ended.</summary>
        const float RemoteSyncGrace = 0.5f;
        /// <summary>
        /// Seconds added to effects of a remote kart, so they never run out before the received state drops them.
        /// </summary>
        const float RemoteKeepAlive = 0.25f;

        readonly List<ActiveEffect> active = new();
        readonly List<ActiveEffect> expired = new();
        readonly List<StatusEffectDefinition> landingEffects = new();
        Kart kart;

        public IReadOnlyList<ActiveEffect> Active => active;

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
        /// <summary>Alpha is the strength of the tint, 0 without one.</summary>
        public Color ModelTint => Modifiers.modelTint;
        public bool WheelsHidden => Modifiers.wheelsHidden;
        public bool Glitched => Modifiers.glitched;
        public bool Starred => Modifiers.starred;
        /// <summary>Other karts pass through this one and it knocks props out of its way.</summary>
        public bool PloughActive => Modifiers.plough;
        /// <summary>Speed in metres per second at which props are knocked away, 0 when no effect does that.</summary>
        public float PropKnockSpeed => Modifiers.propKnockSpeed;
        /// <summary>The strongest bob of the active effects, null without one.</summary>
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
        public float GravityMultiplier => Modifiers.gravity;
        public bool GhostActive => Modifiers.ghost;
        /// <summary>
        /// True while a ghost effect is active, and after it until the kart is clear of everything it passed through.
        /// </summary>
        public bool Ghost => GhostActive || (kart != null && kart.Physics != null && kart.Physics.Intangible);
        /// <summary>Other karts can drive over this one.</summary>
        public bool RunOverActive => Modifiers.runOver;
        /// <summary>1 is opaque.</summary>
        public float Opacity => Modifiers.opacity;
        /// <summary>The kart is not drawn and cannot pick up items.</summary>
        public bool Hidden => Modifiers.hidden;
        /// <summary>Rotation in degrees that spinning effects add to the look of the kart.</summary>
        public float SpinAngle { get; private set; }
        internal float RenderSpinAngle => Modifiers.spinSpeed > 0f
            ? Mathf.Repeat(SpinAngle + Modifiers.spinSpeed * Time.fixedDeltaTime * Powerups.PoseInterpolation.StepShare, 360f)
            : 0f;
        /// <summary>Race tick until which hostile effects are ignored after a respawn.</summary>
        public int ProtectedUntilTick { get; set; }
        /// <summary>The kart whose hit last cost this one health. Null without one or after a track hazard.</summary>
        public Kart LastAttacker { get; internal set; }

        /// <summary>Raised for every applied effect, including one that refreshes a running effect.</summary>
        public event Action<StatusEffectDefinition, Kart> Applied;
        /// <summary>Raised only when a new effect begins.</summary>
        public event Action<StatusEffectDefinition, Kart> Started;
        public event Action<StatusEffectDefinition> Ended;

        void Awake() => kart = GetComponent<Kart>();

        /// <summary>True while a shield, a ghost effect or respawn protection blocks hostile effects.</summary>
        public bool IsProtected => Shielded || Ghost || RespawnProtected;

        /// <summary>Protected after a respawn. Shields and ghost effects do not count.</summary>
        public bool RespawnProtected => Race.RaceClock.Ticks < ProtectedUntilTick;

        /// <summary>
        /// Returns false when the kart refuses the effect. A powerup use costs health only once, however often it
        /// hits. A hostile effect on a remote kart is only reported, and its own client decides.
        /// </summary>
        public bool Apply(StatusEffectDefinition def, Kart source = null, float durationOverride = -1f, int usage = 0) =>
            Apply(def, source, durationOverride, usage, false);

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

            ApplyImpulses(def, source);
            ApplyHealthAndInventory(def, source, usage);
            if (existing == null || soundOnRefresh) PlayApplySound(def);

            Recalculate();
            if (def.snapToTopSpeed) SnapToTopSpeed();
            Applied?.Invoke(def, source);
            if (existing == null) Started?.Invoke(def, source);
            if (def.hostile) Powerups.OnlineItems.OnLocalHit(kart, def, source, usage, existing == null);
            return true;
        }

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
        /// Shows an effect that a remote kart's own client has confirmed. Movement, health and items are left alone.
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

        internal void ApplyContact(StatusEffectDefinition def, Kart source, int usage, int expires, int now, bool restore)
        {
            if (expires <= now)
            {
                EndContact(def.Id, usage);
                return;
            }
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
            if (!predicted && !restore && !kart.IsRemote) ApplyImpulses(def, source);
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
                Recalculate();
                return;
            }
        }

        internal void ClearContacts()
        {
            for (var i = active.Count - 1; i >= 0; i--)
                if (active[i].NetworkExpiry != 0 || Online.OnlineRace.Current.IsContactSource(active[i].Definition))
                    End(i, false, false);
            Recalculate();
        }

        /// <summary>Starts and ends effects so that a remote kart has the ones in its latest received state.</summary>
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

        /// <summary>Ends the effects of a powerup use that the server rejected.</summary>
        public void RemoveUsage(int usage)
        {
            if (usage == 0) return;
            for (var i = active.Count - 1; i >= 0; i--)
                if (active[i].Usage == usage) End(i, false);
            Recalculate();
        }

        /// <summary>True when Apply would have no effect on this kart now.</summary>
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

        /// <summary>Runs every frame while a kart is in a field, so it must not allocate.</summary>
        void EndConflictingBuffs(StatusEffectDefinition def)
        {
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

        void ApplyImpulses(StatusEffectDefinition def, Kart source)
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
            if (def.sideKnockSpeed > 0f && source != null && source != kart)
            {
                var away = source.transform.right;
                away.y = 0f;
                away.Normalize();
                if (Vector3.Dot(rb.position - source.transform.position, away) < 0f) away = -away;
                var missing = def.sideKnockSpeed - Vector3.Dot(rb.linearVelocity, away);
                if (missing > 0f) rb.linearVelocity += away * missing;
            }
        }

        /// <summary>Call it after Recalculate, because the top speed depends on the new effect.</summary>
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

        ActiveEffect Find(StatusEffectDefinition def)
        {
            for (var i = 0; i < active.Count; i++)
                if (Same(active[i].Definition, def)) return active[i];
            return null;
        }

        /// <summary>Compares ids as well, because a mod's prefab holds its own copy of a core effect.</summary>
        static bool Same(StatusEffectDefinition a, StatusEffectDefinition b) => a == b || (a != null && b != null && a.Id == b.Id);

        public bool HasRespawnPending => active.Exists(a => a.Definition.respawnOnEnd);

        /// <summary>While true, the driver cannot respawn to cut the hit short.</summary>
        public bool HasHostileEffect => active.Exists(a => a.Definition.hostile);

        public void Remove(StatusEffectDefinition def)
        {
            for (var i = active.Count - 1; i >= 0; i--)
                if (Same(active[i].Definition, def)) End(i, false);
            Recalculate();
        }

        /// <summary>Ends all effects without the respawn some of them trigger at the end.</summary>
        public void ClearAll()
        {
            for (var i = active.Count - 1; i >= 0; i--) End(i, false);
            Recalculate();
        }

        /// <summary>Ends buffs and the hits that end with a respawn. Other hits keep the time they have left.</summary>
        public void ClearForRespawn()
        {
            SpinAngle = 0f;
            EndWhere(e => !e.Definition.hostile || e.Definition.respawnOnEnd || e.Definition.endOnRespawn);
        }

        public void EndExclusiveBuffs() => EndWhere(e => e.Definition.exclusiveBuff);

        void EndWhere(Predicate<ActiveEffect> match)
        {
            for (var i = active.Count - 1; i >= 0; i--)
                if (match(active[i])) End(i, false);
            Recalculate();
        }

        void End(int index, bool natural, bool notify = true)
        {
            var e = active[index];
            var d = e.Definition;
            active.RemoveAt(index);
            if (notify && !natural && Powerups.OnlineItems.Active) Online.OnlineRace.Current.CancelContactEffect(kart, e);
            if (natural && d.endVfxPrefab != null)
                Powerups.PowerupFx.Spawn(d.endVfxPrefab, e.Vfx != null ? e.Vfx.transform.position : transform.position);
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
            if (Modifiers.spinSpeed > 0f) SpinAngle = Mathf.Repeat(SpinAngle + Modifiers.spinSpeed * dt, 360f);
            TickTimers(dt);
            if (kart != null && kart.Physics != null && kart.Physics.JustLanded) Land();
            Recalculate();
            if (kart == null || !kart.IsRemote) ApplyContinuous(dt);
            ApplyAuras();
        }

        /// <summary>Ending an effect can respawn the kart and change the list, so the expired ones are collected first.</summary>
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
            if (Frozen && (Modifiers.hangs || kart.Physics.OnAllWheels))
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
            else if (Frozen) rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            else if (damping > 0f)
            {
                var k = Mathf.Exp(-damping * dt);
                var v = rb.linearVelocity;
                rb.linearVelocity = new Vector3(v.x * k, v.y, v.z * k);
            }
        }

        void Recalculate()
        {
            var forwardSpeed = kart != null && kart.Physics != null ? kart.Physics.ForwardSpeedOriginal : 0f;
            var m = StatusModifiers.Identity;
            foreach (var e in active) m.Accumulate(e, forwardSpeed);
            if (m.spinSpeed == 0f) SpinAngle = 0f;
            if (m.hazardBurst != null && Modifiers.hazardBurst == null && kart != null && !kart.IsRemote && kart.Physics != null)
                kart.Physics.BeginHazardPassage(m.hazardBurst);
            var affectedChanged = m.affectedByPowerup != Modifiers.affectedByPowerup;
            Modifiers = m;
            if (affectedChanged && kart != null && kart.Physics != null) kart.Physics.RefreshRacerCollisions();
        }

        /// <summary>Also true for effects that are still fading out.</summary>
        public bool IsEffectAttachment(Transform t)
        {
            foreach (var e in active)
                if (e.Vfx != null && t.IsChildOf(e.Vfx.transform)) return true;
            return t.GetComponentInParent<Effects.FadeOut>() != null;
        }
    }
}
