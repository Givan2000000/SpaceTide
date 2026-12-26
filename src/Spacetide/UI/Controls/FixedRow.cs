using System.ComponentModel;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A row of a list that never changes.  WPF holds on to whatever it shows that does not say how it tells of changes, and with
    /// a row to its page and its scan, long after both are out of sight; so a row says it, and tells of none.
    /// </summary>
    public abstract class FixedRow : INotifyPropertyChanged
    {
        event PropertyChangedEventHandler INotifyPropertyChanged.PropertyChanged { add { } remove { } }
    }
}
