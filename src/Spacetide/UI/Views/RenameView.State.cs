using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The Rename page: which names are listed, and what the head of the list, the figures and the strip under the page say.
    public partial class RenameView
    {
        /// <summary>Which names are listed, by what becomes of them.</summary>
        enum Only { All, New, Same, Attention, Taken, Invalid, Gone, Numbered, Protected }

        Only _only;
        LazyRows<Row> _rows;
        /// <summary>The names listed, by their number in the list and in the order shown; null while all are.</summary>
        int[] _view;
        readonly Figure _newNames = new Figure(Words.Get("New names")), _sameNames = new Figure(Words.Get("Keep their names")), _attention = new Figure(Words.Get("Need attention"));

        /// <summary>The names on screen are worked out for the list as it is.</summary>
        bool Current => _shown != null && (_done != null || ReferenceEquals(_shown.List, _list) && _shown.Edits == _list.Edits);

        static bool NeedsLook(FileState s) => s == FileState.Taken || s == FileState.Ring || s == FileState.Invalid || s == FileState.Gone || s == FileState.Failed;

        static bool Belongs(Only only, FileState s) => only switch
        {
            Only.New => RenamePlan.WillRename(s) || s == FileState.Renamed,
            Only.Same => s == FileState.Unchanged || s == FileState.Protected,
            Only.Attention => NeedsLook(s),
            Only.Taken => s == FileState.Taken || s == FileState.Ring,
            Only.Invalid => s == FileState.Invalid,
            Only.Gone => s == FileState.Gone,
            Only.Numbered => s == FileState.Numbered,
            Only.Protected => s == FileState.Protected,
            _ => true,
        };

        void ShowOnly(Only only)
        {
            if (_only == only) return;
            _only = only;
            ShowRows();
            ShowState();
        }

        int[] View()
        {
            if (_only == Only.All || !Current) return _included;
            var state = _shown.State;
            var found = new List<int>();
            int of = _included?.Length ?? _list.Count;
            for (int k = 0; k < of; k++)
            {
                int i = _included?[k] ?? k;
                if (Belongs(_only, state[i])) found.Add(i);
            }
            if (found.Count > 0) return found.ToArray();
            _only = Only.All;   // none of them left: a list that goes empty while a rule is written would say nothing
            return _included;
        }

        /// <summary>Lists the names again. While they are the same ones the rows stay, with what is picked, and only read what is new of them.</summary>
        void ShowRows(bool sameFiles = true, (string Name, string Folder) lead = default)
        {
            var view = View();
            bool same = sameFiles && _rows != null && Same(view, _view);
            _view = view;
            if (same)
            {
                MakeHeads();
                _rows.Each(row => row.Refresh());
            }
            else NewRows(lead.Name == null ? Lead : lead);   // (other rows of the same names: the one picked stays picked)
            FitColumns();
            FitWords();
        }

        static bool Same(int[] a, int[] b)
        {
            if (a == b) return true;
            if (a?.Length != b?.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        void NewRows((string Name, string Folder) lead)
        {
            MakeHeads();
            bool keys = List.IsKeyboardFocusWithin;
            int count = _view?.Length ?? _list.Count;
            if (count == 0 && _heads != null && (_view == null || _headBare != null)) _rows = new LazyRows<Row>(1, place => new Row(this, -1, place), row => row.Position);
            else _rows = new LazyRows<Row>(count, place => new Row(this, _view?[place] ?? place, place), row => row.Position);
            List.ItemsSource = _rows;
            int at = lead.Name == null ? -1 : PlaceOf(lead);
            if (at < 0) return;
            List.SelectedIndex = at;
            List.ScrollIntoView(_rows[at]);
            if (keys) FocusRow(at);   // (its row was made anew)
        }

        int PlaceOf((string Name, string Folder) lead)
        {
            int count = _view?.Length ?? _list.Count;
            for (int place = 0; place < count; place++)
            {
                int i = _view?[place] ?? place;
                if (ReferenceEquals(_list.Name[i], lead.Name) && string.Equals(_list.Folders[_list.Folder[i]].Path, lead.Folder, StringComparison.OrdinalIgnoreCase)) return place;
            }
            return -1;
        }

        int _words;

        // The State column is as wide as the words in it need.
        void FitWords()
        {
            var p = Current ? _shown : null;
            int words = p == null ? 0 : (p.Taken > 0 ? 1 : 0) | (p.Invalid > 0 ? 2 : 0) | (p.Protected > 0 ? 4 : 0) | (p.Gone > 0 ? 8 : 0);
            // Column choices can measure these words again after Undo has let go of the result.
            if (p != null && _done?.Failed > 0) words |= _done.Rights ? 32 : 16;
            if (_words == words && _fitted == _list.Count) return;
            _words = words;
            _fitted = _list.Count;
            _columns.ContentChanged();
        }

        int _fitted = -1;

        IEnumerable<string> StateWords()
        {
            if ((_words & 1) != 0) yield return Words.Get("Taken");
            if ((_words & 2) != 0) yield return Words.Get("Not allowed");
            if ((_words & 4) != 0)
                foreach (string kept in new[] { "Main folder", "App folder", "System" }) yield return Words.Get(kept);
            if ((_words & 8) != 0) yield return Words.Get("Gone");
            if ((_words & 16) != 0) yield return Words.Get(Elevation.IsAdministrator ? "No access" : "Failed");
            if ((_words & 32) != 0) yield return Words.Get("Needs administrator");
        }

        // ------------------------------------------------------------------ what the page says

        /// <summary>The head of the list, the figures, the strip and its buttons, for whatever the page is doing.</summary>
        void ShowState()
        {
            bool empty = _list.Count == 0 && _list.Added.Length == 0, none = !empty && _rows?.Count == 0, building = _build != null;
            List.Visibility = empty ? Visibility.Hidden : Visibility.Visible;   // (not collapsed: its columns are to know their room before the first row comes)
            EmptyPreview.Visibility = empty && !building ? Visibility.Visible : Visibility.Collapsed;
            if (none && _list.Count == 0 && _view == null) NoneListed.Say(Words.Get("No files found"));   // (what was added holds nothing to rename: no filter is to blame)
            else if (none && _filtering && _filterProblem == null) NoneListed.Say(Words.Get("Filtering items…"));
            else NoneListed.Show(none, _filterProblem);
            AddBtn.Style = V.StyleOf(empty ? "AddItems" : "AddMore");
            ClearBtn.Visibility = FiltersBtn.Visibility = ColumnsBtn.Visibility = empty || _done != null ? Visibility.Collapsed : Visibility.Visible;
            // More can be added while something is added already: it joins the same list. What works on the list waits for it.
            AddBtn.IsEnabled = !Working;
            string wait = building ? Words.Get("Wait until the items are added, or stop.") : null;
            foreach (FrameworkElement tool in new FrameworkElement[] { NameFilter, BackBtn, StartOver, ClearBtn, FiltersBtn, ColumnsBtn, FoldersBtn, ClashPicker }) V.Hold(tool, Working, wait);
            FoldersBtn.Visibility = _list.Added.Length == 0 || _done != null ? Visibility.Collapsed : Visibility.Visible;
            // where the names are from: the one folder by its name, several by their number
            FoldersBtn.Content = _list.Added.Length == 0 ? null : string.Format(Words.Get("From {0}"), _list.Added.Length > 1 ? ToolList.Items(_list.Added.Length, _list.Added.Length)
                : ScanSet.IsDriveRoot(_list.Added[0].Path) ? LocationButton.DriveName(_list.Added[0].Path) : ScanSet.ShortName(_list.Added[0].Path));
            if (!building) FoldersBtn.ToolTip = (_list.Added.Length == 1 ? _list.Added[0].Path + "\n" : "") + Words.Get("The folders you added, and what gets renamed in each");
            ShowHead(empty);
            ShowFilters(empty);
            ShowFigures();
            ShowStrip();
            bool used = _done != null;
            Panes.SideUseful = !used;
            RulesUsed.Visibility = used && Rules.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            RuleActions.Visibility = used ? Visibility.Collapsed : Visibility.Visible;
            RuleList.IsEnabled = ExamplePanel.IsEnabled = StartHint.IsEnabled = Presets.IsEnabled = !used && !Working;
            RuleActions.IsEnabled = !Working;
            RuleList.Opacity = ExamplePanel.Opacity = used ? 0.55 : 1;
            RefreshRuleCount();
            _main.UpdateNavigation();   // (Refresh follows what is listed)
        }

        void ShowHead(bool empty)
        {
            var notes = new List<(string Text, Only Only, string Ink)>();
            DoneTitle.Visibility = _done != null && !Working && _build == null ? Visibility.Visible : Visibility.Collapsed;
            ShowFixRule();
            ShowCheck();
            if (_build != null)
            {
                Spent.Show(null);
                Summary.Text = empty ? Words.Get("Adding items…") : string.Format(Words.Get("Adding to {0}…"), Items(_list.Count, _list.Directories));
                ClearNotes();
                return;
            }
            if (_done != null && Working)   // (the rest of a run, or its undo: what that did is not so any more)
            {
                Spent.Show(null);
                Summary.Text = Items(_list.Count, _list.Directories);
                ClearNotes();
                return;
            }
            Spent.Show(_done != null ? _done.Time : Current && !_planning && !empty && Rules.Count > 0 && _shown.Problem == null ? _planned : (TimeSpan?)null);
            if (_done != null) DoneTitle.Text = SayDone(notes);
            Summary.Text = _done != null || empty ? "" : SayNames(notes);
            ClearNotes();
            foreach (var (text, only, ink) in notes)
            {
                // under the list, after the count; what a finished run could not do stands over it, beside what it did
                bool over = _done != null && ink != "Text2";
                var note = Note(text, only, ink, over);
                OneLine.SetDrop(note, over ? 1 + _notes.Count : ink == "Text2" ? 5 : 2);   // (the figures and the State column say it too)
                if (over) note.HorizontalAlignment = HorizontalAlignment.Right;
                var line = over ? ListHead : ListEnd;
                line.Children.Insert(over ? line.Children.IndexOf(FixRule) + 1 : line.Children.IndexOf(CheckNote), note);
                _notes.Add(note);
            }
        }

        readonly List<FrameworkElement> _notes = new List<FrameworkElement>();

        void ClearNotes()
        {
            foreach (var note in _notes) ((OneLine)note.Parent).Children.Remove(note);
            _notes.Clear();
        }

        // A few words on the names; those that speak of some of them list only these.
        FrameworkElement Note(string text, Only only, string ink, bool plate)
        {
            FrameworkElement note;
            if (only == Only.All) note = V.Text(text, brush: V.Res(Visuals.OfWords(ink)));
            else
            {
                note = V.Button(text, (s, e) => ShowOnly(only), plate ? "Chip" : "StatusCommand");
                if (ink != "Text2") ((Button)note).Foreground = V.Res(Visuals.OfWords(ink));
                note.ToolTip = Words.Get("List only these");
            }
            note.VerticalAlignment = VerticalAlignment.Center;
            return note;
        }

        string SayDone(List<(string, Only, string)> notes)
        {
            if (_done.Failed > 0) notes.Add((string.Format(Words.Get("{0} could not be renamed"), _done.Failed.ToString("N0")), Only.Attention, "Warning"));
            Refused(_shown, notes);
            int kept = _shown.Unchanged + _shown.Protected;
            if (kept > 0) notes.Add((kept == 1 ? Words.Get("1 kept its name") : string.Format(Words.Get("{0} kept their names"), kept.ToString("N0")), Only.Same, "Text2"));
            if (_done.Error != null) notes.Add((string.Format(Words.Get("Stopped by an error: {0}"), _done.Error), Only.All, "DangerText"));
            return SayRenamed(_done);
        }

        string SayNames(List<(string, Only, string)> notes)
        {
            var p = Current ? _shown : null;
            int visible = MatchCount;
            string all = ToolList.Items(_list.Count, _list.Directories, of: visible != _list.Count);
            string shown = visible == _list.Count ? all : string.Format(Words.Get("{0} of {1}"), visible.ToString("N0"), all);
            if (p == null || visible == 0) return shown;
            if (p.Problem != null)
            {
                if (p.ProblemRule < 0) notes.Add((p.Problem, Only.All, "Text2"));   // (of a rule: Fix rule is there)
                return shown;
            }
            if (p.Rules.NeedsTags && p.Pending == 0) Count(notes, visible, "1 name checked", "{0} names checked", Only.All);
            Refused(p, notes);
            Count(notes, p.Numbered, "1 numbered to avoid a name conflict", "{0} numbered to avoid name conflicts", Only.Numbered, "Warning");
            Count(notes, p.Protected, "1 protected", "{0} protected", Only.Protected);
            // (a file that does not say what a rule asks - no date taken, no artist - is not one whose name Windows refuses)
            Count(notes, p.Unsaid, "1 item lacks a detail a rule uses", "{0} items lack a detail a rule uses", Only.All);
            if (p.Pending > 0) return shown + ", " + string.Format(Words.Get("{0} checked, {1} still to check"), p.Sampled.ToString("N0"), p.Pending.ToString("N0"));
            if (p.Ready == visible) return string.Format(p.Ready == 1 ? Words.Get("{0} gets a new name") : Words.Get("{0} get new names"), shown);
            if (p.Ready > 0) return shown + ", " + string.Format(p.Ready == 1 ? Words.Get("{0} gets a new name") : Words.Get("{0} get new names"), p.Ready.ToString("N0"));
            if (p.Unchanged > 0) notes.Insert(0, (WhyNoneChange(p), Only.All, "Text2"));
            return shown;
        }

        static void Count(List<(string, Only, string)> notes, int count, string one, string many, Only only, string ink = "Text2")
        {
            if (count > 0) notes.Add((count == 1 ? Words.Get(one) : string.Format(Words.Get(many), count.ToString("N0")), only, ink));
        }

        // The names that cannot be given, before a run and after it.
        static void Refused(RenamePlan p, List<(string, Only, string)> notes)
        {
            Count(notes, p.Taken, "1 name is taken", "{0} names are taken", Only.Taken, "Warning");
            Count(notes, p.Invalid, "1 name is not allowed", "{0} names are not allowed", Only.Invalid, "DangerText");
            Count(notes, p.Gone, "1 item no longer exists", "{0} items no longer exist", Only.Gone, "Warning");
        }

        static string WhyNoneChange(RenamePlan p)
        {
            // a regular expression that looks for a dot - an extension, most likely - and sees the names without theirs
            bool dotUnseen = Rules.Any(r => r.On && r.Kind == RuleKind.Replace && !r.WholeName && (r.Text ?? "").Contains(@"\.") &&
                                            (r.Pattern || r.Text.Length > 2 && r.Text[0] == '/' && r.Text[r.Text.Length - 1] == '/'));
            return Rules.Count == 0 ? Words.Get("Add a rule to see new names") : !Rules.Any(r => r.On) ? Words.Get("Turn a rule on to see new names")
                : p.IsEmpty ? Words.Get("Fill in a rule to see new names")
                : dotUnseen ? Words.Get("No names change. Select “Include extension” to match the dot before the extension") : Words.Get("No names change");
        }

        static string Titled(Only only) => only switch
        {
            Only.New => Words.Get("New names"),
            Only.Same => Words.Get("Keep their names"),
            Only.Attention => Words.Get("Need attention"),
            Only.Taken => Words.Get("Taken"),
            Only.Invalid => Words.Get("Not allowed"),
            Only.Gone => Words.Get("Gone"),
            Only.Numbered => Words.Get("Numbered"),
            Only.Protected => Words.Get("Protected"),
            _ => Words.Get("All names"),
        };

        void ShowFilters(bool empty)
        {
            string typed = NameFilter.Text.Trim();
            empty |= _list.Count == 0;   // (a folder without anything to rename)
            FiltersBtn.On = _only == Only.All ? 0 : 1;
            Filtered.Say(_view?.Length ?? _list.Count, _list.Count, NameFilter.PatternNotice);
            Filtered.Show(() => { NameFilter.Clear(); ShowOnly(Only.All); },
                (empty || _included == null || typed.Length == 0 ? null : ActiveFilterBar.Typed(typed), NameFilter.Clear, null),
                (empty || _only == Only.All ? null : Titled(_only), () => ShowOnly(Only.All), null));
        }

        int Counted(Only only)
        {
            var p = _shown;
            return only switch
            {
                Only.All => MatchCount,
                Only.New => _done?.Count ?? p.Ready,
                Only.Same => p.Unchanged + p.Protected,
                Only.Attention => p.Taken + p.Invalid + p.Gone + (_done?.Failed ?? 0),
                Only.Taken => p.Taken,
                Only.Invalid => p.Invalid,
                Only.Gone => p.Gone,
                Only.Numbered => p.Numbered,
                _ => p.Protected,
            };
        }

        /// <summary>A click on one of the figures lists just those names, and another one all of them again.</summary>
        IEnumerable<(Figure Figure, Only Only)> Listed => new[] { (_newNames, Only.New), (_sameNames, Only.Same), (_attention, Only.Attention) };

        /// <summary>
        /// The three figures over the rules, where the window is high enough for them and the rules.  They stand still while a rule is
        /// written: the last ones stay until the names are worked out, and a rule that cannot be used has none.
        /// </summary>
        void ShowFigures()
        {
            bool show = _done == null && MatchCount > 0 && RulesPane.ActualHeight >= 460;
            Figures.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            var p = _shown;
            bool known = Current && p.Problem == null && p.Pending == 0;
            if (!known && (_newNames.Value.Length == 0 || Current && p.Problem != null))
                foreach (var (figure, _) in Listed)
                {
                    figure.ShowNone();
                    figure.Lead(null, false);
                }
            if (!known) return;
            int same = Counted(Only.Same), look = Counted(Only.Attention);
            _sameNames.Visibility = RulesPane.ActualWidth >= 3 * FigureBand.Least ? Visibility.Visible : Visibility.Collapsed;   // (with room for two, it is these)
            _newNames.Show(p.Ready.ToString("N0"), string.Format(Words.Get("of {0}"), ToolList.Items(MatchCount, p.DirectoriesShown, of: true)));
            _newNames.Picture.Meter((double)p.Ready / MatchCount, Theme.Live("NewNames"));
            _sameNames.Show(same.ToString("N0"), same == 0 ? Words.Get("every name changes") : p.Protected == same ? Words.Get("they are protected") : Words.Get("no rule changes them"));
            // (the reason most of them have)
            _attention.Show(look.ToString("N0"), look > 0 ? p.Taken >= Math.Max(p.Invalid, p.Gone) ? Words.Get("the new name is taken")
                : p.Invalid >= p.Gone ? Words.Get("Windows does not allow the name") : Words.Get("they no longer exist") : p.Numbered > 0 ? Words.Get("taken names get a number") : Words.Get("no name is taken twice"), look > 0 ? "Warning" : "Text");
            foreach (var (figure, only) in Listed) figure.Lead(Words.Get(_only == only ? "Show all" : "List only these"), _only == only || Counted(only) > 0, _only == only);
        }

        // ------------------------------------------------------------------ the strip under the page

        Action _offer;

        void Offer_Click(object sender, RoutedEventArgs e) => _offer?.Invoke();

        void ShowStrip()
        {
            var p = Current ? _shown : null;
            bool pending = p != null && (p.Pending > 0 || _previewAgain && p.CanApply) && p.Problem == null && _done == null, reads = _reading != null, working = Working, busy = working || _changing > 0 || _planning || _filtering || _unfinished, done = _done != null && !working;
            StopBtn.Visibility = working || _readingAll ? Visibility.Visible : Visibility.Collapsed;
            StopBtn.Content = working ? Words.Get("Stop") : Words.Get("Stop preview");
            StopBtn.ToolTip = working ? Words.Get("Stop after the current item.") : Words.Get("Keep the details already read. No files will be renamed.");
            PauseBtn.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
            Progress.Visibility = working || reads ? Visibility.Visible : Visibility.Collapsed;
            BackBtn.Visibility = StartOver.Visibility = done ? Visibility.Visible : Visibility.Collapsed;
            UndoBtn.Visibility = done && _logs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            UndoBtn.IsEnabled = _changing == 0;
            AdminBtn.Visibility = done && _done.Rights ? Visibility.Visible : Visibility.Collapsed;
            PreviewBtn.Visibility = pending && !_readingAll && !working ? Visibility.Visible : Visibility.Collapsed;
            PreviewBtn.IsEnabled = !busy;
            RenameBtn.SetResourceReference(StyleProperty, PreviewBtn.Visibility == Visibility.Visible || UndoBtn.Visibility == Visibility.Visible ? typeof(Button) : "Primary");   // (one main button)
            RenameBtn.Visibility = working || done && _done.Left == 0 ? Visibility.Collapsed : Visibility.Visible;
            RenameBtn.Content = done ? SayRest() : p?.Ready > 0 && !pending && _done == null ? string.Format(Words.Get("Rename {0}"), Items(p.Ready, p.DirectoriesReady)) + "…" : Words.Get("Rename");
            V.Hold(RenameBtn, false, _build != null ? Words.Get("Wait until the items are added, or stop.") : done ? Words.Get("Review what is left once more and try it again.") : null);
            RenameBtn.IsEnabled = !busy && (done || p != null && _done == null && !pending && p.CanApply && _filterProblem == null);
            // How a taken name is settled is asked when one is taken - and stays on show once it is set to leave such files out.
            ClashPicker.Visibility = _done == null && !working && !reads && p != null && !pending && (_clash != ClashMode.AddNumber || p.Numbered + p.Taken > 0) ? Visibility.Visible : Visibility.Collapsed;
            if (!working) SayStrip(p, pending, reads);
        }

        // Of a run that did not come to all of them the others; else those that were refused.
        string SayRest()
        {
            string rest = Items(_done.Left, _done.LeftFolders);
            return !_done.Stopped && _done.Error == null ? string.Format(Words.Get("Retry {0}"), rest)
                : string.Format(Words.Get(_done.Left == 1 || _done.Count == 0 ? "Rename {0}" : "Rename the other {0}"), rest) + "…";
        }

        /// <summary>What the strip says at the left: the first sentence, and under it what follows.</summary>
        void Tell(string text, string sign = null, string ink = null, string tip = null)
        {
            var all = Regex.Match(text, @"^(.+?(?:。|[.۔।](?=\s)))\s*(.+)$");
            Detail.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
            Detail.Show(sign == null ? null : ItemSymbol.Sign(sign, ink), all.Success ? all.Groups[1].Value : text, all.Success ? all.Groups[2].Value : null);
            Detail.ToolTip = tip ?? text;
        }

        void SayStrip(RenamePlan p, bool pending, bool reads)
        {
            string text = "", ink = "Text2", tip = null, offer = null;
            Action act = null;
            int picked = List.PickedCount;
            if (_build != null) text = _build.Stop.IsCancellationRequested ? "" : Words.Get("What you add now joins this list. Set the rules meanwhile.");
            else if (reads)
            {
                (text, tip, ink) = (_reading, _readTip, "Text");
                Progress.IsIndeterminate = _readShare < 0;
                Progress.Value = Math.Max(0, _readShare);
            }
            else if (_planFailed != null) (text, ink) = (_planFailed, "DangerText");
            else if (_done != null) text = _logs.Count > 0 ? Words.Get("Undo here, or later in the action log") : "";
            else if (p?.Problem != null) (text, ink) = (Words.Get("Check the rules before applying the changes."), "DangerText");
            else if (picked > 1)
            {
                text = string.Format(Words.Get("{0} selected"), picked.ToString("N0")) + ". " + Words.Get("Rename always works on the whole list.");
                offer = string.Format(Words.Get("Keep only these {0} in the list"), picked.ToString("N0"));
                act = () => RemovePicked(others: true);
                Offer.ToolTip = Words.Get("Takes the others off the list. Nothing on the disk changes.");
            }
            else if (_addingStopped) text = Words.Get("Stopped. No items were added.");
            else if (pending)
            {
                text = Words.Get("Preview all names before you rename.");
                if (p.Pending > 0)
                {
                    text = ExplainReads(p.Rules, whole: false) + " " + text;
                    tip = ExplainReads(p.Rules);
                }
            }
            else if (p != null && p.Numbers && p.Ready > 0) text = Words.Get("The numbers follow the order of the list. Click a column name to sort it.");
            else if (p != null && p.Protected > 0) text = p.Protected == 1 ? Words.Get("1 protected item keeps its name") : string.Format(Words.Get("{0} protected items keep their names"), p.Protected.ToString("N0"));
            else if (_list.Count > 0) text = Words.Get("Del removes rows from this list only. Ctrl+V adds copied files and folders.");
            if (act == null && _logs.Count > 0 && _done == null && !reads)
            {
                (offer, act) = (Words.Get("Undo the last rename"), () => Undo_Click(null, null));
                Offer.ToolTip = Words.Get("Restore the original names. You can also undo later in the action log.");
            }
            bool whole = _done is { Left: 0, Failed: 0, Error: null };   // (a run that did not do all it was given gets no tick)
            Tell(text, reads ? null : ink == "DangerText" ? "IcAlert" : whole ? "IcCheck" : _done != null ? "IcInfo" : picked > 1 ? "IcFiles" : p?.Protected > 0 && !p.Numbers ? "IcShield" : "IcInfo",
                ink == "DangerText" ? ink : whole ? "Success" : _done != null ? "Text2" : picked > 1 ? "Text" : "Text2", tip);
            Offer.Content = offer;
            Offer.Visibility = act == null ? Visibility.Collapsed : Visibility.Visible;
            _offer = act;
        }
    }
}
