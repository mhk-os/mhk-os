using System;
using UnityEngine;

namespace MHK.Cosmetics
{
    /// <summary>A cosmetic and its colour. The field names are JSON keys in saved settings and online messages, so never rename them.</summary>
    [Serializable]
    public struct CosmeticChoice
    {
        public string id;
        public Color32 color;

        public CosmeticChoice(string id, Color32 color)
        {
            this.id = id;
            this.color = color;
        }
    }
}
