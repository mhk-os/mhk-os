using System.Collections.Generic;
using MHK.Audio;
using MHK.Karts;
using MHK.Modding;
using MHK.Online;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Pool;

namespace MHK.Powerups
{
    public static partial class OnlineItems
    {
        const int ReportTicks = RaceProtocol.TickRate / 10;
        // Don't project a whole backlog through bends and walls after a network stall.
        const int MaxPredictionTicks = RaceProtocol.TickRate / 4;
        /// <summary>A use is caught up at most this many steps (2 s): an older one starts where it is.</summary>
        const int MaxFastForwardTicks = 2 * RaceProtocol.TickRate;
        /// <summary>Content kind of powerups in pack manifests and UnknownContent.</summary>
        const int PowerupContentKind = 4;
        /// <summary>
        /// Extra distance (m) beyond a part's own hit reach within which it counts as the part that hit a remote racer:
        /// that kart is drawn ~100 ms behind its client, where the hit was decided.
        /// </summary>
        const float NetHitSlack = 4f;
        const float MinQuaternionLength = 1e-4f;

        sealed class Shot
        {
            public PowerupBehaviour item;
            public ProjectileCorrect pending;
            public int lastTick = -1;
            public int stoppedAt = -1;
            public int nextReport;
            public bool settled, gone;
        }

        sealed class Use
        {
            public readonly List<PowerupBehaviour> parts = new();
            // The live behaviour list shrinks. Shot ordinals must not, even if a sibling ended on only one client.
            List<Shot> shots;
            public int spawned;

            public Shot ShotAt(int ordinal)
            {
                shots ??= new List<Shot>();
                while (shots.Count <= ordinal) shots.Add(new Shot());
                return shots[ordinal];
            }
        }

        [AutoStaticsCleanup] static readonly Dictionary<int, Use> uses = new();
        [AutoStaticsCleanup] static readonly List<int> endedUses = new();
        // Confirmed hits per victim slot and use ((long)slot << 32 | use): the AI host can change during a use.
        [AutoStaticsCleanup] static readonly HashSet<long> hitsTaken = new();
        [AutoStaticsCleanup] static readonly HashSet<long> hitsSeen = new();
        [AutoStaticsCleanup] static readonly HashSet<string> unknownPowerups = new();
        // Uses made so far per kart slot: the local kart's, and the AI karts' (hosted here, or seen in ItemUsed so that a
        // new AI host numbers on: the server refuses a reused use id).
        [AutoStaticsCleanup] static readonly Dictionary<int, int> usesMade = new();

        static void ResetUses()
        {
            uses.Clear();
            endedUses.Clear();
            hitsTaken.Clear();
            hitsSeen.Clear();
            unknownPowerups.Clear();
            usesMade.Clear();
        }

        /// <summary>Id of a reported kart's next use: (its slot + 1) &lt;&lt; 24 | n, unique without a round trip.</summary>
        internal static int NextUseId(Kart k)
        {
            var slot = race.SlotOf(k);
            usesMade.TryGetValue(slot, out var n);
            usesMade[slot] = ++n;
            return ItemUse.UseId(slot, n);
        }

        // Assign one ordinal per spawned object, not per component. A drop often has both flight and trap scripts.
        // A delayed burst shot may already have ended on the owner before it would launch here.
        internal static bool Track(List<PowerupBehaviour> behaviours, in PowerupContext ctx)
        {
            if (!Active || ctx.usage == 0 || behaviours.Count == 0) return true;
            if (!uses.TryGetValue(ctx.usage, out var use))
            {
                use = new Use();
                uses.Add(ctx.usage, use);
            }
            PowerupBehaviour item = null;
            foreach (var b in behaviours)
            {
                if (b is INetProjectile)
                {
                    item = b;
                    break;
                }
                if (b is IPlantedHazard && b is not AreaEffectPowerup { FollowsOwner: true }) item = b;
            }
            if (item != null && use.spawned < ProjectileReport.Settled)
            {
                var shot = use.ShotAt(use.spawned++);
                if (shot.gone) return false;
                shot.item = item;
            }
            use.parts.AddRange(behaviours);
            return true;
        }

        /// <summary>
        /// Announces reported kart <paramref name="k"/>'s use <paramref name="useId"/> from the pose it was spawned at, with
        /// the target its behaviours chose (<see cref="PowerupBehaviour.ChosenTarget"/>).
        /// </summary>
        internal static bool SendUse(Kart k, int useId, Vector3 pos, Quaternion rot, bool backwards, GameObject spawned)
        {
            Kart target = null;
            if (spawned != null)
                using (ListPool<PowerupBehaviour>.Get(out var behaviours))
                {
                    spawned.GetComponents(behaviours);
                    foreach (var b in behaviours)
                        if (b.ChosenTarget != null)
                        {
                            target = b.ChosenTarget;
                            break;
                        }
                }
            if (race.Notify(new ItemUse
            {
                raceId = race.RaceId, useId = useId, tick = race.Tick, pos = pos, rot = rot, backwards = backwards,
                targetSlot = race.SlotOf(target), slot = NotifySlot(k), revision = k.Inventory.ExpectedRevision,
            })) return true;
            RejectUse(new ItemUseRejected { useId = useId });
            return false;
        }

