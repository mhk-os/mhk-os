using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Powerups;
using UnityEngine;

namespace MHK.Online
{
    public sealed partial class OnlineRace
    {
        readonly HashSet<string> contactSources = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> shrinkSources = new(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> contactReactions = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<(int attacker, int victim, int use), int> contactReports = new();
        uint lastContactSequence;

        /// <summary>Checks the effective providers of the selected packs before ready-up.</summary>
        public static string ContactProblem(ContentRegistry content, IReadOnlyList<string> packs)
        {
            foreach (var def in content.Effective)
            {
                if (def is not PowerupDefinition item || packs != null && !ContentManifests.IsLobbyContent(content, item, packs)) continue;
                if (!TryBuildRule(item, out var rule)) return $"Unsupported contact capability for {item.Id}";
                if (rule.kind == 0) continue;
                if (!Available(rule.effectId)) return "Missing contact effect " + rule.effectId;
                if (rule.reactionId.Length != 0 && !Available(rule.reactionId)) return "Missing contact effect " + rule.reactionId;
            }
            return string.Empty;

            bool Available(string id) => content.Get<StatusEffectDefinition>(id) is { } e &&
                (packs == null || ContentManifests.IsLobbyContent(content, e, packs));
        }

        // Fixed pickups and unique character specials need not occur in the weighted pool.
        void BuildContactRules(RaceLoaded loaded)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in loaded.pool) ids.Add(item.powerupId);
            foreach (var special in loaded.specials) ids.Add(special.powerupId);
            foreach (var id in loaded.specialPool) ids.Add(id);
            foreach (var box in loaded.boxes)
                if (!string.IsNullOrEmpty(box.fixedContent) && box.fixedContent[0] != '@') ids.Add(box.fixedContent);
            contactSources.Clear();
            shrinkSources.Clear();
            contactReactions.Clear();
            loaded.contactRules.Clear();
            foreach (var id in ids)
            {
                var item = GameRoot.Instance.Content.Get<PowerupDefinition>(id);
                if (item == null) continue; // a fixed box can also apply a status directly
                if (!TryBuildRule(item, out var rule))
                {
                    loaded.problem = $"Unsupported contact capability for {id}";
                    return;
                }
                if (rule.kind == 0) continue;
                if (!loaded.effects.Contains(rule.effectId) || rule.reactionId.Length != 0 && !loaded.effects.Contains(rule.reactionId))
                {
                    loaded.problem = "Missing contact effect " + (!loaded.effects.Contains(rule.effectId) ? rule.effectId : rule.reactionId);
                    return;
                }
                if (loaded.contactRules.Count == RaceProtocol.MaxPool)
                {
                    loaded.problem = $"Too many contact rules (maximum {RaceProtocol.MaxPool})";
                    return;
                }
                loaded.contactRules.Add(rule);
                contactSources.Add(rule.effectId);
                if (rule.reactionId.Length != 0) contactReactions.Add(rule.reactionId);
                if (rule.kind == ContactRule.Shrink) shrinkSources.Add(rule.effectId);
            }
            loaded.contactRules.Sort((a, b) => string.CompareOrdinal(a.powerupId, b.powerupId));
        }

