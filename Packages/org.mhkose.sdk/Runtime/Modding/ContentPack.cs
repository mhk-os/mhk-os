using System.Collections.Generic;
using UnityEngine;

namespace MHK.Modding
{
    /// <summary>Another pack that a pack needs in online races.</summary>
    [System.Serializable]
    public struct GameplayDependency
    {
        [Tooltip("Pack Id of the other pack.")]
        public string packId;
        [Tooltip("Gameplay Version the other pack must have.")]
        [Min(1)] public int version;
    }

    /// <summary>A mod, or a part of one. It lists the content that the mod adds to the game.</summary>
    [CreateAssetMenu(menuName = "MHK/Content Pack", fileName = "ContentPack")]
    public class ContentPack : ScriptableObject
    {
        [Tooltip("Unique id of the pack. The ids of its content should start with it, for example mymod.track1.")]
        public string packId;
        [Tooltip("Name shown in the Mods screen.")]
        public string title;
        [Tooltip("Who made the pack.")]
        public string author;
        [Tooltip("Commit the pack was built from. The mod build fills it in, so leave it empty.")]
        public string version;
        [Min(1), Tooltip("Raise this when a change affects how races play out. Leave it alone for new art or sounds.")]
        public int gameplayVersion = 1;
        [Tooltip("Other packs this one needs to race online. Leave out optional cosmetics.")]
        public List<GameplayDependency> gameplayDependencies = new();
        [Tooltip("Text about the pack for the Mods screen.")]
        [TextArea] public string description;
        [Tooltip("Where the mod starts in the load order. If two mods use the same content id, the one with the higher number " +
                 "wins. Players can change the order.")]
        public int loadOrder;
        [Tooltip("Packs that are part of this one. They are switched on and off together with it and don't show up in the " +
                 "Mods screen.")]
        public List<ContentPack> includes = new();
        [Tooltip("Logo shown in the Mods screen.")]
        public Texture2D logo;
        [Tooltip("Song added to the default main menu playlist. The file must be in the pack's Music folder.")]
        public AudioClip menuMusic;
        [Tooltip("Sound of clicking a menu button.")]
        public AudioClip uiClick;
        [Tooltip("Look of the item boxes on tracks that have this pack as their Source Game. Leave the model empty for the " +
                 "default look.")]
        public Powerups.ItemBoxAppearance itemBoxLook = new();

        [Header("Default race sounds")]
        [Tooltip("Other packs that are missing a sound use the one from this pack first.")]
        public bool preferredDefaults;
        [Tooltip("Looping engine sound for karts that have none.")]
        public AudioClip engineLoop;
        [Tooltip("Looping sound of skidding tyres. It gets louder the more the kart slides.")]
        public AudioClip skidLoop;
        [Tooltip("Sound of a hard collision.")]
        public AudioClip crashSound;
        [Tooltip("Sound of a kart coming back onto the track.")]
        public AudioClip respawnSound;
        [Tooltip("Sound of a kart falling off the track or into a hole. It replaces the sound of the fall effect.")]
        public AudioClip fallSound;
        [Tooltip("Sound of a kart being squashed. The driver's pack is asked first, then the kart's. It replaces the sound of " +
                 "the effect unless the effect has Own Squash Sound turned on.")]
        public AudioClip squashSound;
        [Tooltip("Sound of a kart landing after a jump.")]
        public AudioClip landSound;
        [Tooltip("Sound played for each number of the countdown.")]
        public AudioClip countdownSound;
        [Tooltip("Sound played when the race starts.")]
        public AudioClip goSound;
        [Tooltip("Sound of driving through an item box.")]
        public AudioClip itemPickupSound;
        [Tooltip("Sound of a light bump or scrape. Crash Sound is used if this is empty.")]
        public AudioClip scratchSound;
        [Tooltip("Looping sound of driving off the road. It gets louder with speed. Surfaces with a sound of their own " +
                 "don't use it.")]
        public AudioClip offroadLoop;
        [Tooltip("Cheering crowd when a player finishes in the top three.")]
        public AudioClip finishCheerSound;
        [Tooltip("Booing crowd when a player finishes below third place or is knocked out.")]
        public AudioClip finishBooSound;

        [Tooltip("Everything the pack adds to the game. Content that isn't in this list doesn't load.")]
        public List<ContentDefinition> content = new();

        [Header("Build stamp")]
        [Tooltip("API level of the SDK that built the mod. The game only loads mods with a matching level. It is 0 in the project.")]
        public int sdkApi;
        [Tooltip("Commit of the SDK that built the mod. It is empty in the project.")]
        public string sdkVersion;
        [Tooltip("Unity version that built the mod.")]
        public string unityVersion;
        [Tooltip("Platform the mod was built for, such as StandaloneOSX or Android.")]
        public string buildTarget;
        [Tooltip("List of the textures and sounds that players can replace. The mod build creates it.")]
        public MHK.Assets.PackAssetIndex assetIndex;

        /// <summary>
        /// Finds a shared asset such as a sound. Looks in <paramref name="owner"/> first, then in packs with
        /// <see cref="preferredDefaults"/>, then in any other pack.
        /// </summary>
        public static T Find<T>(IEnumerable<ContentPack> packs, System.Func<ContentPack, T> pick, ContentPack owner = null) where T : Object
        {
            if (owner != null)
            {
                var own = pick(owner);
                if (own != null) return own;
            }
            T fallback = null;
            foreach (var p in packs)
            {
                var c = pick(p);
                if (c == null) continue;
                if (p.preferredDefaults) return c;
                if (fallback == null) fallback = c;
            }
            return fallback;
        }

        public IEnumerable<ContentPack> SelfAndIncluded()
        {
            var seen = new HashSet<ContentPack>();
            var stack = new Stack<ContentPack>();
            stack.Push(this);
            while (stack.Count > 0)
            {
                var p = stack.Pop();
                if (p == null || !seen.Add(p)) continue;
                yield return p;
                for (var i = p.includes.Count - 1; i >= 0; i--) stack.Push(p.includes[i]);
            }
        }

        public int TotalContentCount
        {
            get
            {
                var n = 0;
                foreach (var p in SelfAndIncluded()) n += p.content.Count;
                return n;
            }
        }

        public IEnumerable<T> GetAll<T>() where T : ContentDefinition
        {
            foreach (var c in content)
                if (c is T t) yield return t;
        }

        public IEnumerable<T> GetAllIncluded<T>() where T : ContentDefinition
        {
            foreach (var p in SelfAndIncluded())
            foreach (var d in p.GetAll<T>())
                yield return d;
        }
    }
}
