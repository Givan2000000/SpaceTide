using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Drives;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>A SMART attribute as the drive reports it.</summary>
    public sealed class SmartRow : FixedRow
    {
        // a count of these above 0 is what the verdict and the advice go by
        static readonly byte[] Damage = { 5, 10, 184, 187, 196, 197, 198, 199 };

        readonly SmartAttribute _attribute;

        internal SmartRow(SmartAttribute attribute, string name) => (_attribute, Name) = (attribute, name);

        bool Counts => Raw > 0 && Array.IndexOf(Damage, _attribute.Id) >= 0;
        internal long Raw => _attribute.Number;

        public int Id => _attribute.Id;
        public string Name { get; }
        public override string ToString() => Name;
        public int Current => _attribute.Current;
        public int Worst => _attribute.Worst;
        internal byte Limit => _attribute.Limit;
        public string LimitText => Limit == 0 ? "" : Limit.ToString();
        public string LimitInk => Limit > 0 && Current <= Limit ? "DangerText" : "Text2";
        public string RawText => Raw.ToString("N0");
        /// <summary>All of it in hexadecimal, as other programs for drives show it, since many drives pack several numbers into it.</summary>
        public string HexText => _attribute.Raw.ToString("X");
        public string RawTip => string.Format(Words.Get("{0} in hexadecimal"), HexText);
        public string RawInk => Counts ? "Warning" : Raw == 0 ? "Text2" : "Text";
        public FontWeight RawWeight => Counts ? FontWeights.SemiBold : FontWeights.Normal;
    }

    // Everything the chosen drive reports, beside the list: its state in words, its large figures, its speed, and all of its
    // readings in parts.
    public sealed partial class DrivesView
    {
        /// <summary>One reading: what it is, its value, and in words what is to be done where it needs a look.</summary>
        sealed class Fact
        {
            internal string Label, Value, Note, Ink, Link, LinkTip, Tip;
            internal Action Act;
        }

        sealed class ReadingPart
        {
            internal string Title;
            internal readonly List<Fact> Rows = new List<Fact>();
            internal double Height => 44 + Rows.Count * 22;

            internal void Add(string label, string value, string note = null, string ink = "Warning", string tip = null)
            {
                if (!string.IsNullOrEmpty(value)) Rows.Add(new Fact { Label = label, Value = value, Note = note, Ink = note == null ? null : ink, Tip = tip });
            }
        }

        readonly Figure _heat = new Figure(Words.Get("Temperature")), _life = new Figure(Words.Get("Life left")), _damaged = new Figure(Words.Get("Damaged sectors")),
            _hours = new Figure(Words.Get("Powered on")), _written = new Figure(Words.Get("Total written")), _link = new Figure(Words.Get("Connection"));
        List<SmartRow> _smartRows = new List<SmartRow>();
        List<ReadingPart> _parts = new List<ReadingPart>();   // those of the drive shown that the filter lets through
        int _columnsPlaced;
        double _labelWidth;

        void ShowDetails()
        {
            var d = Chosen;
            Details.Visibility = d == null ? Visibility.Collapsed : Visibility.Visible;
            Panes.SideUseful = d != null;
            if (d == null) return;
            Model.Text = DriveRow.NameOf(d);
            KindText.Text = About(d);
            Sign.Mark = SignOf(d);
            Sign.Ink = V.Res(InkOf(d));
            Verdict.Text = Words.Get(d.VerdictText);
            Verdict.Foreground = V.Res(Visuals.OfWords(InkOf(d)));
            Reasons.Text = WhyOf(d);
            WakeBtn.Visibility = d.Asleep ? Visibility.Visible : Visibility.Collapsed;
            ShowFigures(d);
            ShowSpeed();
            ShowReadings();
            ShowWhatNow(d);
        }

        void CloseDetails_Click(object sender, RoutedEventArgs e) => Panes.SideOpen = false;

        /// <summary>The figures that say most: temperature, wear (an SSD's life left, a hard disk's damaged sectors), time powered on,
        /// data written, connection; each one only where the drive reports it.</summary>
        void ShowFigures(DriveHealth d)
        {
            void Show(Figure figure, string value, string note = null, string ink = null, string tip = null)
            {
                figure.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
                if (figure.Visibility == Visibility.Visible) figure.Show(value, note, ink ?? "Text", tip);
            }
            Show(_heat, d.TempC is int heat ? heat + " °C" : null, HeatInk(d) is string hot
                    ? string.Format(Words.Get(hot == "Warning" ? "too warm, it warns at {0} °C" : "too hot, critical at {0} °C"), hot == "Warning" ? d.WarnAt : d.TempCritC)
                    : d.TempCritC is int critical ? string.Format(Words.Get("warns at {0} °C, critical at {1} °C") + "|" + Words.Get("warns at {0} °C"), d.WarnAt, critical) : string.Format(Words.Get("warns at {0} °C"), d.WarnAt),
                HeatInk(d), HeatTip(d));
            if (d.TempC is int now) _heat.Picture.Scale(now, d.WarnAt, HeatInk(d));
            else _heat.Picture.Clear();
            Show(_life, d.LifeUsedPercent is int used ? Format.Percent(Math.Max(0, 100 - used) / 100.0, 0) : null, d.LifeUsedPercent is int u
                    ? string.Format(Words.Get(u >= 100 ? "{0} used, past its rated life" : u >= 90 ? "{0} used, near its rated life" : "{0} used"), Format.Percent(u / 100.0, 0)) : null,
                d.LifeUsedPercent >= 90 ? "Warning" : null, Words.Get("How much of the drive's rated write life is left. It can keep working even at 0%."));
            bool counted = d.Ssd == false && (d.Reallocated ?? d.Pending ?? d.Uncorrectable) != null;
            long bad = (d.Reallocated ?? 0) + (d.Pending ?? 0) + (d.Uncorrectable ?? 0);
            Show(_damaged, counted && d.LifeUsedPercent == null ? bad.ToString("N0") : null,
                string.Format(Words.Get("{0} waiting, {1} unreadable"), (d.Pending ?? 0).ToString("N0"), (d.Uncorrectable ?? 0).ToString("N0")),
                bad == 0 ? null : d.Verdict == HealthVerdict.Bad ? "DangerText" : "Warning", Words.Get("Disk sectors that were replaced or are hard to read."));
            string hours = d.PowerOnHours is long h ? string.Format(Words.Get("{0} hours"), h.ToString("N0")) : null;
            Show(_hours, d.PowerOnHours is long on ? DriveHealth.Hours(on, Words.Get) : null, d.PowerCycles is long starts ? string.Format(Words.Get("{0}, {1} starts"), hours, starts.ToString("N0")) : hours,
                tip: d.PowerOnHours is long total ? DriveHealth.Hours(total, Words.Get) : null);
            Show(_written, d.BytesWritten is long written ? DriveHealth.MakerBytes(written) : null, d.BytesRead is long read ? string.Format(Words.Get("{0} read"), DriveHealth.MakerBytes(read)) : null);
            string carries = d.LinkMBps > 0 ? string.Format(Words.Get("Carries up to about {0} MB/s"), d.LinkMBps.ToString("N0")) : null;
            Show(_link, d.Link, d.LinkSlower ? string.Format(Words.Get("supports {0}"), d.LinkMax) : d.Standard, null, carries);
            Figures.Visibility = Figures.Children.Cast<UIElement>().Any(figure => figure.Visibility == Visibility.Visible) ? Visibility.Visible : Visibility.Collapsed;
        }

        // ------------------------------------------------------------------ all of its readings

        /// <summary>Every reading the figures do not have, in parts: errors, use, heat, the drive itself, and each of its volumes.</summary>
        List<ReadingPart> PartsOf(DriveHealth d)
        {
            var parts = new List<ReadingPart>();
            ReadingPart Part(string title)
            {
                parts.Add(new ReadingPart { Title = title });
                return parts[parts.Count - 1];
            }
            string N(long? count) => count?.ToString("N0");
            // a count that grows says more than one that has been the same for years
            string Look(long? count, string name) => HealthRecord.Grown(_record, d, name, DateTime.Now) is (var more, var since) ? string.Format(Words.Get("{0} more since {1}"), more.ToString("N0"), Format.Day(since))
                : count > 0 ? Words.Get(name == HealthRecord.Cable ? "Check the cable" : "Keep an eye on it") : null;
            string Degrees(int? heat) => heat == null ? null : heat + " °C";
            string OnOff(bool? on) => on == true ? Words.Get("On") : on == false ? Words.Get("Off") : null;

            var errors = Part(Words.Get("Errors"));
            errors.Add(Words.Get("Data errors"), N(d.MediaErrors), Look(d.MediaErrors, HealthRecord.DataErrors));
            errors.Add(Words.Get("Error log entries"), N(d.ErrorLogEntries));
            errors.Add(Words.Get("Power lost without warning"), N(d.UnsafeShutdowns));
            errors.Add(Words.Get("Replaced sectors"), N(d.Reallocated), Look(d.Reallocated, HealthRecord.Replaced));
            errors.Add(Words.Get("Sectors waiting to be replaced"), N(d.Pending), Look(d.Pending, HealthRecord.Waiting));
            errors.Add(Words.Get("Unreadable sectors"), N(d.Uncorrectable), Look(d.Uncorrectable, HealthRecord.Unreadable));
            errors.Add(Words.Get("Uncorrectable read errors"), N(d.ReportedUncorrectable), Look(d.ReportedUncorrectable, HealthRecord.Uncorrected));
            errors.Add(Words.Get("Cable errors"), N(d.CrcErrors), Look(d.CrcErrors, HealthRecord.Cable));
            errors.Add(Words.Get("Failure predicted"), d.FailurePredicted is bool fails ? Words.Get(fails ? "Yes" : "No") : null,
                d.FailurePredicted == true ? Words.Get("Back it up now") : null, "DangerText");

            var use = Part(Words.Get("Usage"));
            use.Add(Words.Get("Read commands"), N(d.HostReads));
            use.Add(Words.Get("Write commands"), N(d.HostWrites));
            use.Add(Words.Get("Time busy with commands"), d.BusyMinutes is long busy ? DriveHealth.HeatDuration(busy, Words.Get) : null);
            string Percent(int? part) => part == null ? null : Format.Percent(part.Value / 100.0, 0);
            use.Add(Words.Get("Spare capacity left"), Percent(d.SparePercent), d.SparePercent < d.SpareThresholdPercent ? Words.Get("Back it up now") : null, "DangerText");
            use.Add(Words.Get("Spare capacity warning limit"), d.SparePercent == null ? null : Percent(d.SpareThresholdPercent));

            var heat = Part(Words.Get("Temperature"));
            heat.Add(Words.Get("Temperature sensors"), d.SensorsC == null ? null : string.Join(", ", d.SensorsC.Select(c => c + " °C")));
            if (d.TempC == null)
            {
                heat.Add(Words.Get("Warning temperature"), Degrees(d.TempWarnC));
                heat.Add(Words.Get("Critical temperature"), Degrees(d.TempCritC));
            }
            heat.Add(Words.Get("Time above warning"), d.MinutesOverWarning is long warm ? DriveHealth.HeatDuration(warm, Words.Get) : null);
            heat.Add(Words.Get("Time above critical"), d.MinutesOverCritical is long critical ? DriveHealth.HeatDuration(critical, Words.Get) : null);
            heat.Add(Words.Get("Slowed down to cool off"), Throttled(d.ThrottleCount, d.ThrottleSeconds));
            heat.Add(Words.Get("Slowed down heavily to cool off"), Throttled(d.HeavyThrottleCount, d.HeavyThrottleSeconds));

            var drive = Part(Words.Get("Drive"));
            drive.Add(Words.Get("Firmware"), d.Firmware);
            if (d.Link.Length == 0 || d.LinkSlower) drive.Add(Words.Get("Standard"), d.Standard);
            drive.Add(Words.Get("Features"), d.Features);
            drive.Add(Words.Get("Write caching"), d.WriteCache is bool caching && d.FlushOff == true
                ? Words.Get(caching ? "On (write-cache flushing is turned off in Windows)" : "Off (write-cache flushing is turned off in Windows)") : OnOff(d.WriteCache));
            if (d.Trim == true || d.Ssd == true) drive.Add(Words.Get("Device TRIM"), Words.Get(d.Trim == true ? "Enabled" : d.DeviceTrim), tip: Words.Get("With TRIM, Windows can tell the drive which space is free to reuse."));
            if (d.Ssd == true && d.Volumes.Any(v => v.Info.IsNtfs))
                drive.Add(Words.Get("Windows TRIM setting"), OnOff(_windowsSendsTrim) ?? Words.Get("Unknown"));

            foreach (var v in d.Volumes)
            {
                var info = v.Info;
                var volume = Part(info.DisplayNameIn(Words.Get));
                volume.Add(Words.Get("File system"), info.FileSystemName);
                if (info.TotalBytes > 0) volume.Add(Words.Get("Free space"), string.Format(Words.Get("{0} of {1}"), Format.Bytes(info.FreeBytes), Format.Bytes(info.TotalBytes)));
                if (info.ClusterSize > 0) volume.Add(Words.Get("Allocation unit"), string.Format(Words.Get("{0} bytes"), info.ClusterSize.ToString("N0")));
                if (info.SectorSize > 0) volume.Add(Words.Get("Logical sector"), string.Format(Words.Get("{0} bytes"), info.SectorSize.ToString("N0")));
                if (info.IsNtfs)
                {
                    volume.Add(Words.Get("File change tracking"), v.ChangeTrackingText(Words.Get));
                    if (!d.Asleep && TrackingSetup.Offered(info, Settings.Current.JournalRefresh))
                    {
                        var row = volume.Rows[volume.Rows.Count - 1];
                        (row.Link, row.LinkTip, row.Act) = (Words.Get("Enable faster rescans…"), Words.Get("After one full scan, SpaceTide only looks at what changed."), () => EnableFaster(info));
                    }
                }
                if (v.Checks?.Count > 0)
                {
                    var check = v.Checks[0];
                    bool bad = check.Result is CheckResult.Problems or CheckResult.NotRepaired;
                    string ending = CheckDialog.Ending(check);
                    volume.Add(Words.Get("Last check (chkdsk)"), Format.Day(check.When) + (bad || ending == null ? "" : ", " + ending), bad ? Words.Alone(ending) : null, check.Result == CheckResult.NotRepaired ? "DangerText" : "Warning");
                    var row = volume.Rows[volume.Rows.Count - 1];
                    (row.Link, row.LinkTip, row.Act) = (Words.Get("Show report…"), Words.Get("What Windows reported about its latest checks of this drive."), () => CheckDialog.Show(_main, info.Letter, v.Checks));
                    if (check.Result != CheckResult.Repaired && v.Checks.Find(one => one.Result == CheckResult.Repaired) is { } repaired) volume.Add(Words.Get("Last repaired"), Format.Day(repaired.When));
                }
                volume.Add(Words.Get("Last optimized"), v.Optimized is DateTime when ? Format.Day(when) : Words.Get("Unknown"));
                volume.Add(Words.Get("Fragmented at last run"), v.FragmentedPercent is int pieces ? Format.Percent(pieces / 100.0, 0) : null);
            }
            parts.RemoveAll(part => part.Rows.Count == 0);
            return parts;
        }

        /// <summary>"1 time, 4 min in all": how often a drive slowed itself down to cool off, and for how long; null when never.</summary>
        static string Throttled(long? count, long? seconds)
        {
            if (!(count > 0 || seconds > 0)) return null;
            long s = seconds ?? 0;
            string time = s < 120 ? string.Format(Words.Get("{0} s"), s.ToString("N0")) : DriveHealth.HeatDuration(s / 60, Words.Get);
            return count == 1 ? string.Format(Words.Get("1 time, {0} in all"), time) : string.Format(Words.Get("{0} times, {1} in all"), (count ?? 0).ToString("N0"), time);
        }

        void Filter_Changed(object sender, EventArgs e)
        {
            if (_drives == null) return;
            var was = _chosen;
            ShowDrives();
            if (was != _chosen || Chosen == null) ShowDetails();
            else ShowReadings();
        }

        // A reading is asked together with the drive it is of: a drive's name or letter finds the drive with all of its readings,
        // "errors" what every drive says of them, and "samsung errors" those of the one.
        static string WhatIs(DriveHealth d) => DriveRow.NameOf(d) + "\n" + About(d) + "\n" + Words.Get(d.VerdictText) + "\n";
        static bool Meets(NameSearch.Query filter, string drive, ReadingPart part, Fact row) => Has(filter, drive + part.Title + "\n" + row.Label + "\n" + row.Value + "\n" + row.Note);
        static bool Meets(NameSearch.Query filter, string drive, SmartRow row) => Has(filter, drive + Words.Get("SMART attributes") + "\n" + row.Id + "\n" + row.Name + "\n" + row.RawText + "\n" + row.HexText + "\n" + row.LimitText);

        bool Meets(NameSearch.Query filter, DriveHealth d)
        {
            string drive = WhatIs(d);
            return Has(filter, drive) || Has(filter, drive + NamesAbove(d)) || PartsOf(d).Any(part => part.Rows.Any(row => Meets(filter, drive, part, row))) || SmartOf(d).Any(row => Meets(filter, drive, row));
        }

        /// <summary>The names of what stands over the readings of a drive, its figures and its speed: no filter takes them away, and a drive is found by them too.</summary>
        static string NamesAbove(DriveHealth d) => string.Join("\n", new[]
        {
            d.TempC == null ? null : "Temperature", d.LifeUsedPercent != null ? "Life left" : d.Ssd == false && (d.Reallocated ?? d.Pending ?? d.Uncorrectable) != null ? "Damaged sectors" : null,
            d.PowerOnHours == null ? null : "Powered on", d.BytesWritten == null ? null : "Total written", string.IsNullOrEmpty(d.Link) ? null : "Connection", "Speed",
        }.Where(name => name != null).Select(name => Words.Get(name)));

        static IEnumerable<SmartRow> SmartOf(DriveHealth d) => (d?.Attributes ?? Array.Empty<SmartAttribute>()).Select(a => new SmartRow(a, SmartName(a.Id)));

        /// <summary>The readings of the chosen drive, or those of them that the filter lets through.</summary>
        void ShowReadings()
        {
            var d = Chosen;
            var filter = Search.ReadQuery();
            _parts = PartsOf(d);
            int all = _parts.Sum(part => part.Rows.Count) + (d.Attributes?.Count() ?? 0);
            string drive = WhatIs(d), typed = Search.Text.Trim();
            foreach (var part in _parts) part.Rows.RemoveAll(row => !Meets(filter, drive, part, row));
            _parts.RemoveAll(part => part.Rows.Count == 0);
            ShowSmart();
            int left = _parts.Sum(part => part.Rows.Count) + _smartRows.Count;
            NoReading.Show(left == 0 && all > 0 && _rows.Count > 0 && !Has(filter, drive + NamesAbove(d)), filter.Problem);   // (with no drive left, the list says so)
            Filtered.Say(left, all);
            Filtered.Show(Search.Clear, (left == all ? null : ActiveFilterBar.Typed(typed), Search.Clear, null));
            _columnsPlaced = 0;
            PlaceParts();
        }

        static bool Has(NameSearch.Query filter, string text) => NameSearch.Matches(new NameSearch.Row { Text = text }, filter);

        void ShowSmart()
        {
            var filter = Search.ReadQuery();
            string drive = Chosen == null ? "" : WhatIs(Chosen);
            var rows = SmartOf(Chosen).Where(row => Meets(filter, drive, row));
            IEnumerable<SmartRow> By<T>(Func<SmartRow, T> key, IComparer<T> order = null) =>
                _smartSort.Descending ? rows.OrderByDescending(key, order) : rows.OrderBy(key, order);
            _smartRows = (_smartSort.Key switch
            {
                "name" => By(row => row.Name, StringComparer.CurrentCultureIgnoreCase),
                "current" => By(row => row.Current),
                "worst" => By(row => row.Worst),
                "limit" => By(row => row.Limit),
                "raw" => By(row => row.Raw),
                _ => By(row => row.Id),
            }).ToList();
            Smart.ItemsSource = _smartRows;
            SmartPart.Visibility = _smartRows.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            _smartColumns.ContentChanged();
        }

        void Scroll_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged && _drives != null) PlaceParts();
        }

        /// <summary>The parts side by side in as many columns as have room, each filled from the top; the table of attributes takes the
        /// last one, or stands under the others in a narrow window.</summary>
        void PlaceParts()
        {
            double width = Scroll.ActualWidth;
            if (width <= 0) return;
            bool table = _smartRows.Count > 0, beside = table && width >= 760;
            double room = beside ? Math.Floor(width * (width >= 1200 ? 0.6 : 0.46)) : width;
            int columns = Math.Max(1, Math.Min(Math.Min(3, _parts.Count), (int)(room / 305)));
            double label = Math.Min(208, Math.Floor((room / columns - 24) * 0.6));
            if (columns + (beside ? 10 : 0) != _columnsPlaced || Math.Abs(label - _labelWidth) > 4)
            {
                (_columnsPlaced, _labelWidth) = (columns + (beside ? 10 : 0), label);
                Readings.Children.Clear();
                Readings.ColumnDefinitions.Clear();
                Readings.RowDefinitions.Clear();
                if (table && !beside) Readings.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Readings.RowDefinitions.Add(new RowDefinition());
                double each = _parts.Sum(part => part.Height) / columns, filled = 0;
                StackPanel column = null;
                foreach (var part in _parts)
                {
                    if (column == null || filled + part.Height / 2 > each && Readings.ColumnDefinitions.Count < columns)
                    {
                        column = new StackPanel();
                        filled = 0;
                        var line = new Border { Child = column, BorderThickness = new Thickness(Readings.ColumnDefinitions.Count == 0 ? 0 : Pane.Line, 0, 0, 0) };
                        line.SetResourceReference(Border.BorderBrushProperty, "SectionLine");
                        Grid.SetColumn(line, Readings.ColumnDefinitions.Count);
                        Readings.ColumnDefinitions.Add(new ColumnDefinition());
                        Readings.Children.Add(line);
                    }
                    column.Children.Add(PartView(part, label));
                    filled += part.Height;
                }
                if (table)
                {
                    bool alone = Readings.ColumnDefinitions.Count == 0;
                    if (beside || alone) Readings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(alone ? 1 : columns * (width - room) / room, GridUnitType.Star) });
                    Grid.SetColumn(SmartPart, beside ? Readings.ColumnDefinitions.Count - 1 : 0);
                    Grid.SetColumnSpan(SmartPart, beside ? 1 : Readings.ColumnDefinitions.Count);
                    Grid.SetRow(SmartPart, beside ? 0 : 1);
                    SmartPart.BorderThickness = new Thickness(beside && !alone ? Pane.Line : 0, 0, 0, 0);
                    Readings.Children.Add(SmartPart);
                }
            }
        }

        FrameworkElement PartView(ReadingPart part, double label)
        {
            var rows = new StackPanel { Margin = V.Space(14, 5, 10, 11) };
            foreach (var row in part.Rows)
            {
                var name = new TextBlock { Text = row.Label, Width = label - 8, Margin = V.Space(right: 8), Style = (Style)FindResource("Quietly"), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Top };
                var value = new TextBlock { Text = row.Value, ToolTip = row.Tip, TextWrapping = TextWrapping.Wrap };
                if (row.Ink != null)
                {
                    value.FontWeight = FontWeights.SemiBold;
                    value.Foreground = V.Res(Visuals.OfWords(row.Ink));
                    value.Text = row.Value + "   " + row.Note.Replace(' ', '\u00A0');   // (whole on the next line where it does not fit)
                }
                Panel line = row.Link == null ? new DockPanel() : new WrapPanel();   // (the button whole on the next line where it has no room)
                line.Margin = V.Space(bottom: row.Link == null ? 5 : 3);   // (under a reading of two lines too)
                line.Children.Add(name);
                line.Children.Add(value);
                if (row.Link != null)
                {
                    var link = V.Button(row.Link, (s, e) => row.Act(), "RowChip");
                    link.IsEnabled = _test == null;
                    link.ToolTip = row.LinkTip;
                    // Leave the gap under the value so the button also lines up when it fits beside it.
                    link.VerticalAlignment = VerticalAlignment.Top;
                    link.Margin = V.Space(bottom: 5);
                    value.Margin = V.Space(right: 14, bottom: 5);
                    value.VerticalAlignment = VerticalAlignment.Top;   // line up with the first line of a wrapped label
                    line.Children.Add(link);
                }
                rows.Children.Add(line);
            }
            return new StackPanel
            {
                Children = { new Border { Style = (Style)FindResource("PartHead"), Child = new TextBlock { Text = part.Title, Style = V.StyleOf("PaneTitle"), TextTrimming = TextTrimming.CharacterEllipsis } }, rows },
            };
        }

        // the table does not scroll by itself: the wheel over it moves all of the readings
        void Smart_Wheel(object sender, MouseWheelEventArgs e)
        {
            e.Handled = true;
            Readings.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = Readings });
        }

        // ------------------------------------------------------------------ the strip under the readings

        /// <summary>What is to be done now, with the one button for it: a backup where the drive wears out, its files somewhere else
        /// where it is about to fail, cooling or room where the advice says so, nothing where all is well.</summary>
        void ShowWhatNow(DriveHealth d)
        {
            string volumes = string.Join(", ", d.Volumes.Select(v => v.Info.DisplayNameIn(Words.Get)));
            if (volumes.Length == 0) volumes = DriveRow.NameOf(d);
            bool bad = d.Verdict == HealthVerdict.Bad, watch = d.Verdict == HealthVerdict.Watch;
            _full = d.Verdict == HealthVerdict.Good && !d.Hot && DriveAdvice.For(d).Any(a => a.Level >= AdviceLevel.Watch && a.Action == AdviceAction.Cleanup);
            string now = bad ? Words.Get("Back up important files now") : watch ? Words.Get("Keep a current backup")
                : d.Verdict != HealthVerdict.Good ? "" : d.Hot ? Words.Get("Check its cooling") : _full ? Words.Get("Make room on this drive") : Words.Get("Nothing needs to be done.");
            bool well = now.Length == 0 || d.Verdict == HealthVerdict.Good && !d.Hot && !_full;
            if (now.Length == 0) WhatNow.Say(null);
            else WhatNow.Show(well ? ItemSymbol.Sign("IcCheck", "Success") : ItemSymbol.Sign("IcAlert", bad ? "DangerText" : "Warning"), now, volumes);
            MainBtn.Visibility = bad || watch || _full ? Visibility.Visible : Visibility.Collapsed;
            MainBtn.Content = Words.Get(bad ? "Copy files to another drive…" : _full ? "Free up space" : "Open Windows Backup");
            MainBtn.ToolTip = bad ? Words.Get("Opens Copy / Move, where you add the files and choose the other drive.") : null;
        }

        void Main_Click(object sender, RoutedEventArgs e)
        {
            if (Chosen?.Verdict == HealthVerdict.Bad) _main.ShowView("copy");
            else Act(_full ? AdviceAction.Cleanup : AdviceAction.Backup);
        }

        bool _full;   // the drive needs nothing but room

        // ------------------------------------------------------------------ as text

        /// <summary>Everything on the page about the drive as text, to paste into a message or a forum post (the serial number is never
        /// shown, nor copied).</summary>
        string TextOf(DriveHealth d)
        {
            var text = new StringBuilder();
            text.AppendLine(DriveRow.NameOf(d));
            text.AppendLine(About(d));
            text.AppendLine(Words.Get(d.VerdictText) + ". " + WhyOf(d));
            text.AppendLine(Words.Get("This PC") + ": " + ThisPc.Text(Words.Get));
            foreach (Figure figure in Figures.Children)
                if (figure.Visibility == Visibility.Visible) text.AppendLine(figure.Caption + ": " + figure.Value + (figure.Note.Length > 0 ? " (" + figure.Note + ")" : ""));
            if ((_older?.DriveKey == d.Key ? _older : SpeedHistory.Of(d.Key, _history).FirstOrDefault()) is SpeedResult speeds)
            {
                text.AppendLine().AppendLine(Words.Get("Speed"));
                AddSpeeds(text, speeds);
            }
            foreach (var part in PartsOf(d))
            {
                text.AppendLine().AppendLine(part.Title);
                foreach (var row in part.Rows) text.AppendLine("  " + row.Label + ": " + row.Value + (row.Note != null ? " (" + row.Note + ")" : ""));
            }
            if (d.Attributes?.Length > 0)
            {
                var table = new List<string[]> { new[] { Words.Get("ID"), Words.Get("Attribute"), Words.Get("Current"), Words.Get("Worst"), Words.Get("Limit"), Words.Get("Raw value") } };
                table.AddRange(d.Attributes.Select(a => new[] { a.Id.ToString(), SmartName(a.Id), a.Current.ToString(), a.Worst.ToString(), a.Limit == 0 ? "" : a.Limit.ToString(), a.Raw.ToString("X") }));
                var widths = Enumerable.Range(0, table[0].Length).Select(c => table.Max(row => row[c].Length)).ToArray();
                text.AppendLine().AppendLine(Words.Get("SMART attributes"));
                foreach (var row in table)
                    text.AppendLine(string.Join("  ", row.Select((cell, c) => c == 1 ? cell.PadRight(widths[c]) : cell.PadLeft(widths[c]))).TrimEnd());
            }
            return text.ToString();
        }

        void CopyReadings_Click(object sender, RoutedEventArgs e) => CopyReadings();

        void CopyReadings()
        {
            if (Chosen is DriveHealth drive && Actions.CopyText(TextOf(drive), _main)) _main.Toast(Words.Get("Readings copied."), kind: NoteKind.Done);
        }

        /// <summary>What an attribute counts, by the names most drives give it; the few whose meaning differs from maker to
        /// maker are "Vendor specific", as CrystalDiskInfo calls them when it does not know the drive.</summary>
        static string SmartName(byte id)
        {
            switch (id)
            {
                case 1: return Words.Get("Read error rate");
                case 2: return Words.Get("Throughput performance");
                case 3: return Words.Get("Spin-up time");
                case 4: return Words.Get("Start/stop count");
                case 5: return Words.Get("Reallocated sectors count");
                case 7: return Words.Get("Seek error rate");
                case 8: return Words.Get("Seek time performance");
                case 9: return Words.Get("Power-on hours");
                case 10: return Words.Get("Spin retry count");
                case 11: return Words.Get("Calibration retry count");
                case 12: return Words.Get("Power cycle count");
                case 171: return Words.Get("Program fail count");
                case 172: return Words.Get("Erase fail count");
                case 174: return Words.Get("Unexpected power loss count");
                case 177: return Words.Get("Wear leveling count");
                case 179: return Words.Get("Used reserved block count");
                case 180: return Words.Get("Unused reserved block count");
                case 181: return Words.Get("Program fail count");
                case 182: return Words.Get("Erase fail count");
                case 184: return Words.Get("End-to-end error");
                case 187: return Words.Get("Reported uncorrectable errors");
                case 188: return Words.Get("Command timeout");
                case 189: return Words.Get("High fly writes");
                case 190: return Words.Get("Airflow temperature");
                case 191: return Words.Get("G-sense error rate");
                case 192: return Words.Get("Power-off retract count");
                case 193: return Words.Get("Load/unload cycle count");
                case 194: return Words.Get("Temperature");
                case 195: return Words.Get("Hardware ECC recovered");
                case 196: return Words.Get("Reallocation event count");
                case 197: return Words.Get("Current pending sector count");
                case 198: return Words.Get("Uncorrectable sector count");
                case 199: return Words.Get("UltraDMA CRC error count");
                case 200: return Words.Get("Write error rate");
                case 220: return Words.Get("Disk shift");
                case 222: return Words.Get("Loaded hours");
                case 223: return Words.Get("Load/unload retry count");
                case 224: return Words.Get("Load friction");
                case 226: return Words.Get("Load-in time");
                case 231: return Words.Get("SSD life left");
                case 233: return Words.Get("Media wearout indicator");
                case 240: return Words.Get("Head flying hours");
                case 241: return Words.Get("Total host writes");
                case 242: return Words.Get("Total host reads");
                case 254: return Words.Get("Free fall protection");
                default: return Words.Get("Vendor specific");
            }
        }
    }
}
