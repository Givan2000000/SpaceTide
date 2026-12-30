using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// The card a saved scan is picked in: two months with the days that have scans, and beside them every scan with its size.
    /// Both ends of the comparison are marked, and the caller chooses which one a pick updates.
    /// </summary>
    public partial class ScanCalendar : UserControl
    {
        public sealed class Scan
        {
            public DateTime Time;
            public long Bytes;
            /// <summary>A recorded scan of this very location, which can be deleted here; else it is known from one of a place around it.</summary>
            public bool Kept = true;
        }

        /// <summary>One scan of the list.  The texts are made as they are shown.</summary>
        public sealed class SavedScan : FixedRow
        {
            readonly ScanCalendar _card;
            readonly Scan _scan;

            internal SavedScan(ScanCalendar card, int index) => (_card, Index, _scan) = (card, index, card._scans[index]);

            internal int Index { get; }
            bool Current => Index == _card._scans.Count - 1;
            string Role => Index == _card._from ? Words.Get("From") : Index == _card._to ? Words.Get("To") : null;
            public string When => (Current ? Words.Get("Current scan") : DateText(_scan.Time) + ", " + Format.Clock(_scan.Time, seconds: true)) + (Role == null ? "" : ", " + Role);
            public string Moment => Format.Moment(_scan.Time, seconds: true);
            public string SizeText => Format.Bytes(_scan.Bytes);
            public string ChangeText => Index == 0 ? "" : Format.SignedBytes(_scan.Bytes - _card._scans[Index - 1].Bytes);
            public string DeleteText => string.Format(Words.Get("Delete saved scan from {0}"), Moment);
            public Visibility Bin => Current || !_scan.Kept ? Visibility.Collapsed : Visibility.Visible;
            public Visibility Indirect => !Current && !_scan.Kept ? Visibility.Visible : Visibility.Collapsed;
            /// <summary>One that cannot be this end of the comparison steps back.</summary>
            public double Ink => Role != null || _card.CanPick(Index) ? 1 : 0.5;
        }

        /// <summary>A scan was picked (its index in the list given to <see cref="SetScans"/>).</summary>
        public event Action<int> Picked;
        public event Action<int> DeleteRequested;
        /// <summary>The other end is to be picked: true for the second one.</summary>
        internal event Action<bool> EndChosen;
        internal event Action Closed;

        IList<Scan> _scans = Array.Empty<Scan>();      // the last one is the scan on screen
        readonly Dictionary<DateTime, List<int>> _byDay = new Dictionary<DateTime, List<int>>();
        DateTime[] _days;
        DateTime? _day;           // the day last looked at
        int _from = -1, _to = -1;
        bool _pickingTo, _linking;
        DateNavigator _early, _late;

        public ScanCalendar() => InitializeComponent();

        /// <summary>The day, with the year only where it is not this one.</summary>
        internal static string DateText(DateTime time) => time.Year == DateTime.Today.Year ? Format.MonthDay(time) : Format.ShortDay(time);

        /// <summary>The saved scans, oldest first, as on the chart, and last the scan on screen.</summary>
        /// <param name="kept">How many they are and what they take.</param>
        public void SetScans(IList<Scan> scans, string kept = null)
        {
            _scans = scans;
            _byDay.Clear();
            for (int i = 0; i < _scans.Count; i++)
            {
                var d = _scans[i].Time.Date;
                if (!_byDay.TryGetValue(d, out var list)) _byDay[d] = list = new List<int>();
                list.Add(i);
            }
            _from = _to = -1;
            _day = null;
            _days = null;
            Saved.ItemsSource = null;
            Kept.Text = kept;
        }

        /// <summary>Mark the comparison range while keeping the current months in view during a pick.</summary>
        public void SetSelection(int from, int to, bool pickingTo, bool center)
        {
            _from = from;
            _to = to;
            _pickingTo = pickingTo;
            (pickingTo ? ToEnd : FromEnd).IsChecked = true;
            Hint.Text = pickingTo ? Words.Get("Choose a scan after From.") : to < 0
                ? Words.Get("Choose a start scan, then select To to complete the range.") : Words.Get("Choose a start scan. Select To when you want to edit the end.");
            if (center && DateOf(pickingTo ? to : from) is DateTime day) _day = day;

            // Only build the tiles and the navigation index if the user opens scan history.
            if (_early == null)
            {
                _early = Month(new Thickness(0, 0, 14, 0), 1);
                _late = Month(new Thickness(), -1);
                _early.Next.Visibility = _late.Previous.Visibility = Visibility.Hidden;
            }
            ScanSize.Width = GridColumns.SizeRoom(Saved, 70);
            ScanChange.Width = GridColumns.SizeRoom(Saved, 74);
            Saved.Width = 262 + ScanSize.Width + ScanChange.Width;   // (with the time, the bin and the scroll bar)
            _days ??= _byDay.Keys.OrderBy(d => d).ToArray();
            ShowMonths(center);
            var rows = new LazyRows<SavedScan>(_scans.Count, i => new SavedScan(this, _scans.Count - 1 - i), row => _scans.Count - 1 - row.Index);
            Saved.ItemsSource = rows;
            int active = pickingTo ? to : from;
            if (active < 0) return;
            Saved.SelectedIndex = _scans.Count - 1 - active;
            Saved.ScrollIntoView(Saved.SelectedItem);
        }

        DateNavigator Month(Thickness margin, int other)
        {
            var month = new DateNavigator { Width = 226, Margin = margin };
            month.DayPicked += PickDay;
            month.DaysShown += () => Follow(month, other);
            Months.Children.Add(month);
            return month;
        }

        /// <summary>
        /// The end that is picked decides the months: From is in the first of them, To in the second.  So is a From in the last
        /// month that has scans, as nothing comes after it.
        /// </summary>
        void ShowMonths(bool center)
        {
            _linking = true;
            bool late = _pickingTo || DateOf(_from) is DateTime from && _days[_days.Length - 1] < new DateTime(from.Year, from.Month, 1).AddMonths(1);
            var anchor = late ? _late : _early;
            var other = late ? _early : _late;
            foreach (var month in new[] { other, anchor }) month.ShowHistory(_byDay, _days, _day, DateOf(_from), DateOf(_to), center);
            _linking = false;
            if (center) Follow(anchor, late ? -1 : 1);
        }

        void Follow(DateNavigator moved, int direction)
        {
            if (_linking) return;
            _linking = true;
            (moved == _early ? _late : _early).ShowBeside(moved, direction);
            _linking = false;
        }

        DateTime? DateOf(int index) => index >= 0 && index < _scans.Count ? _scans[index].Time.Date : (DateTime?)null;

        bool CanPick(int index) => _pickingTo ? index > _from : index < _scans.Count - 1;

        /// <summary>A day with one scan is that scan; of several, the list has them to choose from.</summary>
        void PickDay(DateTime day)
        {
            _day = day;
            var list = _byDay[day].Where(CanPick).ToList();
            if (list.Count == 1) { Picked?.Invoke(list[0]); return; }
            ShowMonths(center: false);
            V.ToTop(Saved, _scans.Count - 1 - _byDay[day].Last());
        }

        void Pick(object row)
        {
            if (row is SavedScan scan && CanPick(scan.Index)) Picked?.Invoke(scan.Index);
        }

        void Saved_Click(object sender, MouseButtonEventArgs e) => Pick(ListSelection.ItemAt(Saved, e)?.Content);

        void Saved_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) Pick(Saved.SelectedItem);
            else if (e.Key == Key.Delete && Saved.SelectedItem is SavedScan { Bin: Visibility.Visible } scan) DeleteRequested?.Invoke(scan.Index);
            else return;
            e.Handled = true;
        }

        void Delete_Click(object sender, RoutedEventArgs e) => DeleteRequested?.Invoke(((SavedScan)((Button)sender).DataContext).Index);

        void End_Checked(object sender, RoutedEventArgs e)
        {
            if (IsInitialized && _pickingTo != (sender == ToEnd)) EndChosen?.Invoke(sender == ToEnd);
        }

        void Close_Click(object sender, RoutedEventArgs e) => Closed?.Invoke();
    }
}
