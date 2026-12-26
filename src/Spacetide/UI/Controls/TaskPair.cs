using System;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    /// <summary>The current task and the Tasks button. When space runs short the button shows the total
    /// instead of all three counts, leaving the task its name, paused badge and controls.</summary>
    public sealed class TaskPair : Panel
    {
        protected override Size MeasureOverride(Size room)
        {
            var task = InternalChildren[0];
            var button = InternalChildren[1];
            task.Measure(new Size(double.PositiveInfinity, room.Height));
            // Offer the command half the space or more if the task is short. Give any room it saves back to the task.
            double share = Math.Max(room.Width / 2, room.Width - task.DesiredSize.Width);
            button.Measure(new Size(share, room.Height));
            double left = room.Width - button.DesiredSize.Width;
            if (task.DesiredSize.Width > left) task.Measure(new Size(Math.Max(0, left), room.Height));
            return new Size(task.DesiredSize.Width + button.DesiredSize.Width, Math.Max(task.DesiredSize.Height, button.DesiredSize.Height));
        }

        protected override Size ArrangeOverride(Size final)
        {
            double width = InternalChildren[0].DesiredSize.Width;
            InternalChildren[0].Arrange(new Rect(0, 0, width, final.Height));
            InternalChildren[1].Arrange(new Rect(width, 0, InternalChildren[1].DesiredSize.Width, final.Height));
            return final;
        }
    }
}
