using MHK.Core;
using UnityEngine;

namespace MHK.Online
{
    public sealed partial class OnlineRace
    {
        public uint EventCursor { get; private set; }
        public bool Recovering { get; private set; }
        string raceServer;
        float resumeDeadline;
        bool requestingResume;
        Finished pendingFinish;

        internal bool CanResume => !ending && !LocalLeft && Results == null && OnlineService.Username != null &&
            raceServer == OnlineService.EndpointText && (!OnlineService.IsLoggedIn || OnlineService.Account.id == (ulong)Setup.grid[LocalSlot].accountId);

        void BeginRecovery()
        {
            if (Recovering) return;
            Recovering = true;
            resumeDeadline = Time.realtimeSinceStartup + 15f;
        }

        void UpdateConnection()
        {
            if (ending || Results != null) return;
            if (!OnlineService.IsLoggedIn) BeginRecovery();
            if (!Recovering) return;
            if (!CanResume || Time.realtimeSinceStartup >= resumeDeadline)
            {
                OnlineLobby.LostRace();
                return;
            }
            if (OnlineService.IsLoggedIn && !requestingResume) ResumeAsync().LogExceptionsAndForget();
        }

        async Awaitable ResumeAsync()
        {
            requestingResume = true;
            var result = await OnlineLobby.EnsureContent();
            if (result.Ok && Recovering && CanResume && OnlineService.IsLoggedIn)
            {
                result = await OnlineService.Call(RaceRecovery.Resume, w =>
                {
                    w.I64(RaceId);
                    w.U64(Setup.udpToken);
                    w.U32(EventCursor);
                }, true);
            }
            requestingResume = false;
            if (!ending && Recovering && !result.Ok && OnlineService.IsLoggedIn) OnlineLobby.LostRace();
        }

        void ReceiveEvent(WireReader r)
        {
            var push = RaceRecovery.ReadEvent(r, out var cursor);
            if (push.RaceId != RaceId || cursor <= EventCursor || Recovering) return;
            if (cursor != EventCursor + 1)
            {
                BeginRecovery();
                return;
            }
            EventCursor = cursor;
            Handle(push);
        }

        void Restore(RaceRecovery m)
        {
            if (m.raceId != RaceId || m.epoch < Epoch || m.cursor < EventCursor) return;
            if (Recovering != m.reconnected) return;
            if (m.cursor - EventCursor != m.events.Length)
            {
                BeginRecovery();
                return;
            }
            if (m.goMs != 0 && (PlanRevision == 0 || m.planRevision != PlanRevision))
            {
                OnlineLobby.LostRace();
                return;
            }
            if (m.epoch != Epoch || m.aiHost != AiHostSlot) ChangeAiHost(m.aiHost, m.epoch);
            if (m.goMs != 0 && !HasGo) Handle(new RaceGo { raceId = RaceId, goMs = m.goMs });
            // Replay first. The snapshot already includes the resulting health, charges and timers.
            foreach (var push in m.events)
            {
                EventCursor++;
                Handle(push);
                if (ending) return;
            }
            foreach (var k in m.karts)
            {
                if (k.state != null) RestoreMotion(k.slot, k.state);
                RestoreInventory(k.slot, k.powerupId, k.charges, k.usableAt, k.lastPickup, k.revision, k.lastUseId);
                ClearContactEffects(k.slot);
                foreach (var effect in k.effects) RestoreEffect(k.slot, effect.id, effect.useId, effect.attacker, effect.expires);
            }
            for (var i = 0; i < m.boxFreeAt.Length; i++) RestoreBox(i, m.boxFreeAt[i]);
            CompleteMotionRecovery();
            Recovering = false;
            if (!m.loaded && Loaded != null) Notify(Loaded);
            if (pendingFinish != null)
            {
                Notify(pendingFinish);
                pendingFinish = null;
            }
        }
    }
}
