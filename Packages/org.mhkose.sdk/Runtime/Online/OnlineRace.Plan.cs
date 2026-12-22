using System;
using System.Collections.Generic;
using MHK.Core;
using MHK.Modding;
using MHK.Powerups;
using Unity.Scripting.LifecycleManagement;

namespace MHK.Online
{
    public sealed partial class OnlineRace
    {
        [AutoStaticsCleanup] static string planProblem;

        /// <summary>Zero until this client has resolved the server's complete mapping.</summary>
        public uint PlanRevision { get; private set; }

        /// <summary>The lobby displays a canceled start's reason once, even if the race scene never loaded.</summary>
        public static string TakePlanProblem()
        {
            var problem = planProblem;
            planProblem = null;
            return problem;
        }

        internal void ReportLoadProblem(string problem)
        {
            planProblem = problem;
            Loaded = new RaceLoaded { raceId = RaceId, revision = Setup.revision, trackId = Setup.trackId, problem = problem };
            Notify(Loaded);
        }

        internal string GridProblem()
        {
            var content = GameRoot.Instance.Content;
            foreach (var slot in Setup.grid)
            {
                var character = content.Get<CharacterDefinition>(slot.characterId);
                if (character == null) return $"Missing character {slot.characterId}";
                if (string.IsNullOrEmpty(slot.kartId))
                {
                    if (character.defaultKart != null && content.Get<KartDefinition>(character.defaultKart.Id) == character.defaultKart) continue;
                    if (character.racesWithoutKart && content.Get<KartDefinition>(KartDefinition.NoKartId) != null) continue;
                    return $"Missing default kart for {slot.characterId}. Select a kart before starting.";
                }
                var kart = content.Get<KartDefinition>(slot.kartId);
                if (kart == null) return $"Missing kart {slot.kartId}";
                if (kart.IsNoKart && !character.racesWithoutKart) return $"{slot.characterId} cannot race without a kart.";
            }
            return null;
        }

        void AcceptPlan(RacePlan plan)
        {
            var declaration = plan.declaration;
            if (LocalLeft || declaration.revision == 0 || declaration.revision != Setup.revision) return;
            // A rejoin may repeat the push if the connection broke before the ACK reached the server.
            var problem = PlanRevision == declaration.revision ? null : ResolvePlan(plan);
            if (problem == null && PlanRevision == 0)
            {
                Loaded = declaration;
                IndexEffects(Loaded.effects);
                PlanRevision = declaration.revision;
            }
            Notify(new PlanAck { raceId = RaceId, revision = declaration.revision, problem = problem, racerCollisions = Setup.racerCollisions });
        }

        string ResolvePlan(RacePlan plan)
        {
            var d = plan.declaration;
            if (Loaded == null) return "Track has not loaded";
            if (d.trackId != Loaded.trackId || d.trackVersion != Loaded.trackVersion || d.variant != Loaded.variant ||
                d.course != Loaded.course || d.laps != Loaded.laps)
                return $"Different track, variant or lap count for {d.trackId} ({d.variant})";
            if (plan.seed != Setup.seed || plan.mode != Setup.mode || plan.engineClass != Setup.engineClass || plan.items != Setup.items ||
                plan.finishWait != Setup.finishWait || plan.ghostItems != Setup.ghostItems || plan.endAtLine != Setup.endAtLine ||
                plan.slipstream != Setup.slipstream || plan.racerCollisions != Setup.racerCollisions || plan.itemOdds.Count != Setup.itemOdds.Count ||
                !d.rules.Equals(Loaded.rules) || d.battleLoadMs != Loaded.battleLoadMs) return "Different race rules";
            for (var i = 0; i < plan.itemOdds.Count; i++)
                if (!plan.itemOdds[i].Equals(Setup.itemOdds[i])) return $"Different item setting for {plan.itemOdds[i].powerupId}";
            if (plan.grid.Count != Setup.grid.Count) return "Different race grid";
            for (var i = 0; i < plan.grid.Count; i++)
            {
                var a = Setup.grid[i];
                var b = plan.grid[i];
                if (a.slot != b.slot || a.ai != b.ai || a.accountId != b.accountId || a.characterId != b.characterId || a.kartId != b.kartId)
                    return $"Different grid slot {i}: {b.characterId}, {b.kartId}";
            }
            var content = GameRoot.Instance.Content;
            var effects = new HashSet<string>(Loaded.effects, StringComparer.Ordinal);
            foreach (var id in d.effects)
                if (!effects.Remove(id) || content.Get<StatusEffectDefinition>(id) == null) return $"Missing or repeated effect {id}";
            foreach (var extra in effects) return $"Unexpected effect {extra}";
            foreach (var entry in d.pool)
                if (content.Get<PowerupDefinition>(entry.powerupId) == null) return $"Missing powerup {entry.powerupId}";
            foreach (var special in d.specials)
                if (content.Get<PowerupDefinition>(special.powerupId) == null) return $"Missing special {special.powerupId}";
            foreach (var id in d.specialPool)
                if (content.Get<PowerupDefinition>(id) == null) return $"Missing special {id}";
            foreach (var id in d.randomSpecials)
                if (content.Get<PowerupDefinition>(id) == null) return $"Missing random special {id}";
            foreach (var box in d.boxes)
            {
                var id = box.fixedContent;
                if (!string.IsNullOrEmpty(id) && id[0] != '@' && content.Get<ContentDefinition>(id) is not (StatusEffectDefinition or PowerupDefinition))
                    return $"Missing fixed pickup {id} on box {box.id}";
            }
            if (d.contactRules.Count != Loaded.contactRules.Count) return "Different contact rules";
            for (var i = 0; i < d.contactRules.Count; i++)
                if (!d.contactRules[i].Equals(Loaded.contactRules[i])) return $"Unsupported contact rule for {d.contactRules[i].powerupId}";
            return OnlineItems.ApplyPlan(d);
        }
    }
}