        // Another kart's use: spawned from the pose it was used at (a stand-in, an AI kart of another host too, is drawn
        // ~100 ms behind) with the sender's target, then simulated up to now. Inventory carries the AI charge count.
        static void SpawnRemote(ItemUsed m)
        {
            var owner = race.KartOf(m.slot);
            var def = Content.Get<PowerupDefinition>(m.powerupId);
            if (race.IsAi(m.slot)) AdvanceUseCounter(m.slot, (uint)m.useId);
            if (def == null && !race.IsAi(m.slot) && unknownPowerups.Add(m.powerupId))
                race.Notify(new UnknownContent { raceId = race.RaceId, slot = m.slot, kind = PowerupContentKind, id = m.powerupId });
            if (owner == null || def == null || def.usePrefab == null || uses.ContainsKey(m.useId)) return;
            // A malformed pose (zero or non-finite quaternion, non-finite position) spawns nothing.
            if (!Finite(m.pos) || !TryNormalize(m.rot, out var rot)) return;
            var target = m.targetSlot >= 0 ? race.KartOf(m.targetSlot) : null;
            var ctx = new PowerupContext(owner, def, m.backwards, m.useId, m.tick, target, true);
            Race.RaceManager.ItemUsed(owner, def, m.useId);
            // Launches read the owner's transform: it stands at the use pose while the use spawns.
            var t = owner.transform;
            t.GetPositionAndRotation(out var shownPosition, out var shownRotation);
            t.SetPositionAndRotation(m.pos, rot);
            try
            {
                PowerupFx.SpawnAndLaunch(def.usePrefab, m.pos, rot, ctx);
            }
            finally
            {
                t.SetPositionAndRotation(shownPosition, shownRotation);
            }
            AudioManager.PlaySfx(def.useSound, t);
            FastForward(m.useId, race.Tick - m.tick);
            if (IsMirror(owner) && MHK.Core.GameRoot.Instance.Config.usingItemCancelsBuffs) owner.Effects.EndExclusiveBuffs();
        }

        static bool Finite(Vector3 v) => float.IsFinite(v.x) && float.IsFinite(v.y) && float.IsFinite(v.z);

        static bool TryNormalize(Quaternion q, out Quaternion unit)
        {
            unit = Quaternion.identity;
            if (!float.IsFinite(q.x) || !float.IsFinite(q.y) || !float.IsFinite(q.z) || !float.IsFinite(q.w)) return false;
            var length = Mathf.Sqrt(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w);
            if (length < MinQuaternionLength) return false;
            unit = new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
            return true;
        }

        // Steps every part of the use once per missed tick. Parts spawned meanwhile (burst shots) join from the next one.
        static void FastForward(int useId, int ticks)
        {
            if (ticks <= 0 || !uses.TryGetValue(useId, out var use)) return;
            ticks = Mathf.Min(ticks, MaxFastForwardTicks);
            for (var t = 0; t < ticks; t++)
            {
                var n = use.parts.Count;
                for (var i = 0; i < n; i++)
                {
                    var b = use.parts[i];
                    if (b != null && b.isActiveAndEnabled && b.FastForwards) b.StepOnce();
                }
            }
        }

        // Discard the predicted launch. The server sends the remaining charges separately.
        static void RejectUse(ItemUseRejected m)
        {
            var useId = m.useId;
            if (uses.TryGetValue(useId, out var use))
            {
                foreach (var b in use.parts)
                    if (b != null) b.Discard();
                uses.Remove(useId);
            }
            var k = race.KartOf((useId >> 24) - 1);
            if (k == null || !IsReported(k)) return;
            k.Effects.RemoveUsage(useId);
            if (k.Inventory.Awaiting(RaceProtocol.UseGrantBox, (uint)useId)) CancelPickup(k.Inventory);
        }

        static bool Alive(PowerupBehaviour b) => b != null && b.gameObject.activeSelf;

        // Authority can change in the middle of an AI kart's burst.
        static bool OwnsUse(int useId)
        {
            var slot = (useId >> 24) - 1;
            return slot == race.LocalSlot || (race.IsAiHost && race.IsAi(slot));
        }

