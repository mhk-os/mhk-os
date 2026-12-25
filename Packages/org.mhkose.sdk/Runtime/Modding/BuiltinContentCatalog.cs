using System.Collections.Generic;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>Lists the packs built into the game. They load before all mods and can't be disabled.</summary>
    [CreateAssetMenu(menuName = "MHK/Builtin Content Catalog", fileName = "BuiltinContent")]
    public class BuiltinContentCatalog : ScriptableObject
    {
        public List<ContentPack> packs = new();

        public IEnumerable<ContentPack> RootPacks()
        {
            foreach (var p in packs)
                if (p != null) yield return p;
        }

        public IEnumerable<ContentPack> AllPacks()
        {
            foreach (var root in RootPacks())
            foreach (var p in root.SelfAndIncluded())
                yield return p;
        }
    }
}
