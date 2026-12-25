using MHK.Core;
using MHK.Karts;
using MHK.Modding;
using MHK.Powerups;
using MHK.Race;
using UnityEngine;

namespace MHK.AI
{
    /// <summary>Decides when a computer driver looks back and uses its item.</summary>
    internal sealed class AIItemBrain
    {
        const float FirstUseMin = 1f, FirstUseSpread = 3f;
        const float MaxBoxLeadFactor = 1.5f;
        const float PlantTimeout = 35f;
        const float MinReaction = 0.6f, MaxReaction = 1.4f, RandomFireChance = 0.3f;
        const float SlowAimInterval = 0.3f, FastAimInterval = 0.1f;
        const float OffensiveRange = 60f, OffensiveHalfWidth = 20f, OffensiveBlindChance = 0.2f, ProtectChance = 0.4f;
        const float DropBehind = 3f, BlindDropChance = 0.3f, LookAfterRearUse = 0.3f, ThrowHitMargin = 2f;
        const float SelfChargeSpacing = 5f;

        readonly DifficultySettings difficulty;
        readonly AIBlackboard board;
        readonly System.Random rng;
        readonly AILookBack lookBack;
        readonly AIMissileThreat missile;
        readonly AIItemJudge judge;
        float itemTimer;
        float aimTimer;
        PowerupDefinition heldDef;
        AIItemProfile held;
        int heldReceived;
        int givenCharges;
        float heldTime;
        float useBy = float.PositiveInfinity, maxHold = float.PositiveInfinity;
        bool plantNarrow;
        bool firedLast;
        int lastCharges;
        float sinceUse = float.PositiveInfinity;

        public AIItemBrain(DifficultySettings difficulty, AIBlackboard board, System.Random rng)
        {
            this.difficulty = difficulty;
            this.board = board;
            this.rng = rng;
            itemTimer = FirstUseMin + rng.NextFloat() * FirstUseSpread;
            lookBack = new AILookBack(difficulty, board, rng);
            missile = new AIMissileThreat(difficulty, board, rng);
            judge = new AIItemJudge(difficulty, board, missile);
        }

        public void Tick(Kart kart, ref KartInput input, float dt, GameConfig cfg)
        {
            Decide(kart, ref input, dt, cfg);
            firedLast = input.fire;
        }

        void Decide(Kart kart, ref KartInput input, float dt, GameConfig cfg)
        {
            var inv = kart.Inventory;
            TrackHeld(kart, inv, dt, cfg);
            var item = held;
            missile.Tick(kart, item, dt);
            lookBack.Tick(kart, item != null && RearCapable(item), plantNarrow, dt);
            if (lookBack.Active) input.lookBack = true;

            var canUse = item != null && kart.ControlsEnabled && !kart.Effects.ControlsLocked && !kart.Effects.ItemUseBlocked;
            if (!canUse) judge.ClearAim();
            judge.PublishAim();
            if (!canUse) return;

            if (difficulty.aiDefendMissile && item.Protects && missile.Imminent(kart) && !kart.Effects.IsProtected)
            {
                input.fire = true;
                return;
            }
            if (item.Heals > 0)
            {
                HealUse(kart, inv, item, ref input, cfg);
                return;
            }
            if (sinceUse < ChargeSpacing(item)) return;
            if (UseDue(kart, inv))
            {
                BlindUse(kart, inv, item, ref input);
                return;
            }
            if (inv.Charges >= givenCharges && heldTime < cfg.aiItemMinHoldSeconds) return;
            if (lookBack.Active) RearUse(kart, item, ref input, dt);
            else if (difficulty.aiAimedShots && item.Kind != AIItemKind.Unknown) SmartUse(kart, item, ref input, dt);
            else RandomUse(kart, item, ref input, dt);
        }

