using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Documents;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The right side: what is known of the chosen file, what is left of a partial one, what was just saved, or how to get a file back.
    public partial class RecoverView
    {
        const double Narrow = 520;              // a side that is narrower keeps to what matters
        const double TwoFacts = 660;            // room for two facts beside each other, both of them whole

        RecoverRow _detailed;
        RecoverState _detailedState;
        string _detailedTip;
        FrameworkElement _help;
        bool _helpSearched;
        SavedFiles _saved;

        void ShowSide()
        {
            var row = List.SelectedItems.Count == 1 ? List.SelectedItem as RecoverRow : null;
            Details.Visibility = row != null ? Visibility.Visible : Visibility.Collapsed;
            SideView.Visibility = row == null ? Visibility.Visible : Visibility.Collapsed;
            if (row != null) ShowDetails(row);
            else
            {
                CloseDetails();
                SideView.Content = _space?.View ?? _saved?.View ?? Help();
            }
            PlaceFigures();
            PlaceScan();
        }

        /// <summary>In a low window what was chosen is worth more than the counts over it, which the filters say too.</summary>
        void PlaceFigures() => Figures.Visibility =
            ActualHeight > 0 && ActualHeight < 560 && (Details.IsVisible || _space != null || _saved != null) ? Visibility.Collapsed : Visibility.Visible;

        void Page_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            PlaceFigures();
        }

        void CloseDetails()
        {
            if (_detailed == null) return;
            _detailed = null;
            _mapped = null;
            CancelPreview();
        }

        // ------------------------------------------------------------------ nothing chosen: how to get a file back

        FrameworkElement Help()
        {
            bool searched = HasSearch;
            if (_help != null && _helpSearched == searched) return _help;
            _helpSearched = searched;
            string drive = _sources.Length == 1 ? _sources[0].Volume.Root : Words.Get("a drive");
            var steps = new StackPanel { Margin = V.Space(14, 8, 14, 12) };
            void Step(string icon, string title, string text, params string[] bold)
            {
                var sign = V.Icon(icon, 14, V.Res("Text2"));
                sign.VerticalAlignment = VerticalAlignment.Top;
                sign.Margin = V.Space(0, 2, 14, 0);
                DockPanel.SetDock(sign, Dock.Left);
                var words = V.Text("", brush: V.Res("Text2"));
                words.TextWrapping = TextWrapping.Wrap;
                words.LineHeight = 20;
                words.Margin = V.Space(top: 3);
                // (what a button is called stands out in the sentence that tells to press it)
                foreach (string part in text.Split('*')) words.Inlines.Add(new Run(part) { FontWeight = bold.Contains(part) ? FontWeights.SemiBold : FontWeights.Normal });
                steps.Children.Add(new DockPanel { Margin = V.Space(bottom: 22), Children = { sign, new StackPanel { Children = { V.Text(title, weight: FontWeights.SemiBold), words } } } });
            }
            string look = Words.Get("Look for deleted files"), free = Words.Get("Search free space");
            if (searched)
            {
                Step("IcCheck", Words.Get("Mark what you want back"), Words.Get("Then choose where to save it. Files go to another drive, so that nothing is written over what is still being looked for."));
                Step("IcInfo", Words.Get("Choose a file to see more"), Words.Get("Of a partial file you see what is left of it, and what is gone, before you save it."));
            }
            else
            {
                Step("IcTrash", Words.Get("Still in the Recycle Bin"), Words.Get("Mark it in the list and restore it. It goes back to its original folder."));
                Step("IcSearch", Words.Get("Not in the list"), string.Format(Words.Get("Files deleted from removable or network drives, or with Shift+Delete, skip the Recycle Bin. {0} finds what {1} still knows about them."), "*" + look + "*", drive), look);
            }
            Step("IcDrive", Words.Get("Still not found"), string.Format(Words.Get("{0} then reads the unused part of the drive for files that have lost their name."), "*" + free + "*"), free);
            var head = new Border { Style = V.StyleOf("PaneHead"), Child = V.Text(Words.Get("How to get a file back"), "PaneTitle") };
            DockPanel.SetDock(head, Dock.Top);
            return _help = new DockPanel { Children = { head, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = steps } } };
        }

        // ------------------------------------------------------------------ the chosen file

        void ShowDetails(RecoverRow row)
        {
            // (a check that goes on asks for this many times a second)
            // Sorting or filtering a live list can recreate the same row many times during a check.
            if (row != _detailed && _detailed != null && _preview != null && row.Source == _detailed.Source &&
                row.Key == _detailed.Key && row.Found < 0 && row.State == _detailedState && row.StateTip == _detailedTip)
            {
                row.Look = _detailed.Look;
                _detailed = row;
            }
            if (row == _detailed && row.State == _detailedState && row.StateTip == _detailedTip)
            {
                UpdatePreviewAction();
                return;
            }
            (_detailed, _detailedState, _detailedTip) = (row, row.State, row.StateTip);
            ChosenName.Text = row.Name;
            ChosenSize.Text = row.SizeText;
            ChosenSign.Mark = row.Sign;
            ChosenSign.Ink = Theme.Live(row.StateInk);
            ChosenState.Text = row.StateText;
            ChosenState.Foreground = Theme.Live(Visuals.OfWords(row.StateInk));
            ChosenWords.Text = row.StateTip;
            ChosenWords.Visibility = string.IsNullOrEmpty(row.StateTip) ? Visibility.Collapsed : Visibility.Visible;
            ShowFacts(row);
            ShowDamage(row);
        }

        void ShowFacts(RecoverRow row)
        {
            var (deleted, changed) = row.Times();
            bool ofBin = row.State == RecoverState.InBin;
            string Known(long time) => time > 0 ? RecoverRow.Moment(time) : Words.Get("not recorded");
            var facts = new List<(string Name, string Value, bool Path)> { (Words.Get("Original folder"), row.Found >= 0 ? Words.Get("not recorded") : row.Folder, row.Found < 0) };
            if (!ofBin) facts.Add((Words.Get(row.Found >= 0 ? "Made" : "Last change"), Known(row.Found >= 0 ? row.When : changed), false));
            if (ofBin) facts.Add((Words.Get("Moved to the Recycle Bin"), Known(deleted), false));
            else
            {
                string folder = SavedIn(row);
                if (folder != null) facts.Add((Words.Get("Will be saved in"), folder, false));
                facts.Add((Words.Get("Deleted"), Known(deleted), false));
            }
            Facts.Children.Clear();
            Facts.ColumnDefinitions.Clear();
            Facts.RowDefinitions.Clear();
            bool two = SideParts.ActualWidth >= TwoFacts;
            foreach (var width in two ? new[] { GridLength.Auto, new GridLength(1.3, GridUnitType.Star), GridLength.Auto, new GridLength(1, GridUnitType.Star) } : new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star) })
                Facts.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            int across = two ? 2 : 1;
            for (int i = 0; i < facts.Count; i++)
            {
                if (i % across == 0) Facts.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                var name = V.Text(facts[i].Name, brush: V.Res("Text2"));
                var value = V.Text(facts[i].Value ?? "");
                value.TextTrimming = TextTrimming.CharacterEllipsis;
                value.ToolTip = facts[i].Value;
                if (facts[i].Path) value.FlowDirection = FlowDirection.LeftToRight;
                foreach (var text in new[] { name, value })
                {
                    text.VerticalAlignment = VerticalAlignment.Center;
                    text.Margin = V.Space(right: text == name ? 18 : 16);
                    Grid.SetRow(text, i / across);
                    Grid.SetColumn(text, i % across * 2 + (text == name ? 0 : 1));
                    Facts.Children.Add(text);
                }
            }
        }

        /// <summary>Where restoring puts it, inside the folder that is picked; null: nowhere.</summary>
        static string SavedIn(RecoverRow row)
        {
            string apart = row.State == RecoverState.Partly ? Recovery.NotCompleteFolder : row.State == RecoverState.CannotCheck ? Recovery.NotCheckedFolder
                : row.State == RecoverState.AsOfPoint ? Recovery.AsOfPointFolder : row.Found >= 0 && RecoverStates.CanMark(row.State) ? Recovery.FoundFolder : null;
            return apart != null ? string.Format(Words.Get("“{0}”, a separate folder"), apart) : RecoverStates.CanMark(row.State) ? Words.Get("the folder you choose") : null;
        }

        // ------------------------------------------------------------------ what is gone of a partial file, and what is left

        Recovery.DamageRange[] _ranges;
        Recovery.Outcome _mapped;
        int _range;
        CancellationTokenSource _previewing;
        Task _previewRead = Task.CompletedTask;
        Func<FrameworkElement> _preview;

        void CancelPreview()
        {
            _previewing?.Cancel();
            _previewing?.Dispose();
            _previewing = null;
            _preview = null;
            PartView.Content = null;
            PreviewHint.Visibility = Enlarge.Visibility = Visibility.Collapsed;
        }

        void ShowDamage(RecoverRow row)
        {
            Recovery.Outcome result = null;
            if (RecoverStates.Partial(row.State)) row.Source?.Outcomes.TryGetValue(row.Key, out result);
            if (result != null && ReferenceEquals(_mapped, result)) return;
            _mapped = result;
            CancelPreview();
            DamagePanel.Visibility = result == null ? Visibility.Collapsed : Visibility.Visible;
            _ranges = result?.Ranges().ToArray();
            DetailScroll.ScrollToTop();
            Facts.Visibility = Visibility.Visible;
            if (result == null)
            {
                PlaceDamage();
                if (row.State is RecoverState.NotChecked or RecoverState.Checking)
                {
                    Hint(row.StateText);
                    if (row.State == RecoverState.NotChecked && _automaticChecks && !_demo && !row.Source.CheckTask.IsCompleted)
                        _ = PrioritizeSelection(row);
                }
                else if (RecoverStates.Complete(row.State))
                {
                    Hint(Words.Get("Loading"));
                    ReadPreview(row, row.Found >= 0 ? null : row.Source.ListedOutcome(row.Key));
                }
                return;
            }
            _range = 0;
            var ink = Ink(row);
            DamageMap.ShowDamage(result.Bytes, _ranges, ink);
            DamageBar.ShowDamage(result.Bytes, _ranges, ink);
            PlaceDamage();
            if (_ranges.Length > 0) ShowRange();
            ReadPreview(row, result);
        }

        static Brush Ink(RecoverRow row) => ShareBars.Toned(ShareBars.Row(0, FileTypes.OfName(row?.Name), row?.When ?? 0), 1, full: false);

        /// <summary>The file as a map of squares while that is all there is to show, as a thin bar under a picture of what is left.</summary>
        void PlaceDamage()
        {
            bool small = PartView.Content != null;
            PartRow.Height = small || _mapped == null ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            DamageRow.Height = small || _mapped == null || _ranges.Length == 0 ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            bool narrow = SideParts.ActualWidth < Narrow;
            Facts.Visibility = small && _mapped != null && (narrow || SideParts.ActualHeight < 480) ? Visibility.Collapsed : Visibility.Visible;
            if (_mapped == null) return;
            bool located = _ranges.Length > 0;
            DamageMap.Visibility = located && !small ? Visibility.Visible : Visibility.Collapsed;
            DamageBar.Visibility = located && small ? Visibility.Visible : Visibility.Collapsed;
            RangeLine.Visibility = located ? Visibility.Visible : Visibility.Collapsed;
            PrevRange.Content = narrow ? "‹" : Words.Get("Previous");
            NextRange.Content = narrow ? "›" : Words.Get("Next");
            DamageKeys.Children.Clear();
            void KeyOf(string text, bool half)
            {
                var sign = new Grid { Width = 11, Height = 11, Margin = V.Space(left: 14, right: 6), VerticalAlignment = VerticalAlignment.Center };
                sign.Children.Add(new System.Windows.Shapes.Rectangle { Fill = half ? Ink(_detailed) : V.Res("Warning") });
                if (half) sign.Children.Add(new System.Windows.Shapes.Rectangle { Fill = V.Res("Warning"), Height = 5, VerticalAlignment = VerticalAlignment.Bottom });
                var words = V.Text(text, brush: V.Res("Text2"));
                words.VerticalAlignment = VerticalAlignment.Center;
                DamageKeys.Children.Add(sign);
                DamageKeys.Children.Add(words);
            }
            if (_ranges.Any(part => part.Unavailable)) KeyOf(Words.Get("lost"), false);
            if (_ranges.Any(part => !part.Unavailable)) KeyOf(Words.Get("empty, may be intact"), true);
            DamageMap_UnitChanged();
        }

        void DamageMap_UnitChanged()
        {
            if (_mapped == null) return;
            DamageLegend.Text = _ranges.Length == 0 ? Words.Get("The check found damage but could not locate it within the file.")
                : DamageMap.Visibility == Visibility.Visible ? string.Format(Words.Get("one square is {0}"), Format.Bytes(DamageMap.Unit)) : "";
            DamageLegend.ToolTip = _mapped.Blanks.UnmappedFrom < _mapped.Written
                ? string.Format(Words.Get("Further zero ranges from byte {0} were counted without recording their positions."), _mapped.Blanks.UnmappedFrom.ToString("N0")) : null;
        }

        void DamageMap_Chosen(int range)
        {
            _range = range;
            ShowRange();
        }

        void ShowRange()
        {
            DamageMap.SelectRange(_range);
            DamageBar.SelectRange(_range);
            var part = _ranges[_range];
            string size = Format.Bytes(part.End - part.Start), number = (_range + 1).ToString("N0"), all = _ranges.Length.ToString("N0");
            RangeText.Text = _ranges.Length == 1 ? string.Format(Words.Get(part.Unavailable ? "One damaged part, {0}" : "One empty part, {0}. It may be intact."), size)
                : string.Format(Words.Get(part.Unavailable ? "Damaged part {0} of {1}, {2}" : "Empty part {0} of {1}, {2}. It may be intact."), number, all, size);
            RangeText.ToolTip = string.Format(part.Unavailable ? Words.Get("Unavailable from byte {0} to {1} ({2} bytes)") : Words.Get("Reads as zero from byte {0} to {1} ({2} bytes)"),
                part.Start.ToString("N0"), (part.End - 1).ToString("N0"), (part.End - part.Start).ToString("N0")) + "\n" +
                Words.Get("Byte offsets in the original file, starting at zero. Both endpoints are included.");
            RangeButtons.Visibility = _ranges.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            PrevRange.IsEnabled = _range > 0;
            NextRange.IsEnabled = _range + 1 < _ranges.Length;
        }

        void PrevRange_Click(object sender, RoutedEventArgs e) { if (_range > 0) { _range--; ShowRange(); } }
        void NextRange_Click(object sender, RoutedEventArgs e) { if (_range + 1 < _ranges.Length) { _range++; ShowRange(); } }