        static void Correct(ProjectileCorrect m)
        {
            if (!uses.TryGetValue(m.useId, out var use) || OwnsUse(m.useId) || !Finite(m.pos) || !Finite(m.vel)) return;
            var shot = use.ShotAt(m.part & ~ProjectileReport.Settled);
            if (shot.gone || shot.settled || m.tick <= shot.lastTick) return;
            shot.lastTick = m.tick;
            // Keep only the newest correction until the next simulated pose, even for a not-yet-fired burst shot.
            shot.pending = m;
        }

        static void OnGone(ProjectileGone m)
        {
            if (m.part >= ProjectileReport.Settled || !uses.TryGetValue(m.useId, out var use) || OwnsUse(m.useId)) return;
            var shot = use.ShotAt(m.part);
            shot.gone = true;
            shot.pending = null;
            if (Alive(shot.item)) shot.item.Discard();
        }

        static void ApplyCorrection(Shot shot, int now)
        {
            var m = shot.pending;
            shot.pending = null;
            if ((m.part & ProjectileReport.Settled) != 0)
            {
                shot.settled = true;
                shot.item.SettleRemote(m.pos);
                return;
            }
            if (shot.item is not INetProjectile p || m.tick <= shot.stoppedAt) return;
            var ticks = Mathf.Clamp(now - m.tick, 0, MaxPredictionTicks);
            var ahead = ticks * Time.fixedDeltaTime;
            var velocity = m.vel;
            var position = m.pos + velocity * ahead;
            if (p is PlacementPowerup thrown)
            {
                position.y -= 0.5f * thrown.gravity * ahead * (ahead + Time.fixedDeltaTime);
                velocity.y -= thrown.gravity * ahead;
            }
            if (!Finite(position)) return;
            position = ItemSweep.Map(m.pos, position, out var turn);
            p.Correct(position, turn * velocity);
        }

        static void SyncShot(Shot shot, int useId, int ordinal, int now, bool owner)
        {
            if (shot.gone) return;
            if (!Alive(shot.item))
            {
                shot.gone = true;
                if (owner) race.Notify(new ProjectileGone { raceId = race.RaceId, useId = useId, tick = now, part = (byte)ordinal });
                return;
            }
            var p = shot.item as INetProjectile;
            // PhysX has yet to integrate this step, unlike the script-driven shots.
            var poseTick = shot.item is PhysicsBallPowerup ? now - 1 : now;
            // A late sample from before a local landing must not set a resting item moving again.
            if (p != null)
            {
                if (p.Flying) shot.stoppedAt = -1;
                else if (shot.stoppedAt < 0) shot.stoppedAt = poseTick;
            }
            if (shot.pending != null && (owner || shot.pending.tick <= poseTick)) ApplyCorrection(shot, poseTick);
            if (!owner) return;
            var settled = p == null || !p.Flying;
            if (now < shot.nextReport && settled == shot.settled) return;
            // Repeat landings so UDP loss (or an update overtaking ItemUse) cannot strand a trap elsewhere.
            shot.nextReport = now + (settled && shot.settled ? RaceProtocol.TickRate : ReportTicks);
            shot.settled = settled;
            race.QueueProjectileReport(new ProjectileReport
            {
                useId = useId, tick = Mathf.Max(0, poseTick), part = (byte)(ordinal | (settled ? ProjectileReport.Settled : 0)),
                pos = p != null ? p.NetPosition : shot.item.NetHitPosition,
                vel = settled ? Vector3.zero : p.NetVelocity,
            });
        }

        /// <summary>Updates the live parts after the powerups have simulated this step.</summary>
        internal static void Tick()
        {
            if (!Active || race.LocalLeft) return;
            var now = race.Tick;
            endedUses.Clear();
            foreach (var pair in uses)
            {
                var use = pair.Value;
                var owner = OwnsUse(pair.Key);
                for (var i = 0; i < use.spawned; i++) SyncShot(use.ShotAt(i), pair.Key, i, now, owner);
                for (var i = use.parts.Count - 1; i >= 0; i--)
                    if (!Alive(use.parts[i])) use.parts.RemoveAt(i);
                if (use.parts.Count == 0) endedUses.Add(pair.Key);
            }
            foreach (var id in endedUses) uses.Remove(id);
        }

        // ---- Hits -------------------------------------------------------------------------------------------------

        static long HitKey(int slot, int usage) => (long)slot << 32 | (uint)usage;

        // A confirmed ray strike starts the shrink window. Its victim doesn't predict a health change.
        internal static bool ReportShrink(Kart victim, StatusEffectDefinition effect, Kart source, int usage)
        {
            if (victim.Effects.Refuses(effect) || !IsReported(victim) || source == null || source == victim || usage == 0) return false;
            if (!hitsTaken.Add(HitKey(race.SlotOf(victim), usage))) return false;
            SendHitTaken(race.SlotOf(source), usage, effect.Id.ToLowerInvariant(), NotifySlot(victim));
            return true;
        }

