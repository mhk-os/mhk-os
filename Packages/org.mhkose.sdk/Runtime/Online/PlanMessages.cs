using System.Collections.Generic;
using UnityEngine;

namespace MHK.Online
{
    public struct BridgeInfo
    {
        public string id;
        public Vector3 start, end;
        public int triggerMs, dropMs;
    }

    public sealed partial class RaceLoaded
    {
        public uint revision;
        public string trackId = "", course = "", problem = "";
        public List<BridgeInfo> bridges = new();
        public int battleLoadMs;
        public List<ContactRule> contactRules = new();

        void WriteDeclaration(WireWriter w)
        {
            w.U32(revision);
            w.String(trackId, RaceProtocol.MaxContentId);
            w.String(course, RaceProtocol.MaxCourse);
            w.String(LobbyWire.Clip(problem, RaceProtocol.MaxPlanProblem), RaceProtocol.MaxPlanProblem);
            foreach (var box in boxes) w.String(box.id, RaceProtocol.MaxContentId);
            w.ListCount(bridges.Count, RaceProtocol.MaxBridges);
            foreach (var b in bridges)
            {
                w.String(b.id, RaceProtocol.MaxContentId);
                RaceWire.Vec3(w, b.start);
                RaceWire.Vec3(w, b.end);
                w.U16((ushort)b.triggerMs);
                w.U16((ushort)b.dropMs);
            }
            w.U16((ushort)battleLoadMs);
            foreach (var item in pool) w.U16((ushort)item.cooldownMs);
            w.ListCount(contactRules.Count, RaceProtocol.MaxPool);
            foreach (var rule in contactRules) rule.Write(w);
        }

        void ReadDeclaration(WireReader r)
        {
            revision = r.U32();
            trackId = r.String(RaceProtocol.MaxContentId);
            course = r.String(RaceProtocol.MaxCourse);
            problem = r.String(RaceProtocol.MaxPlanProblem);
            foreach (var box in boxes) box.id = r.String(RaceProtocol.MaxContentId);
            var n = r.ListCount(RaceProtocol.MaxBridges, 29);
            for (var i = 0; i < n; i++) bridges.Add(new BridgeInfo
            {
                id = r.String(RaceProtocol.MaxContentId), start = RaceWire.Vec3(r), end = RaceWire.Vec3(r),
                triggerMs = r.U16(), dropMs = r.U16(),
            });
            battleLoadMs = r.U16();
            foreach (var item in pool) item.cooldownMs = r.U16();
            n = r.ListCount(RaceProtocol.MaxPool, 26);
            for (var i = 0; i < n; i++) contactRules.Add(ContactRule.Read(r));
        }
    }

    /// <summary>The race every client has to agree on. Other messages refer to boxes, bridges and effects by their position in its lists.</summary>
    public sealed class RacePlan : IRacePush
    {
        public ushort Type => RaceProtocol.RacePlan;
        public long RaceId => declaration.raceId;
        public RaceLoaded declaration;
        public ulong seed;
        public int mode, engineClass, finishWait;
        public bool items, endAtLine, ghostItems, slipstream;
        public Core.RacerCollisionMode racerCollisions;
        public List<RaceOdds> itemOdds;
        public List<RaceSlot> grid;

        public static RacePlan Read(WireReader r)
        {
            var plan = new RacePlan
            {
                declaration = RaceLoaded.Read(r), seed = r.U64(), mode = r.U8(), engineClass = r.U8(), items = r.Bool(),
                itemOdds = RaceWire.Odds(r), finishWait = r.U16(), endAtLine = r.Bool(), ghostItems = r.Bool(), slipstream = r.Bool(),
            };
            var count = r.ListCount(RaceProtocol.MaxRacers, 15);
            plan.grid = new List<RaceSlot>(count);
            for (var i = 0; i < count; i++) plan.grid.Add(RaceSlot.Read(r));
            plan.racerCollisions = LobbyWire.RacerCollisions(r);
            return plan;
        }
    }

    /// <summary>Answer to a <see cref="RacePlan"/>. An empty problem means this client accepts it.</summary>
    public sealed class PlanAck : IRaceNotify
    {
        public ushort Type => RaceProtocol.PlanAck;
        public long raceId;
        public uint revision;
        public string problem;
        public Core.RacerCollisionMode racerCollisions;

        public void Write(WireWriter w)
        {
            w.I64(raceId);
            w.U32(revision);
            w.String(LobbyWire.Clip(problem, RaceProtocol.MaxPlanProblem), RaceProtocol.MaxPlanProblem);
            LobbyWire.RacerCollisions(w, racerCollisions);
        }
    }
}