#if TESTS
        Func<RecoverRow, RecoveryPreview> _madeUpPreview;
#endif

        async Task PrioritizeSelection(RecoverRow row)
        {
            // A brief stop on a row moves it ahead of the remaining automatic checks. A pause stays a pause.
            await Task.Delay(150);
            if (row == _detailed && !_detached && IsVisible && _automaticChecks && _checkPause?.Paused != true &&
                !row.Source.CheckTask.IsCompleted && row.State == RecoverState.NotChecked && CheckBtn.IsEnabled)
                row.Source.PriorityChecks.Enqueue(row.Key);
        }

        void Hint(string state, bool restore = false)
        {
            PreviewHint.Visibility = Visibility.Visible;
            PreviewStatus.Text = state;
            PreviewAction.Visibility = restore || _detailedState == RecoverState.NotChecked ? Visibility.Visible : Visibility.Collapsed;
            UpdatePreviewAction();
        }

        void UpdatePreviewAction()
        {
            if (PreviewHint.Visibility != Visibility.Visible || PreviewAction.Visibility != Visibility.Visible) return;
            bool check = _detailedState == RecoverState.NotChecked;
            bool paused = !_checkTask.IsCompleted && _checkPause?.Paused == true;
            PreviewAction.Content = !check ? Words.Get("Restore…") : paused ? Words.Get("Resume file checks") : Words.Get("Check now");
            PreviewAction.ToolTip = check ? null : RestoreRefused();
            PreviewAction.IsEnabled = check ? CheckBtn.IsEnabled : PreviewAction.ToolTip == null;
        }

        void Enlarge_Click(object sender, RoutedEventArgs e)
        {
            if (_detailed == null) return;
            if (_detailed.State == RecoverState.NotChecked && !_checkTask.IsCompleted && _checkPause?.Paused == true)
                CheckPause_Click(sender, e);
            OpenFile(_detailed);
        }

        async void OpenFile(RecoverRow row)
        {
            if (row == null || row != _detailed || _detached) return;
            if (row.State == RecoverState.NotChecked)
            {
                if (!_demo && CheckBtn.IsEnabled && _checkPause?.Paused != true) StartCheck(new List<RecoverRow> { row });
                return;
            }
            if (!RecoverStates.Complete(row.State) && !RecoverStates.Partial(row.State)) return;
            // A double click may beat the preview. Never open a different row if the selection changes meanwhile.
            var reading = _previewRead;
            await reading;
            if (_detached || !IsVisible || row != _detailed || reading != _previewRead) return;
            if (_preview == null)
            {
                if (row.State != RecoverState.SavedInPart) Restore(new List<RecoverRow> { row });
                return;
            }
            var owner = Window.GetWindow(this);
            var window = Dialogs.NewWindow(owner, row.Name);
            var room = Dialogs.Room(owner);
            var head = Dialogs.Header(row.Name, window.Close, beside: V.Text(row.StateText, brush: ChosenState.Foreground));
            DockPanel.SetDock(head, Dock.Top);
            var view = _preview();
            if (view is TextBlock || view is DockPanel)
                view = new ScrollViewer { Content = view, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Dialogs.Card(window, new DockPanel { Width = room.Width, Height = room.Height, Children = { head, view } });
            window.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) window.Close(); };
            Dialogs.ShowModal(window);
        }

        void ReadPreview(RecoverRow row, Recovery.Outcome result)
        {
            _previewing = new CancellationTokenSource();
            _previewRead = ShowPart(row, result, _previewRead, _previewing.Token);
        }

        /// <summary>Keep at most one decoder running, even when stepping quickly through large pictures.</summary>
        async Task ShowPart(RecoverRow row, Recovery.Outcome result, Task previous, CancellationToken token)
        {
            var found = row.Source.Search;
            var free = row.Source.Free;
            RecoveryPreview part;
            System.Windows.Media.Imaging.BitmapSource picture = null;
#if TESTS
            if (_madeUpPreview != null)
            {
                part = _madeUpPreview(row);
                if (part?.Picture != null) picture = PartPhoto.Read(part.Picture);
                Show();
                return;
            }
#endif
            if (found == null || (row.Found >= 0 ? free == null : result == null))
            {
                part = null;
                Show();
                return;
            }
            try
            {
                // (stepping through the list with the arrow keys reads nothing)
                await previous;
                await Task.Delay(120, token);
                part = await Task.Run(() =>
                {
                    var made = Recovery.PreviewOf(found, row.File, free, row.Found, row.Name, result, token);
                    if (made?.Picture != null) picture = PartPhoto.Read(made.Picture);
                    return made;
                });
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) when (ex is IOException || ex is InvalidOperationException || ex is InvalidDataException ||
                                       ex is UnauthorizedAccessException || ex is ArgumentException || ex is OverflowException || ex is OutOfMemoryException)
            {
                part = null;
            }
            if (!_detached && !token.IsCancellationRequested && row.Source.Search == found) Show();

            void Show()
            {
                // Only the current selection owns a full preview. A partial file can also appear on the saved-files card.
                double top = part?.Top ?? 1;
                bool partial = _mapped != null;
                if (picture != null)
                {
                    part = null;   // the encoded file need not live as long as the picture
                    _preview = () => new PartPhoto(picture, top);
                    if (partial) row.Look = () => new PartPhoto(picture, top, small: true);
                }
                else if (part?.Entries != null)
                {
                    _preview = () => ArchiveView(part);
                    if (partial) row.Look = () => new ArchiveMap(part.Entries);
                }
                else if (part?.Text != null) _preview = () => TextView(part.Text, partial);
                if (_preview == null)
                {
                    if (!partial) Hint(Words.Get("Unavailable"), restore: true);
                    return;
                }
                PreviewHint.Visibility = Visibility.Collapsed;
                Enlarge.Visibility = Visibility.Visible;
                PartView.Content = _preview();
                if (picture != null && top < 1) ChosenWords.Text = Words.Get("This is the picture as it will be saved. It can only be read up to the first damaged part, so everything below that is missing.");
                PlaceDamage();
                PlaceScan();
            }
        }

        static FrameworkElement TextView(string text, bool partial)
        {
            var words = V.Text(text);
            words.FontFamily = new System.Windows.Media.FontFamily("Consolas");
            words.TextWrapping = TextWrapping.Wrap;
            if (!partial) return words;
            var title = V.Text(Words.Get("Around the first damaged part"), "PaneTitle");
            title.Margin = V.Space(bottom: 6);
            DockPanel.SetDock(title, Dock.Top);
            return new DockPanel { Children = { title, words } };
        }

        sealed class MissingEntry
        {
            public string Name { get; internal set; }
            public string Folder { get; internal set; }
            public string SizeText => Format.Bytes(Bytes);
            internal long Bytes;
            public ItemSymbol Icon => ItemSymbol.File(FileTypes.OfName(Name));
            public double BarShare { get; internal set; }
            public double BarWithin => 0;
            public Brush BarInk => ShareBars.BehindRows ? ShareBars.Row(0, FileTypes.OfName(Name)) : null;
        }

        FrameworkElement ArchiveView(RecoveryPreview part)
        {
            var title = V.Text(Words.Get("What can be recovered"), "PaneTitle");
            var key = V.Text(Words.Get("missing"), brush: V.Res("Text2"));
            key.VerticalAlignment = VerticalAlignment.Center;
            var sign = new Border { Width = 11, Height = 11, BorderThickness = new Thickness(1.5), BorderBrush = V.Res("Warning"), Margin = V.Space(right: 7), VerticalAlignment = VerticalAlignment.Center };
            var legend = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { sign, key } };
            var missing = part.Entries.Where(entry => entry.Missing).OrderByDescending(entry => entry.Bytes).Select(entry =>
            {
                int slash = entry.Name.LastIndexOf('/');
                return new MissingEntry { Name = entry.Name.Substring(slash + 1), Folder = slash < 0 ? "" : entry.Name.Substring(0, slash).Replace('/', '\\'), Bytes = entry.Bytes };
            }).ToList();
            var head = V.Text("", "PaneTitle");
            head.Text = string.Format(Words.Get(missing.Count == 1 ? "1 entry is missing" : "{0} entries are missing"), missing.Count.ToString("N0"));
            var total = V.Text(Format.Bytes(missing.Sum(entry => entry.Bytes)), brush: V.Res("Text2"));
            total.Margin = V.Space(left: 14);
            var table = missing.Count > 0 ? MissingTable(missing) : new ListView();
            var grid = new Grid();
            foreach (var height in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) grid.RowDefinitions.Add(new RowDefinition { Height = height });
            FrameworkElement[] parts =
            {
                new Grid { Margin = V.Space(bottom: 6), Children = { title, legend } }, new ArchiveMap(part.Entries),
                new StackPanel { Orientation = Orientation.Horizontal, Margin = V.Space(top: 10, bottom: 2), Children = { head, total } }, table,
            };
            for (int i = 0; i < parts.Length; i++)
            {
                Grid.SetRow(parts[i], i);
                grid.Children.Add(parts[i]);
            }
            if (missing.Count == 0) legend.Visibility = parts[2].Visibility = parts[3].Visibility = Visibility.Collapsed;
            return grid;
        }

        /// <summary>The entries that are gone; a click on a heading sorts them.</summary>
        static ListView MissingTable(List<MissingEntry> entries)
        {
            const double Rows = 3.5;
            var names = Core.Organize.Organizer.LogicalComparer.Instance;
            long largest = Math.Max(1, entries.Max(entry => entry.Bytes));
            foreach (var entry in entries) entry.BarShare = entry.Bytes / (double)largest;
            return new SmallTable<MissingEntry>(Words.Get("Missing entries"), entries) { ItemContainerStyle = V.StyleOf("BarRow"), MaxHeight = 28 + 28 * Rows, Margin = V.Space(left: -10, right: -14) }
                .Column(Words.Get("Name"), 260, nameof(MissingEntry.Name), all => all.OrderBy(entry => entry.Name, names), icon: nameof(MissingEntry.Icon))
                .Column(Words.Get("Size"), 90, nameof(MissingEntry.SizeText), all => all.OrderBy(entry => entry.Bytes), number: true)
                .Column(Words.Get("Folder in the archive"), 220, nameof(MissingEntry.Folder), all => all.OrderBy(entry => entry.Folder, names))
                .SortedBy(nameof(MissingEntry.SizeText), descending: true);
        }

        // ------------------------------------------------------------------ what was just saved

        /// <summary>What was written where, with the note that says what is missing from partial files, and what these look like.</summary>
        sealed class SavedFiles
        {
            const int NoteText = 8000;

            internal readonly FrameworkElement View;

            internal SavedFiles(MainWindow main, List<RecoverRow> rows, int whole, int partial, string folder, TimeSpan took, Action close)
            {
                string at = whole > 0 ? folder : Path.Combine(folder, Recovery.NotCompleteFolder);
                var title = V.Text(whole == 0 ? string.Format(Words.Get(partial == 1 ? "Saved 1 partial file" : "Saved {0} partial files"), partial.ToString("N0"))
                    : partial == 0 ? string.Format(Words.Get(whole == 1 ? "Restored 1 file" : "Restored {0} files"), whole.ToString("N0"))
                    : string.Format(Words.Get("Restored {0} and saved {1}"), ToolList.Count(whole, "file", "files"), ToolList.Count(partial, "partial file", "partial files")), "PaneTitle");
                var time = new Took { Margin = V.Space(left: 10), VerticalAlignment = VerticalAlignment.Center };
                time.Show(took);
                var cross = V.Button(null, (s, e) => close(), "CloseButton");
                Controls.Pane.SetCloses(cross, true);
                DockPanel.SetDock(cross, Dock.Right);
                var head = new Border { Style = V.StyleOf("PaneHead"), Child = new DockPanel { Children = { cross, new StackPanel { Orientation = Orientation.Horizontal, Children = { title, time } } } } };

                var path = V.Text(at);
                path.FlowDirection = FlowDirection.LeftToRight;
                path.TextTrimming = TextTrimming.CharacterEllipsis;
                path.VerticalAlignment = VerticalAlignment.Center;
                path.ToolTip = at;
                var copy = V.Button(Words.Get("Copy path"), (s, e) => Actions.CopyPath(at, main), "StripButton");
                copy.Tag = Visuals.Icon("IcCopy");
                var open = V.Button(Words.Get("Open in File Explorer"), (s, e) => Actions.ShowInExplorer(rows.FirstOrDefault(row => row.State == RecoverState.Restored || whole == 0)?.Saved ?? at), "StripButton");
                open.Tag = Visuals.Icon("IcFolder");
                open.Margin = V.Space(left: 8, right: -8);
                var acts = new StackPanel { Orientation = Orientation.Horizontal, Children = { copy, open } };
                DockPanel.SetDock(acts, Dock.Right);
                var body = new StackPanel { Margin = V.Space(14, 0, 14, 12) };
                body.Children.Add(new DockPanel { Children = { acts, path } });
                void Say(string words)
                {
                    var text = V.Text(words, brush: V.Res("Text2"));
                    text.TextWrapping = TextWrapping.Wrap;
                    text.Margin = V.Space(top: 4, bottom: 4);
                    body.Children.Add(text);
                }
                Say(partial == 0 ? Words.Get("Each file was read back after it was written, and matches what was read from the drive.")
                    : whole == 0 ? Words.Get("Saved apart from your complete files, so you can tell them apart.")
                    : string.Format(Words.Get("The partial files are in “{0}”, apart from your complete files, so you can tell them apart."), Recovery.NotCompleteFolder));
                if (partial > 0) AddPartial(body, rows, Path.Combine(folder, Recovery.NotCompleteFolder));
                DockPanel.SetDock(head, Dock.Top);
                View = new DockPanel { Children = { head, new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Content = body } } };
            }

