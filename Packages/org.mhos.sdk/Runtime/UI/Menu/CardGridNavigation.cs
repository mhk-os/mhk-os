using UnityEngine;
using UnityEngine.UIElements;

namespace MHK.UI
{
    /// <summary>
    /// Moves through a grid of cards by index. The built-in navigation skips columns because the cards overlap.
    /// </summary>
    internal static class CardGridNavigation
    {
        /// <summary>Null when the move leaves the grid.</summary>
        public static VisualElement Target(VisualElement grid, VisualElement card, NavigationMoveEvent.Direction direction)
        {
            var index = grid.IndexOf(card);
            var columns = Columns(grid);
            var next = direction switch
            {
                NavigationMoveEvent.Direction.Left => index - 1,
                NavigationMoveEvent.Direction.Right => index + 1,
                NavigationMoveEvent.Direction.Up => index - columns,
                NavigationMoveEvent.Direction.Down => Below(grid, index, columns),
                _ => -1
            };
            return next >= 0 && next < grid.childCount ? grid[next] : null;
        }

        public static bool EndsRow(VisualElement grid, VisualElement card)
        {
            var index = grid.IndexOf(card);
            var columns = Columns(grid);
            return index == grid.childCount - 1 || index % columns == columns - 1;
        }

        /// <summary>Focuses the target and ends the move. Null keeps the focus.</summary>
        public static void Move(NavigationMoveEvent e, VisualElement target)
        {
            target?.Focus();
            e.StopPropagation();
            if (e.target is VisualElement from) from.focusController?.IgnoreEvent(e);
        }

        static int Below(VisualElement grid, int index, int columns)
        {
            var below = index + columns;
            if (below < grid.childCount) return below;
            var lastRowStart = (grid.childCount - 1) / columns * columns;
            return index < lastRowStart ? grid.childCount - 1 : -1;
        }

        static int Columns(VisualElement grid)
        {
            var top = grid[0].layout.y;
            var columns = 1;
            while (columns < grid.childCount && Mathf.Approximately(grid[columns].layout.y, top)) columns++;
            return columns;
        }
    }
}