        void TrackHeld(Kart kart, PowerupInventory inv, float dt, GameConfig cfg)
        {
            var def = inv.HasItem && !inv.Loading ? inv.Held : null;
            if (def != heldDef || (def != null && inv.Received != heldReceived))
            {
                heldDef = def;
                heldReceived = inv.Received;
                held = def != null ? AIItemProfile.Of(def) : null;
                givenCharges = def != null ? inv.Charges : 0;
                lastCharges = givenCharges;
                sinceUse = float.PositiveInfinity;
                useBy = def != null ? UseBy(kart, cfg) : float.PositiveInfinity;
                maxHold = def != null ? MaxHold(cfg) : float.PositiveInfinity;
                heldTime = 0f;
                judge.ClearAim();
                plantNarrow = held != null && held.Kind == AIItemKind.Trap && held.CanGoBehind && !held.ThrownBehind && rng.Roll(difficulty.aiNarrowPlantChance);
                return;
            }
            heldTime += dt;
            sinceUse += dt;
            if (inv.Charges < lastCharges) sinceUse = 0f;
            lastCharges = inv.Charges;
            if (plantNarrow && heldTime > PlantTimeout) plantNarrow = false;
        }

        float UseBy(Kart kart, GameConfig cfg)
        {
            var race = RaceManager.Current;
            if (race == null || race.IsBattle) return float.PositiveInfinity;
            var path = AIKartQueries.MainPath();
            if (path == null) return float.PositiveInfinity;
            var ahead = AIItemBoxes.ToNextCluster(path, kart.Progress.PathDistance, cfg.aiItemBoxClusterGap);
            if (float.IsPositiveInfinity(ahead)) return ahead;
            var lead = cfg.aiItemUseBeforeBoxes * rng.Range(1f, MaxBoxLeadFactor);
            return kart.Progress.RaceDistance + ahead - lead;
        }

        static float MaxHold(GameConfig cfg)
        {
            var race = RaceManager.Current;
            return race != null && race.IsBattle ? cfg.aiBattleItemMaxHoldSeconds : float.PositiveInfinity;
        }

        bool UseDue(Kart kart, PowerupInventory inv)
        {
            if (heldTime >= maxHold) return true;
            if (float.IsPositiveInfinity(useBy)) return false;
            var remaining = useBy - kart.Progress.RaceDistance;
            if (inv.Charges == 1) return remaining <= 0f;
            var spacing = Mathf.Max(heldDef.useCooldown, ChargeSpacing(held));
            return remaining <= Mathf.Max(0f, kart.Physics.ForwardSpeed) * (inv.Charges - 1) * spacing;
        }

        static float ChargeSpacing(AIItemProfile item) => item.Kind == AIItemKind.Self ? SelfChargeSpacing : 0f;

        void BlindUse(Kart kart, PowerupInventory inv, AIItemProfile item, ref KartInput input)
        {
            if (firedLast || inv.CoolingDown) return;
            var leading = AIKartQueries.IsLeading(kart);
            if ((item.Kind is AIItemKind.HomingMissile or AIItemKind.LeaderChaser) && leading) return;
            if (item.Kind == AIItemKind.Dig && !AIItemJudge.DigClear(kart, item, board.direction)) return;
            input.lookBack = IsTrap(item) ? RearCapable(item) : item.CanGoBehind && leading;
            input.fire = true;
        }

        void HealUse(Kart kart, PowerupInventory inv, AIItemProfile item, ref KartInput input, GameConfig cfg)
        {
            if (firedLast || inv.CoolingDown) return;
            if (cfg.maxHealth - kart.Health >= item.Heals || heldTime >= maxHold) input.fire = true;
        }

        bool RearCapable(AIItemProfile item) =>
            item.CanGoBehind || (item.Kind == AIItemKind.Unknown && heldDef.aiUsage == PowerupAiUsage.Defensive);

        bool IsTrap(AIItemProfile item) =>
            (item.Kind == AIItemKind.Trap && !item.ThrownBehind) || (item.Kind == AIItemKind.Unknown && heldDef.aiUsage == PowerupAiUsage.Defensive);

