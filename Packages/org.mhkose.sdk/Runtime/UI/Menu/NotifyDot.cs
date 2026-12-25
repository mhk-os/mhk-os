using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>Small dot that marks an update in red and a running download in blue.</summary>
    public static class NotifyDot
    {
        /// <summary>The dot is a background image because a child element would change the size of the chip.</summary>
        public static void ShowOnChip(VisualElement chip, bool update) => chip?.EnableInClassList("notify-update", update);

        public static void Show(VisualElement dot, bool update, bool downloading)
        {
            if (dot == null) return;
            dot.EnableInClassList("on", update || downloading);
            dot.EnableInClassList("downloading", downloading);
        }
    }
}
