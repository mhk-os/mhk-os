using System.Collections.Generic;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>
    /// Base of everything a mod can add, such as karts and tracks. To replace content from another mod, give yours the same id.
    /// </summary>
    public abstract class ContentDefinition : ScriptableObject
    {
        [Tooltip("Unique id that starts with the pack id, for example mymod.kart1. Leave it empty to use the file name.")]
        [SerializeField] string id;
        [Tooltip("Name shown to players. Leave it empty to show the id.")]
        [SerializeField] string displayName;
        [Tooltip("Pack id of the game or mod this belongs to. Menus use it to group and filter content.")]
        [SerializeField] string sourceGame;
        [Tooltip("Picture shown in menus.")]
        [SerializeField] Texture2D icon;
        [Tooltip("Keeps this out of the menus. Other content can still use it.")]
        [SerializeField] bool hidden;

        public string Id => string.IsNullOrEmpty(id) ? name : id;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? Id : displayName;
        public string SourceGame => sourceGame;
        public Texture2D Icon => icon;
        public bool Hidden => hidden;

        /// <summary>The pack this was loaded from, null until it is registered.</summary>
        public ContentPack OwnerPack { get; internal set; }

        public string OwnerPackId => OwnerPack != null ? OwnerPack.packId : "";

        public string OwnerPackCommit => OwnerPack != null ? OwnerPack.version : "";

        Dictionary<string, string[]> unresolvedReferences;

        /// <summary>
        /// The ids a field referred to before the loader removed some of them because their pack isn't loaded. False if
        /// nothing was removed.
        /// </summary>
        internal bool TryGetUnresolved(string field, out string[] declaredIds)
        {
            declaredIds = null;
            return unresolvedReferences != null && unresolvedReferences.TryGetValue(field, out declaredIds);
        }

        /// <summary>Remembers the ids of a field. Only the first call per field counts, so call it before removing anything.</summary>
        internal void RecordUnresolved(string field, string[] declaredIds)
        {
            unresolvedReferences ??= new Dictionary<string, string[]>();
            unresolvedReferences.TryAdd(field, declaredIds);
        }

#if UNITY_EDITOR
        public void EditorSetIcon(Texture2D tex) => icon = tex;
#endif
    }
}
