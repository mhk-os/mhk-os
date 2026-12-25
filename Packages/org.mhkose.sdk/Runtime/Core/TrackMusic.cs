using System;
using System.Collections.Generic;
using UnityEngine;

namespace MHK.Core
{
    /// <summary>The player's own playlist for one track.</summary>
    [Serializable]
    public class TrackMusic
    {
        public string trackId;
        [Tooltip("Music paths in play order. When empty the track plays its own music, unless Empty is on.")]
        public List<string> songs = new();
        [Tooltip("Plays the songs in random order.")]
        public bool shuffle;
        [Tooltip("Races without music when there are no songs.")]
        public bool empty;

        /// <summary>True when the entry can be dropped.</summary>
        public bool IsDefault => songs.Count == 0 && !shuffle && !empty;
    }
}
