using MHK.Race;
using UnityEngine;

namespace MHK.Powerups
{
    /// <summary>
    /// One continuous piece of an item's motion. Resolve contacts on [From, To] first. Only if it reached To
    /// can the item cross the aperture and spend the rest of the same step on the other side.
    /// </summary>
    internal struct ItemSweep
    {
        readonly TrackRuntime track;
        Vector3 end;
        int crossings;
        public Vector3 From { get; private set; }
        public Vector3 To { get; private set; }
        public TrackZone Gate { get; private set; }

        public ItemSweep(Vector3 from, Vector3 to) : this()
        {
            track = TrackRuntime.Current;
            Split(from, to);
        }

        void Split(Vector3 from, Vector3 to)
        {
            From = from;
            end = to;
            if (track != null && track.TryCrossPortal(from, to, out var gate, out var fraction))
            {
                To = Vector3.LerpUnclamped(from, to, fraction);
                // Bound coincident or cyclic links, including a zero-length transition back into the same gate.
                Gate = crossings < track.Portals.Count ? gate : null;
            }
            else
            {
                To = to;
                Gate = null;
            }
        }

        public bool Next(PowerupBehaviour item = null)
        {
            if (Gate == null) return false;
            var exit = Gate.ThroughPortal(To);
            if (item != null) item.CrossPortal(Gate, exit);
            crossings++;
            Split(exit, exit + Gate.PortalRotation * (end - To));
            return true;
        }

        public static Vector3 Map(Vector3 from, Vector3 to, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            var sweep = new ItemSweep(from, to);
            while (sweep.Gate != null)
            {
                rotation = sweep.Gate.PortalRotation * rotation;
                sweep.Next();
            }
            return sweep.To;
        }

        public static Vector3 Before(TrackZone gate, Vector3 point) =>
            gate.transform.position + Quaternion.Inverse(gate.PortalRotation) * (point - gate.respawnPoint.position);

        // Unfold an exit-side target into the approaching item's frame. A direct bearing is valid only through
        // the aperture. A locked hunter outside that cone must first centre up, not fly diagonally across the void.
        public static TrackZone Unfold(Vector3 from, ref Vector3 target) =>
            Unfold(from, ref target, false, out _);

        public static TrackZone Aim(Vector3 from, ref Vector3 target, out float range) =>
            Unfold(from, ref target, true, out range);

        static TrackZone Unfold(Vector3 from, ref Vector3 target, bool steering, out float range)
        {
            var track = TrackRuntime.Current;
            var destination = target;
            range = Vector3.Distance(from, destination);
            if (track == null || track.Portals.Count == 0) return null;
            TrackZone link = null;
            var gates = track.Portals;
            for (var i = 0; i < gates.Count; i++)
            {
                var gate = gates[i];
                if (!gate.isActiveAndEnabled) continue;
                var entry = gate.transform;
                var exit = gate.respawnPoint;
                if (Vector3.Dot(entry.position - from, entry.forward) < 0f) continue;
                var aim = Before(gate, destination);
                var length = Vector3.Distance(from, aim);
                if (length >= range) continue;
                if (!gate.TryCrossing(from, aim, out _))
                {
                    if (!steering) continue;
                    length = Vector3.Distance(from, entry.position) + Vector3.Distance(exit.position, destination);
                    if (length >= range || !gate.TryCrossing(entry.position - entry.forward, entry.position + entry.forward, out _)) continue;
                    aim = entry.position + entry.forward;
                }
                range = length;
                link = gate;
                target = aim;
            }
            return link;
        }

        // The authored path includes the undriven connection. Walk only the segments in the look-ahead window
        // to find the crossing, even if the next node lies in a bend beyond the entrance.
        public static TrackZone Ahead(TrackPath path, float d, float metres, out float distance)
        {
            distance = 0f;
            var track = TrackRuntime.Current;
            if (track == null || track.Portals.Count == 0 || metres == 0f) return null;
            var from = path.GetPoint(d);
            var step = metres > 0f ? 1 : -1;
            var node = path.SegmentAt(d) + (step > 0 ? 1 : 0);
            var range = Mathf.Abs(metres);
            for (var i = 0; i <= path.Count; i++, node += step)
            {
                if (!path.closed && (node < 0 || node >= path.Count)) break;
                var to = path.GetNodePosition(node);
                var length = Vector3.Distance(from, to);
                if (track.TryCrossPortal(from, to, out var gate, out var fraction))
                {
                    distance += length * fraction;
                    return distance <= range ? gate : null;
                }
                distance += length;
                if (distance >= range) break;
                from = to;
            }
            return null;
        }

        public static float Destination(TrackPath path, float d, float metres, out TrackZone gate)
        {
            gate = Ahead(path, d, metres, out var approach);
            if (gate == null) return d + metres;
            return path.Project(gate.respawnPoint.position) + metres - Mathf.Sign(metres) * approach;
        }

        public static Vector3 PathAim(TrackPath path, float d, float metres)
        {
            var gate = Ahead(path, d, metres, out var distance);
            if (gate == null) return path.GetPoint(d + metres);
            return path.GetPoint(d + Mathf.Sign(metres) * distance) + gate.transform.forward * (Mathf.Abs(metres) - distance);
        }
    }
}
