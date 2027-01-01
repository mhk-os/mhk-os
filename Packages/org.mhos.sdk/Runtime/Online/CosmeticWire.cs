using System.Collections.Generic;
using MHK.Cosmetics;
using UnityEngine;

namespace MHK.Online
{
    /// <summary>Reads and writes a racer's cosmetics as a list of content ids with an RGBA colour.</summary>
    public static class CosmeticWire
    {
        /// <summary>Most cosmetics one racer can send.</summary>
        public const int MaxCosmetics = 8;
        const int MinEntryBytes = 5;

        /// <summary>Leaves out cosmetics over the limit and ids the server does not accept. Null writes an empty list.</summary>
        public static void Write(WireWriter w, IReadOnlyList<CosmeticChoice> cosmetics, int maxIdBytes)
        {
            var sent = new List<CosmeticChoice>(MaxCosmetics);
            if (cosmetics != null)
                foreach (var c in cosmetics)
                    if (sent.Count < MaxCosmetics && ContentManifests.IsContentId(c.id) && c.id.Length <= maxIdBytes) sent.Add(c);
            w.ListCount(sent.Count, MaxCosmetics);
            foreach (var c in sent)
            {
                w.String(c.id, maxIdBytes);
                w.U8(c.color.r);
                w.U8(c.color.g);
                w.U8(c.color.b);
                w.U8(c.color.a);
            }
        }

        public static List<CosmeticChoice> Read(WireReader r, int maxIdBytes)
        {
            var count = r.ListCount(MaxCosmetics, MinEntryBytes);
            var cosmetics = new List<CosmeticChoice>(count);
            for (var i = 0; i < count; i++)
                cosmetics.Add(new CosmeticChoice(r.String(maxIdBytes), new Color32(r.U8(), r.U8(), r.U8(), r.U8())));
            return cosmetics;
        }
    }
}
