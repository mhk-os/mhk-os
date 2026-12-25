using System.Collections.Generic;
using MHK.Modding;
using UnityEngine;

namespace MHK.Achievements
{
    /// <summary>
    /// Adds content of your pack to another pack's achievement. The achievement then stays hidden whenever your pack
    /// isn't loaded.
    /// </summary>
    [CreateAssetMenu(menuName = "MHK/Content/Achievement Part", fileName = "AchievementPart")]
    public class AchievementPartDefinition : ContentDefinition
    {
        [Tooltip("Id of the achievement to add to.")]
        public string achievement;
        [Tooltip("Adds all content of this pack that the achievement collects.")]
        public bool collectOwnPack = true;
        [Tooltip("Ids of more tracks or championships to collect.")]
        public List<string> items = new();
    }
}
