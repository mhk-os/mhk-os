using System;
using System.Collections.Generic;

namespace MHK.Core
{
    /// <summary>Switches one item on or off. A percentage above 0 means on, because older saves stored percentages.</summary>
    [Serializable]
    public struct PowerupOdds
    {
        public string id;
        public float percent;

        public bool Enabled => percent > 0f;

        public PowerupOdds(string id, bool enabled) : this(id, enabled ? 100f : 0f) { }

        public PowerupOdds(string id, float percent)
        {
            this.id = id;
            this.percent = percent;
        }

        public static void Normalize(List<PowerupOdds> odds)
        {
            for (var i = 0; i < odds.Count; i++)
                odds[i] = new PowerupOdds(odds[i].id, odds[i].Enabled);
        }
    }
}
