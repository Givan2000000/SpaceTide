using System.ComponentModel;
using System.Windows;

namespace Spacetide.UI.Controls
{
    /// <summary>One picked item of a task, as the progress card lists it: what became of it so far, and whether it is
    /// held back or was removed.  The task says; the card shows it and passes on the clicks.</summary>
    internal sealed class BusyItem : INotifyPropertyChanged
    {
        internal readonly int Index;
        public string Name { get; }
        public string Path { get; }
        public bool IsFolder { get; }
        public ItemSymbol Icon => ItemSymbol.ForPath(Path, IsFolder);
        /// <summary>What the line says at its end: Waiting, how much is done, Paused, Done, Removed.</summary>
        public string State { get; private set; } = "";
        /// <summary>Its sign: "" (a file or folder, going), Done, Held, Off (removed) or Failed.</summary>
        public string Mark { get; private set; } = "";
        public double Fraction { get; private set; }
        public Visibility BarShown { get; private set; } = Visibility.Collapsed;
        /// <summary>Pause and Remove, while there is still something of it to do that has not begun past recall.</summary>
        public Visibility ButtonsShown { get; private set; } = Visibility.Visible;
        public bool Held => Mark == "Held";
        /// <summary>Nothing more is done to it: done, failed or removed.</summary>
        public bool Finished { get; private set; }
        public string PauseLabel => string.Format(Words.Get(Held ? "Resume {0}" : "Pause {0}"), Name);
        public string RemoveLabel => string.Format(Words.Get("Remove {0}"), Name);

        public event PropertyChangedEventHandler PropertyChanged;

        internal BusyItem(int index, string name, string path, bool folder)
        {
            Index = index;
            Name = name;
            Path = path;
            IsFolder = folder;
        }

        /// <summary>Shows where the item is (a fraction below zero: no bar).  <paramref name="committed"/>: under way
        /// where it can no longer be held back or removed (Delete's item while it goes), so without the two buttons.  What is
        /// done stays filled.
        /// Only what changed is redrawn.</summary>
        internal void Show(string state, string mark, double fraction, bool finished, bool committed = false)
        {
            if (state != State) { State = state; Raise(nameof(State)); }
            if (mark != Mark) { Mark = mark; Raise(nameof(Mark)); Raise(nameof(Held)); Raise(nameof(PauseLabel)); }
            var bar = fraction <= 0 || mark is "Failed" or "Off" ? Visibility.Collapsed : Visibility.Visible;
            if (bar != BarShown) { BarShown = bar; Raise(nameof(BarShown)); }
            if (fraction >= 0 && fraction != Fraction) { Fraction = fraction; Raise(nameof(Fraction)); }
            if (finished != Finished) { Finished = finished; Raise(nameof(Finished)); }
            var buttons = finished || committed ? Visibility.Hidden : Visibility.Visible;
            if (buttons != ButtonsShown) { ButtonsShown = buttons; Raise(nameof(ButtonsShown)); }
        }

        void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