        /// <summary>
        /// A hostile effect landed on <paramref name="victim"/> here. On a reported kart (<see cref="IsReported"/>): reported
        /// to the server (HitTaken), once per kart and use, hazards once per new effect.
        /// </summary>
        internal static void OnLocalHit(Kart victim, StatusEffectDefinition def, Kart source, int usage, bool started)
        {
            if (!IsReported(victim)) return;
            var slot = race.SlotOf(victim);
            if (usage != 0 ? !hitsTaken.Add(HitKey(slot, usage)) : !started) return;
            SendHitTaken(AttackerSlot(victim, source, usage), usage, def.Id, NotifySlot(victim));
        }

        // A use's attacker is its owner, also when it hits the owner's own kart; hazards and falls (use 0) have none.
        static int AttackerSlot(Kart victim, Kart source, int usage) =>
            source != null && (usage != 0 || source != victim) ? race.SlotOf(source) : RaceProtocol.NoSlot;

        static void SendHitTaken(int attackerSlot, int usage, string effectId, int slot) =>
            race.Notify(new HitTaken { raceId = race.RaceId, attackerSlot = attackerSlot, useId = usage, effectId = effectId, tick = race.Tick, slot = slot });

        /// <summary>A use hit a remote human racer here: reported as seen (HitSeen) once per victim and use; its client decides.</summary>
        internal static void OnRemoteHit(Kart victim, StatusEffectDefinition def, Kart source, int usage)
        {
            if (!Active || usage == 0 || victim.IsGhost) return;
            var slot = race.SlotOf(victim);
            // Remember AI contacts too, but only their host decides hits on them.
            if (slot < 0 || !hitsSeen.Add(HitKey(slot, usage)) || race.IsAiKart(victim)) return;
            race.Notify(new HitSeen
            {
                raceId = race.RaceId, victimSlot = slot, attackerSlot = AttackerSlot(victim, source, usage), useId = usage, effectId = def.Id, tick = race.Tick,
            });
        }

        // A hit names the use but not the part. Only the owner may pick the nearest shot, and only for a hit
        // it missed. Everyone else waits for the exact ordinal in ProjectileGone rather than spending a sibling.
        static void OnHitApplied(HitApplied m)
        {
            var victim = race.KartOf(m.victimSlot);
            if (victim == null || !victim.IsRemote) return;
            if (m.useId != 0 && !hitsTaken.Add(HitKey(m.victimSlot, m.useId))) return;
            var def = Content.Get<StatusEffectDefinition>(m.effectId);
            var attacker = race.KartOf(m.attackerSlot);
            if (def != null) victim.Effects.ShowRemote(def, attacker, -1f, m.useId);
            Race.RaceManager.KartHit(victim, attacker, m.useId);
            ConfirmProjectile(m.victimSlot, m.useId, victim);
        }

        internal static void ConfirmProjectile(int victimSlot, int useId, Kart victim)
        {
            if (useId == 0 || !uses.TryGetValue(useId, out var use)) return;
            if (use.spawned > 0 && (!OwnsUse(useId) || hitsSeen.Contains(HitKey(victimSlot, useId)))) return;
            var at = victim.transform.position;
            PowerupBehaviour hitter = null;
            var best = float.PositiveInfinity;
            foreach (var b in use.parts)
            {
                if (!Alive(b)) continue;
                var radius = b.NetHitReach;
                if (radius <= 0f) continue;
                var reach = radius + NetHitSlack;
                var victimPosition = at;
                var position = b.NetHitPosition;
                if (b is INetProjectile shot && shot.Flying)
                {
                    position = shot.NetPosition;
                    // The remote kart can still be drawn on the approach when the exit-side hit arrives.
                    if (ItemSweep.Unfold(position, ref victimPosition) == null)
                        ItemSweep.Unfold(at, ref position);
                }
                var d = (position - victimPosition).sqrMagnitude;
                if (d > reach * reach || d >= best) continue;
                best = d;
                hitter = b;
            }
            if (hitter != null) hitter.OnNetHit(victim);
        }

        // Enough observers saw a hit on the local kart that it did not report. It is applied and confirmed, a ghost takes none.
        static void OnHitForce(HitForce m)
        {
            var k = LocalKart;
            if (k == null || k.IsGhost || hitsTaken.Contains(HitKey(race.LocalSlot, m.useId))) return;
            var attacker = race.KartOf(m.attackerSlot);
            // Only a successful application confirms itself through OnLocalHit.
            var def = Content.Get<StatusEffectDefinition>(m.effectId);
            if (def != null && def.hostile) KartReactions.Apply(k, def, attacker, -1f, m.useId);
        }
    }
}