        static bool TryBuildRule(PowerupDefinition item, out ContactRule rule)
        {
            rule = default;
            if (item.usePrefab == null) return item.requiredContact == ContactCapability.Auto;
            StatusEffectDefinition source = null;
            var duration = 0f;
            if (item.usePrefab.TryGetComponent<SelfEffectPowerup>(out var self) && self.effects != null)
                foreach (var e in self.effects)
                {
                    if (e == null || !AffectsContact(e)) continue;
                    if (source != null) return false;
                    source = e;
                    duration = e.duration;
                }
            if (item.usePrefab.TryGetComponent<RouteDashPowerup>(out var dash) && dash.DashEffect != null && AffectsContact(dash.DashEffect))
            {
                if (source != null) return false;
                source = dash.DashEffect;
                duration = dash.DashDuration;
            }
            if (item.usePrefab.TryGetComponent<ProjectileBehaviour>(out var shot) && shot.HitEffect != null && shot.HitEffect.attachedVfxPrefab != null)
            {
                var crush = shot.HitEffect.attachedVfxPrefab.GetComponentInChildren<CrushOnKartContact>(true);
                if (crush != null)
                {
                    if (source != null || !crush.enabled || !shot.HitEffect.hostile || crush.Reaction == null) return false;
                    source = shot.HitEffect;
                    duration = source.duration;
                    rule.kind = ContactRule.Shrink;
                    rule.projectileTicks = Quantize(shot.lifetime, RaceProtocol.TickRate);
                    rule.minSpeedCm = Quantize(crush.MinRelativeSpeed * KartPhysics.GlobalSpeedScale, 100);
                    rule.radiusMm = Quantize(crush.ContactRadius, 1000);
                    rule.initialDamage = DamageOf(source);
                    if (source.dropsHeldItem) rule.flags |= ContactFlags.InitialDropItem;
                    if (!SetReaction(ref rule, crush.Reaction)) return false;
                }
            }
            if (source == null) return item.requiredContact == ContactCapability.Auto;
            if (source.durationFromAnimation || !source.refreshOnReapply || source.heal > 0) return false;
            if (rule.kind == 0)
            {
                if (source.hostile) return false;
                if (source.auraEffect != null && source.auraEffect.hostile)
                {
                    rule.kind = ContactRule.Ram;
                    rule.radiusMm = Quantize(source.auraRadius, 1000);
                    if (!SetReaction(ref rule, source.auraEffect)) return false;
                }
                else
                {
                    rule.kind = ContactRule.Guard;
                    rule.reactionId = "";
                }
            }
            rule.powerupId = item.Id.ToLowerInvariant();
            rule.effectId = source.Id.ToLowerInvariant();
            rule.durationTicks = Quantize(duration, RaceProtocol.TickRate);
            rule.dealtPermille = Quantize(source.damageDealtMultiplier, 1000);
            rule.takenPermille = Quantize(source.damageTakenMultiplier, 1000);
            rule.scalePermille = Quantize(source.scaleMultiplier, 1000);
            if (source.blocksHostileEffects) rule.flags |= ContactFlags.Shield;
            if (source.exclusiveBuff) rule.flags |= ContactFlags.Exclusive;
            if (source.endOnRespawn) rule.flags |= ContactFlags.EndOnRespawn;
            if (source.ghost) rule.flags |= ContactFlags.Ghost;
            if (source.blocksItemUse) rule.flags |= ContactFlags.BlockUse;
            if (source.ploughsThrough) rule.flags |= ContactFlags.Plough;
            return rule.minSpeedCm != ushort.MaxValue &&
                (item.requiredContact == ContactCapability.Auto || (byte)item.requiredContact == rule.kind);
        }

        static bool AffectsContact(StatusEffectDefinition e) => e.blocksHostileEffects || e.ghost ||
            e.damageDealtMultiplier != 1f || e.damageTakenMultiplier != 1f || e.auraEffect != null && e.auraEffect.hostile;

        static ushort Quantize(float value, int scale) => float.IsFinite(value) && value >= 0f && value * scale < ushort.MaxValue
            ? (ushort)Mathf.RoundToInt(value * scale) : ushort.MaxValue;

        static ushort DamageOf(StatusEffectDefinition effect) => Quantize(effect.damage < 0 ? GameRoot.Instance.Config.defaultHitDamage : effect.damage, 1);

        static bool SetReaction(ref ContactRule rule, StatusEffectDefinition reaction)
        {
            if (!reaction.hostile || reaction.durationFromAnimation || !reaction.refreshOnReapply || reaction.heal > 0 || AffectsContact(reaction)) return false;
            rule.reactionId = reaction.Id.ToLowerInvariant();
            rule.reactionTicks = Quantize(reaction.duration, RaceProtocol.TickRate);
            rule.damage = DamageOf(reaction);
            if (reaction.dropsHeldItem) rule.flags |= ContactFlags.DropItem;
            if (reaction.respawnOnEnd) rule.flags |= ContactFlags.Respawn;
            if (reaction.lockControls || reaction.HoldsKart) rule.flags |= ContactFlags.LockControls;
            return true;
        }

