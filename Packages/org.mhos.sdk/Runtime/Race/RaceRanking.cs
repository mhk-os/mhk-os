using System.Collections.Generic;
using MHK.Karts;

namespace MHK.Race
{
    /// <summary>Sorts the karts by race position. Battles and Last Man Standing bring their own order.</summary>
    sealed class RaceRanking : IComparer<Kart>
    {
        readonly List<Kart> order = new();
        IComparer<Kart> modeOrder;

        public IReadOnlyList<Kart> Order => order;

        /// <summary>Also writes the new position to every racer. Runs each frame, so it must not allocate.</summary>
        public void Update(IReadOnlyList<Kart> karts, IComparer<Kart> rules)
        {
            order.Clear();
            for (var i = 0; i < karts.Count; i++) order.Add(karts[i]);
            modeOrder = rules;
            order.Sort(this);
            for (var i = 0; i < order.Count; i++) order[i].Progress.Position = i + 1;
        }

        public int Compare(Kart a, Kart b)
        {
            if (modeOrder != null) return modeOrder.Compare(a, b);
            var pa = a.Progress;
            var pb = b.Progress;
            if (pa.Finished && pb.Finished)
            {
                var byLaps = pb.FinishedLaps.CompareTo(pa.FinishedLaps);
                return byLaps != 0 ? byLaps : pa.FinishTime.CompareTo(pb.FinishTime);
            }
            if (pa.Finished) return -1;
            if (pb.Finished) return 1;
            return pb.RaceDistance.CompareTo(pa.RaceDistance);
        }
    }
}
