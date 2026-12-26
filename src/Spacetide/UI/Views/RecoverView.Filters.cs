using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public partial class RecoverView
    {
        string _dateProblem;                    // why the dates of the filter cannot be used
        long _fromTime = long.MinValue, _throughTime = long.MaxValue;
        bool InDateRange(long time) => time >= _fromTime && time <= _throughTime;

        void Where_Changed(object sender, RoutedEventArgs e)
        {
            if (!_ready || _sources.Length == 0) return;
            _saved = null;
            Rebuild();
        }

        void Filter_Changed(object sender, RoutedEventArgs e)
        {
            if (_ready) Rebuild();
        }

        void Kind_Changed(object sender, RoutedEventArgs e)
        {
            if (!_ready) return;
            KindAll.IsChecked = KindFilter.Checked(Kinds) == 0;
            Rebuild();
        }

        void KindAll_Click(object sender, RoutedEventArgs e) => SetKinds(0);

        void SetKinds(int kinds)
        {
            _ready = false;
            try { KindFilter.Set(Kinds, KindAll, kinds); }
            finally { _ready = true; }
            Rebuild();
        }

        /// <summary>The words typed, with the kinds of file the Kind filter keeps on top of them; null while neither is asked for.</summary>
        Func<NameSearch.Row, bool> WithKinds(NameSearch.Query words)
        {
            int kinds = KindFilter.Checked(Kinds);
            if (kinds == 0) return words.IsEmpty ? null : row => NameSearch.Matches(row, words);
            return row => (kinds & KindFilter.Bit(FileTypes.OfName(row.Name))) != 0 && NameSearch.Matches(row, words);
        }

        void Search_TextChanged(object sender, EventArgs e)
        {
            _searchDelay.Stop();
            _pendingFilter = Search.ReadQuery();
            if (_pendingFilter.Problem != null) Rebuild();
            else _searchDelay.Start();
        }

        bool Wanted(RecoverState s) =>
            StateAll.IsChecked == true ||
            (StateWhole.IsChecked == true && (s == RecoverState.Whole || s == RecoverState.WholeByStructure || s == RecoverState.InPoint || s == RecoverState.AsOfPoint || s == RecoverState.Restored || s == RecoverState.InBin)) ||
            (StatePart.IsChecked == true && (s == RecoverState.Partly || s == RecoverState.SavedInPart)) ||
            (StateOpen.IsChecked == true && (s == RecoverState.NotChecked || s == RecoverState.Checking || s == RecoverState.FoundRecord)) ||
            (StateGone.IsChecked == true && (s == RecoverState.Erased || s == RecoverState.Broken || s == RecoverState.NotRead || s == RecoverState.NameOnly || s == RecoverState.Empty));

        void CustomDate_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_ready) Rebuild();
        }

        void ShowActiveFilters()
        {
            string q = Search.Text.Trim();
            var date = DateFilter.Choices.FirstOrDefault(choice => choice.IsChecked == true && choice.Tag != null);
            var state = ShowBin.IsChecked == true ? null
                : StateFilter.Choices.FirstOrDefault(choice => choice.IsChecked == true && choice != StateAll);
            var kinds = KindFilter.Names(KindFilter.Checked(Kinds));
            Filters.On = (date != null ? 1 : 0) + (kinds.Any() ? 1 : 0) + (state != null ? 1 : 0) + (_resultDrive != null ? 1 : 0);
            ActiveFilters.Show(ClearFilters,
                (date?.Content as string, () => DateAny.IsChecked = true, null),
                (KindFilter.Chip(kinds), () => SetKinds(0), string.Join(", ", kinds)),
                (state?.Content as string, () => StateAll.IsChecked = true, null),
                (_resultDrive == null ? null : string.Format(Words.Get("Drive: {0}"), _resultDrive), () => ChooseResultDrive(null), null),
                (q.Length == 0 ? null : ActiveFilterBar.Typed(q), () => Search.Text = "", null));
        }

        void ClearFilters()
        {
            _ready = false;
            try
            {
                DateAny.IsChecked = true;
                KindFilter.Set(Kinds, KindAll, 0);
                StateAll.IsChecked = true;
                ChooseResultDrive(null);
                Search.Text = "";
                _searchDelay.Stop();
            }
            finally { _ready = true; }
            Rebuild();
        }

        // Keep the same time window as new checks arrive.
        void ReadDateFilter()
        {
            string period = DateFilter.Choices.FirstOrDefault(choice => choice.IsChecked == true)?.Tag as string;
            bool custom = period == "custom";
            CustomDates.Visibility = custom ? Visibility.Visible : Visibility.Collapsed;
            _fromTime = long.MinValue;
            _throughTime = long.MaxValue;
            string error = null;
            if (custom)
            {
                TimeFrom.ToolTip = string.Format(Words.Get("Optional local time, such as {0}."), ExampleTime);
                TimeFrom.IsEnabled = DateFrom.SelectedDate.HasValue;
                TimeThrough.IsEnabled = DateThrough.SelectedDate.HasValue;
                error = ReadBound(DateFrom.SelectedDate, TimeFrom.Text, false, out _fromTime)
                    ?? ReadBound(DateThrough.SelectedDate, TimeThrough.Text, true, out _throughTime);
                if (error == null && DateFrom.SelectedDate.HasValue && DateThrough.SelectedDate.HasValue &&
                    _fromTime > _throughTime) error = Words.Get("The end must be on or after the start.");
                _fromTime = Math.Max(1, _fromTime);
                if (error != null) { _fromTime = 1; _throughTime = 0; }
            }
            else if (period == "unknown") _throughTime = 0;
            else if (period != null)
            {
                bool calendarDay = period == "today" || period == "yesterday";
                var now = calendarDay ? DateTime.Now : DateTime.UtcNow;
                NameSearch.DateRange(period, now, out _fromTime, out _throughTime);
                if (!calendarDay) _throughTime = now.ToFileTimeUtc();
            }
            _dateProblem = error;
        }

        static string ExampleTime => Format.Clock(DateTime.Today.AddHours(14.5));

        static string ReadBound(DateTime? day, string clock, bool through, out long fileTime)
        {
            fileTime = through ? long.MaxValue : 1;
            if (!day.HasValue) return null;
            var at = DateTime.SpecifyKind(day.Value.Date, DateTimeKind.Unspecified);
            long unit = TimeSpan.TicksPerDay;
            if (!string.IsNullOrWhiteSpace(clock))
            {
                int minute = ScanSchedule.ParseTime(clock);
                if (minute < 0) return string.Format(Words.Get("Enter a time such as {0}."), ExampleTime);
                at = at.AddMinutes(minute);
                if (TimeZoneInfo.Local.IsInvalidTime(at)) return Words.Get("That time is skipped by the local clock. Choose another time.");
                unit = TimeSpan.TicksPerMinute;
            }
            // The local end of the day also covers days when the clocks change.
            if (through) at = at.AddTicks(unit - 1);
            fileTime = at.ToUniversalTime().Ticks - DateTime.FromFileTimeUtc(0).Ticks;
            return null;
        }
    }
}