        internal bool IsContactSource(StatusEffectDefinition effect) => contactSources.Contains(effect.Id);
        internal bool IsContactEffect(StatusEffectDefinition effect) => IsContactSource(effect) || contactReactions.Contains(effect.Id);
        internal bool IsShrinkSource(StatusEffectDefinition effect) => shrinkSources.Contains(effect.Id);

        // No local damage prediction. A report that beats the corresponding UDP sample may be
        // repeated while the karts still overlap. Only the server can spend a contact window.
        internal void ReportContact(Kart attacker, Kart victim, int use)
        {
            if (use == 0 || LocalLeft || attacker.Eliminated || victim.Eliminated || victim.Effects.IsProtected || victim.Effects.RunOverActive) return;
            var reporter = OnlineItems.IsReported(victim) ? victim : OnlineItems.IsReported(attacker) ? attacker : null;
            if (reporter == null) return;
            var a = SlotOf(attacker);
            var v = SlotOf(victim);
            if (a < 0 || v < 0 || a == v) return;
            var key = (a, v, use);
            var now = Tick;
            if (contactReports.TryGetValue(key, out var next) && now < next) return;
            if (Notify(new Contact { raceId = RaceId, slot = IsAiKart(reporter) ? SlotOf(reporter) : RaceProtocol.NoSlot,
                    attackerSlot = a, victimSlot = v, useId = use, tick = now }))
                contactReports[key] = now + RaceProtocol.TickRate / 10;
        }

        internal void CancelContactEffect(Kart k, KartEffects.ActiveEffect e)
        {
            if (!OnlineItems.IsReported(k) || e.Usage == 0 || (e.NetworkExpiry == 0 && !IsContactSource(e.Definition))) return;
            Notify(new EffectEnded { raceId = RaceId, slot = IsAiKart(k) ? SlotOf(k) : RaceProtocol.NoSlot,
                useId = e.Usage, effectId = e.Definition.Id.ToLowerInvariant(), tick = Tick });
        }

        void ApplyContact(ContactApplied m)
        {
            if (m.sequence <= lastContactSequence) return;
            lastContactSequence = m.sequence;
            var victim = KartOf(m.victimSlot);
            var effect = GameRoot.Instance.Content.Get<StatusEffectDefinition>(m.effectId);
            if (victim == null || effect == null || victim.Eliminated) return;
            var attacker = KartOf(m.attackerSlot);
            var initial = IsShrinkSource(effect);
            if (!initial && m.victimSlot != m.attackerSlot) contactReports[(m.attackerSlot, m.victimSlot, m.useId)] = int.MaxValue;
            if (initial && victim.IsRemote) OnlineItems.ConfirmProjectile(m.victimSlot, m.useId, victim);
            // A re-delivered decision never runs the damage path twice. The original shrinking
            // shot and a later run-over may legitimately carry the same use id.
            if (!victim.IsRemote && m.damage > 0)
            {
                victim.Effects.LastAttacker = attacker;
                victim.RestoreHealth(Math.Max(0, victim.Health - m.damage));
            }
            var usage = m.useId;
            if (!initial)
                foreach (var active in victim.Effects.Active)
                    if (active.Usage == usage && IsShrinkSource(active.Definition)) usage = 0;
            victim.Effects.ApplyContact(effect, attacker, m.useId, m.expires, Tick, false);
            if (effect.hostile) Achievements.RaceAchievements.KartHit(victim, attacker, usage);
        }

        void EndContact(EffectEnded m) => KartOf(m.slot)?.Effects.EndContact(m.effectId, m.useId);

        void ClearContactEffects(int slot) => KartOf(slot)?.Effects.ClearContacts();

        void RestoreEffect(int slot, string effectId, uint useId, int attacker, uint expires)
        {
            var k = KartOf(slot);
            var effect = GameRoot.Instance.Content.Get<StatusEffectDefinition>(effectId);
            if (k == null || effect == null || k.Eliminated || expires <= Tick) return;
            var source = KartOf(attacker);
            if (effect.hostile && !k.IsRemote) k.Effects.LastAttacker = source;
            k.Effects.ApplyContact(effect, source, (int)useId, (int)expires, Tick, true);
        }
    }
}