        void RandomUse(Kart kart, AIItemProfile item, ref KartInput input, float dt)
        {
            itemTimer -= dt;
            if (itemTimer > 0f) return;
            itemTimer = difficulty.aiItemReactionTime * rng.Range(MinReaction, MaxReaction);
            if ((item.Kind is AIItemKind.HomingMissile or AIItemKind.LeaderChaser) && AIKartQueries.IsLeading(kart)) return;
            if (IsTrap(item) && RearCapable(item)) return;
            if (item.Kind == AIItemKind.Dig && !AIItemJudge.DigClear(kart, item, board.direction)) return;
            if (item.Kind == AIItemKind.Unknown && difficulty.aiAimedShots)
            {
                if (UnknownUse(kart, input.steer)) input.fire = true;
                return;
            }
            if (rng.NextFloat() < RandomFireChance) input.fire = true;
        }

        void SmartUse(Kart kart, AIItemProfile item, ref KartInput input, float dt)
        {
            aimTimer -= dt;
            if (aimTimer > 0f) return;
            aimTimer = Mathf.Lerp(SlowAimInterval, FastAimInterval, difficulty.aiPrecision);
            judge.ClearAim();
            if (judge.WorthFiring(kart, item, heldTime, input.steer)) input.fire = true;
        }

        bool UnknownUse(Kart kart, float steer) => heldDef.aiUsage switch
        {
            PowerupAiUsage.OffensiveForward => AIKartQueries.CountAhead(kart, OffensiveRange, OffensiveHalfWidth) > 0
                || (!AIKartQueries.IsLeading(kart) && rng.NextFloat() < OffensiveBlindChance),
            PowerupAiUsage.Defensive => false,
            PowerupAiUsage.Boost => AIKartQueries.OnStraight(kart, steer, board.direction),
            PowerupAiUsage.Protect => rng.NextFloat() < ProtectChance,
            _ => true,
        };

        void RearUse(Kart kart, AIItemProfile item, ref KartInput input, float dt)
        {
            if (!RearCapable(item) || lookBack.Elapsed < AILookBack.Warning) return;
            var trap = IsTrap(item);
            var go = lookBack.PlantLook
                ? AIKartQueries.NarrowRoad(kart, board.route, kart.Progress.PathDistance - board.direction * DropBehind)
                : item.ThrownBehind ? ThrowHitsBehind(kart, item) : RearTargetOrBlindDrop(kart, item, trap, dt);
            if (!go) return;
            input.fire = true;
            lookBack.CutShort(LookAfterRearUse);
        }

        bool ThrowHitsBehind(Kart kart, AIItemProfile item)
        {
            var t = kart.transform;
            var landing = t.position - t.forward * item.BackwardThrowRange;
            var reach = Mathf.Max(item.BlastRadius, ThrowHitMargin);
            var karts = Kart.All;
            for (var i = 0; i < karts.Count; i++)
            {
                var k = karts[i];
                if (k == kart || k.Eliminated || (difficulty.aiAimedShots && k.Effects.IsProtected)) continue;
                var at = k.transform.position + k.Physics.Body.linearVelocity * item.ThrowFlightTime - landing;
                if (at.x * at.x + at.z * at.z <= reach * reach && Mathf.Abs(at.y) < reach) return true;
            }
            return false;
        }

        bool RearTargetOrBlindDrop(Kart kart, AIItemProfile item, bool trap, float dt)
        {
            var seen = lookBack.SeenBehind;
            var aimed = seen != null && AILookBack.InRearLine(kart, seen, trap)
                && (!difficulty.aiAimedShots || (!seen.Effects.IsProtected && (!item.NeedsLineOfSight || AIKartQueries.LineOfSight(kart, seen))));
            var blind = trap && !plantNarrow && lookBack.Remaining <= dt && rng.NextFloat() < BlindDropChance;
            return aimed || blind;
        }
    }
}
