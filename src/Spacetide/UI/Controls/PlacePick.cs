using System.Windows;
using System.Windows.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// Where a tool works, in the row under the title: what is chosen, on the button that changes it, as the pages about a scan
    /// have it.  A warning about the place stands after it once its message is closed.
    /// </summary>
    internal sealed class PlacePick : OneLine
    {
        readonly Button _warning;
        System.Action _show;

        internal PlacePick(LocationButton name)
        {
            PageBar.Free(name);
            name.Margin = new Thickness(0);
            name.UseInHeader();
            _warning = V.Button(null, (s, e) => _show?.Invoke(), "IconButton");
            _warning.Content = V.Icon("IcAlert", 15, V.Res("Warning"));
            _warning.Visibility = Visibility.Collapsed;
            Children.Add(name);
            Children.Add(_warning);
        }

        /// <summary>The sign that something is to be known about the place; a click shows it (null: nothing is).</summary>
        internal void Warn(string tip, System.Action show = null)
        {
            _warning.Visibility = show == null ? Visibility.Collapsed : Visibility.Visible;
            _warning.ToolTip = tip;
            System.Windows.Automation.AutomationProperties.SetName(_warning, tip ?? "");
            _show = show;
        }
    }
}