#if TESTS
            internal static string Note;        // (a made-up one, for pictures)
#endif

            static void AddPartial(StackPanel body, List<RecoverRow> rows, string folder)
            {
                // one or two are shown as they are now; of more, the note says all there is to say
                var parts = rows.Where(row => row.State == RecoverState.SavedInPart).ToList();
                if (parts.Count <= 2)
                {
                    var pictures = new Grid { Margin = V.Space(top: 10) };
                    foreach (var row in parts)
                    {
                        if (pictures.Children.Count > 0) pictures.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                        pictures.ColumnDefinitions.Add(new ColumnDefinition());
                        var name = V.Text(row.Name);
                        name.FlowDirection = FlowDirection.LeftToRight;
                        name.TextTrimming = TextTrimming.CharacterEllipsis;
                        var share = V.Text(row.Share >= 0 ? Format.Percent(row.Share / 100.0, 0) : "", weight: FontWeights.SemiBold);
                        var sign = new StateSign { Mark = SignMark.Part, Ink = V.Res("Warning"), Margin = V.Space(left: 12, right: 7) };
                        var end = new StackPanel { Orientation = Orientation.Horizontal, Children = { sign, share } };
                        DockPanel.SetDock(end, Dock.Right);
                        var line = new DockPanel { Margin = V.Space(top: 7), Children = { end, name } };
                        DockPanel.SetDock(line, Dock.Bottom);
                        var one = new DockPanel { Children = { line } };
                        if (row.Look?.Invoke() is FrameworkElement look)
                        {
                            look.Height = 215;
                            one.Children.Add(look);
                        }
                        Grid.SetColumn(one, pictures.ColumnDefinitions.Count - 1);
                        pictures.Children.Add(one);
                    }
                    body.Children.Add(pictures);
                }
                string note = null;
#if TESTS
                note = Note;
#endif
                try { note ??= File.ReadAllText(Path.Combine(folder, Recovery.NoteName)); }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return; }
                var title = V.Text(Recovery.NoteName, "PaneTitle");
                var beside = V.Text(Words.Get("saved beside them"), brush: V.Res("Text2"));
                beside.Margin = V.Space(left: 10);
                body.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = V.Space(top: 18, bottom: 6), Children = { title, beside } });
                // (the newest lines are at its end)
                var text = V.Text(note.Length > NoteText ? "…" + note.Substring(NameText.Whole(note, note.Length - NoteText, 1)) : note.Trim(), brush: V.Res("Text2"));
                text.FontFamily = new System.Windows.Media.FontFamily("Consolas");
                text.TextWrapping = TextWrapping.Wrap;
                body.Children.Add(text);
            }
        }
    }
}
