using System;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A grid that is told how high the room for it is before its rows are laid out: its own height never gets below what its
    /// rows need at least, and a page that has to leave a row out for that has to know the room.
    /// </summary>
    public sealed class RoomGrid : Grid
    {
        /// <summary>The height there is; 0 until the first layout.</summary>
        internal double Room { get; private set; }

        internal event Action RoomChanged;

        protected override Size MeasureOverride(Size room)
        {
            if (room.Height != Room && !double.IsInfinity(room.Height))
            {
                Room = room.Height;
                RoomChanged?.Invoke();
            }
            return base.MeasureOverride(room);
        }
    }
}
