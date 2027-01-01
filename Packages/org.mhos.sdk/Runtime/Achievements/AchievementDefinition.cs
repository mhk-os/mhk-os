using System.Collections.Generic;
using MHK.Modding;
using UnityEngine;

namespace MHK.Achievements
{
    /// <summary>How an achievement measures its goal.</summary>
    public enum AchievementGoalKind
    {
        [Tooltip("Adds up the stats until they reach the target.")]
        Counter,
        [Tooltip("Needs one of the stats to reach the target.")]
        Maximum,
        [Tooltip("Needs a set of items, such as every track of a pack.")]
        Collection,
    }

    /// <summary>What a Collection achievement collects.</summary>
    public enum AchievementCollect
    {
        [Tooltip("Tracks that can host races.")]
        RaceTrack,
        [Tooltip("Arenas that can host battles.")]
        BattleArena,
        [Tooltip("Championships.")]
        Cup,
    }

    /// <summary>
    /// An achievement with a goal based on the player's stats. It only shows while every pack it needs is loaded, and
    /// players keep it once it is unlocked.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Content/Achievement", fileName = "Achievement")]
    public class AchievementDefinition : ContentDefinition
    {
        [Tooltip("Tells the player how to unlock the achievement.")]
        [TextArea] public string description;
        [Tooltip("Name of the Material icon to show when there is no icon texture, for example emoji_events.")]
        public string iconName = "emoji_events";
        [Tooltip("Hides the description, and the progress until the achievement is unlocked.")]
        public bool secret;
        [Tooltip("Position in the achievements list, lowest first. Equal numbers are sorted by title.")]
        public int order;

        [Header("Goal")]
        [Tooltip("How the goal is measured.")]
        public AchievementGoalKind kind;
        [Tooltip("Ids of the stats to measure. Used by Counter and Maximum.")]
        public List<string> stats = new();
        [Tooltip("Value to reach. For a Collection it is the number of items, and 0 means all of them.")]
        public long target = 1;
        [Tooltip("Id of the stat that holds the collected items, for example tracks.finished. Used by Collection.")]
        public string stat;
        [Tooltip("Kind of content to collect from the required packs. Used by Collection.")]
        public AchievementCollect collect;
        [Tooltip("Ids of the packs that must be loaded for the achievement to show.")]
        public List<string> requiredPacks = new();

        [Header("Progress text")]
        [Tooltip("Unit shown after the progress, for example km. Empty shows none.")]
        public string unit;
        [Tooltip("Progress is multiplied by this before it is shown. 0.001 shows metres as kilometres.")]
        public float displayScale = 1f;
    }
}
