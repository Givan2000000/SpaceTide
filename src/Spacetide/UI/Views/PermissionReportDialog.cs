using System;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    internal partial class PermissionReportDialog : UserControl
    {
        readonly Window _window;
        readonly FileTree _tree;
        readonly int[] _nodes;
        PermissionReport _report;
        PermissionReport.MatchesView _matches;
        CancellationTokenSource _read, _lookup, _filter, _export;
        readonly TypingPace _pace = new TypingPace(150);
        DateTime _readAt;
        bool _clearing;

        internal static void Show(Window owner, FileTree tree, int[] nodes)
        {
            var view = Create(owner, tree, nodes);
            view._window.Show();
            view.Read();
        }

        static PermissionReportDialog Create(Window owner, FileTree tree, int[] nodes)
        {
            var w = Dialogs.NewWindow(owner, Words.Get("Permission report"));
            double scale = MainWindow.UiScale;
            var screen = MainWindow.RoomOnScreen(owner);
            var view = new PermissionReportDialog(w, tree, nodes);
            w.SizeToContent = SizeToContent.Manual;
            w.ResizeMode = ResizeMode.CanResizeWithGrip;
            w.Width = Math.Min(1200 * scale, screen.Width);
            w.Height = Math.Min(660 * scale, screen.Height);
            w.MinWidth = Math.Min(705 * scale, w.Width);
            w.MinHeight = Math.Min(500 * scale, w.Height);
            Dialogs.Card(w, view, panes: true);
            w.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) w.Close();
                else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) view.OwnerSearch.Focus();
            };
            w.Closed += (s, e) => { view._read?.Cancel(); view._lookup?.Cancel(); view._filter?.Cancel(); view._export?.Cancel(); };
            return view;
        }

        PermissionReportDialog(Window window, FileTree tree, int[] nodes)
        {
            _window = window; _tree = tree; _nodes = nodes;
            InitializeComponent();
            new GridColumns(Results, "permissions").Add(NameColumn, "name", min: 120).Add(NoteColumn, "rules", min: 90).Fill(NameColumn, NoteColumn);
            PathCopy.Attach<Row>(Results, row => row.Path, ignored: () => Apply(false));
            HeaderHost.Content = Dialogs.Header(window.Title, window.Close);
            if (nodes.Length == 1) Location.ShowPath(tree.GetPath(nodes[0]));
            else Location.Show(null, string.Format(Words.Get("{0} selected items"), nodes.Length.ToString("N0")));
            bool folder = nodes.Length == 1 && tree.IsDir(nodes[0]) && !tree.Has(nodes[0], NodeFlags.Junction);
            (folder ? Children : Selected).IsChecked = true;
            ScopePicker.IsEnabled = folder;
            foreach (var choice in ScopePicker.Choices) choice.Checked += (s, e) => Read();
            Account.FilterChanged += (s, e) => Apply(true);
            OwnerSearch.FilterChanged += (s, e) => Apply(true);
            foreach (var box in new[] { OwnerSearch, Account })
            {
                box.Answers = NameSearch.RowFacts.Text;
                box.LeadsTo(Results, () => _filter != null);
            }
            foreach (var picker in new[] { Origin, Access, Rights, State })
                foreach (var choice in picker.Choices) choice.Checked += (s, e) => Apply(false);
        }

        static int Index(Picker p) => p.Choices.IndexOf(p.Choices.First(c => c.IsChecked == true));

        void ResetFilters()
        {
            _clearing = true;
            Account.Clear(); OwnerSearch.Clear();
            foreach (var picker in new[] { Origin, Access, Rights, State }) picker.Choices[0].IsChecked = true;
            _clearing = false;
            Apply(false);
        }

        static (string, Action, string) ActiveChoice(Picker picker)
        {
            int selected = Index(picker);
            return (selected == 0 ? null : picker.Choices[selected].Content as string,
                () => picker.Choices[0].IsChecked = true, null);
        }
        void Refresh_Click(object sender, RoutedEventArgs e) => Read();
        void Stop_Click(object sender, RoutedEventArgs e)
        {
            Status.Text = Words.Get("Stopping…");
            _read?.Cancel(); _export?.Cancel();
        }

        async void Read()
        {
            _read?.Cancel(); _lookup?.Cancel(); _filter?.Cancel();
            using var current = new CancellationTokenSource();
            _read = current;
            var scope = (PermissionReport.Scope)Index(ScopePicker);
            using var reading = Loading.Begin(this, Words.Get("Reading permissions"), report: false);
            var progress = new PermissionReport.Progress();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            timer.Tick += (s, e) =>
            {
                if (_read != current || current.IsCancellationRequested) { timer.Stop(); return; }
                int total = Volatile.Read(ref progress.Total), done = Volatile.Read(ref progress.Done);
                if (total > 0)
                {
                    string time = reading.Report(done / (double)total);
                    Status.Text = string.Format(Words.Get("Read {0} of {1}"), done.ToString("N0"), total.ToString("N0")) + (time.Length > 0 ? ", " + time : "");
                }
            };
            _matches = null; _report = null; Results.ItemsSource = null;
            DetailPane.Visibility = Visibility.Hidden;
            Status.Text = Words.Get("Reading permissions…"); Message.Show(false);
            Save.IsEnabled = Inspect.IsEnabled = false;
            Stop.Visibility = Visibility.Visible;
            timer.Start();
            try
            {
                bool names = Settings.Current.ResolvePermissionAccounts;
                var data = await Task.Run(() => PermissionReport.Read(_tree, _nodes, scope, false, progress, current.Token, Words.Get));
                if (current.IsCancellationRequested) return;
                _report = data;
                _readAt = DateTime.Now;
                Apply(false);
                if (names) Resolve(data);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!current.IsCancellationRequested) { Status.Text = ""; Message.Say(CopyStatus.Sentence(ex.GetBaseException().Message)); } }
            finally
            {
                timer.Stop();
                if (_read == current)
                {
                    if (current.IsCancellationRequested) Status.Text = Words.Get("Report stopped.");
                    _read = null;
                    Stop.Visibility = Visibility.Collapsed;
                }
            }
        }

        async void Resolve(PermissionReport data)
        {
            using var current = new CancellationTokenSource();
            using var lookup = Loading.Begin(this, Words.Get("Looking up account names"), report: false, delayBar: true);
            _lookup = current;
            LookupStatus.Visibility = Visibility.Visible;
            try
            {
                var named = await Task.Run(() => data.WithAccountNames(current.Token));
                if (!current.IsCancellationRequested && named != data)
                {
                    _report = named;
                    if (_export == null) Apply(false, preservePosition: true);
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (_lookup == current) { _lookup = null; LookupStatus.Visibility = Visibility.Collapsed; }
            }
        }

        async void Apply(bool typing, bool preservePosition = false)
        {
            if (_clearing) return;
            _filter?.Cancel();
            var report = _report;
            if (report == null) return;
            using var current = new CancellationTokenSource();
            _filter = current;
            int selectedNode = preservePosition && Results.SelectedItem is Row selectedRow ? selectedRow.Node : -1;
            _matches = null; Save.IsEnabled = Inspect.IsEnabled = false;
            var f = new PermissionReport.Filter
            {
                OwnerFilter = OwnerSearch.ReadQuery(), AccountFilter = Account.ReadQuery(),
                Owner = OwnerSearch.Text.Trim(), Account = Account.Text.Trim(), Origin = (PermissionReport.Source)Index(Origin),
                Access = Index(Access) switch { 1 => AceQualifier.AccessAllowed, 2 => AceQualifier.AccessDenied, _ => (AceQualifier?)null },
                Permission = (PermissionReport.Right)Index(Rights), ProtectedOnly = Index(State) == 1, ErrorsOnly = Index(State) == 2,
            };
            FilterMenu.Light(Choices.More, Index(Origin) + Index(Access) + Index(Rights) + Index(State) > 0);
            ActiveFilters.Show(ResetFilters, ActiveChoice(Origin), ActiveChoice(Access), ActiveChoice(Rights), ActiveChoice(State),
                (f.Owner.Length == 0 ? null : string.Format(Words.Get("Owner: {0}"), f.Owner), OwnerSearch.Clear, null),
                (f.Account.Length == 0 ? null : string.Format(Words.Get("Account: {0}"), f.Account), Account.Clear, null));
            bool Refused()
            {
                string problem = f.OwnerFilter.Problem ?? f.AccountFilter.Problem;
                if (problem == null) return false;
                Results.ItemsSource = null;
                Message.Show(true, problem);
                Count(0);
                Status.Text = "";
                return true;
            }
            try
            {
                if (Refused()) return;
                if (typing) await _pace.Pause(current.Token);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                using var filtering = Loading.Begin(this, Words.Get("Filtering permissions"), report: false, delayBar: true);
                var found = await Task.Run(() => report.Find(f, current.Token), current.Token);
                _pace.Took(clock.ElapsedMilliseconds, finished: !current.IsCancellationRequested);
                if (current.IsCancellationRequested) return;
                if (Refused()) return;   // (it took too long)
                _matches = found;
                ShowRows(selectedNode);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                if (current.IsCancellationRequested) return;
                Results.ItemsSource = null;
                Message.Say(CopyStatus.Sentence(ex.Message));
                Status.Text = "";
            }
            finally { if (_filter == current) _filter = null; }
        }

        sealed class Row : FixedRow
        {
            internal int Place;
            public int Node { get; set; }
            public ItemSymbol Icon { get; set; }
            public Thickness Indent { get; set; }
            public string Name { get; set; }
            public override string ToString() => Name;
            public string Path { get; set; }
            public string Owner { get; set; }
            public string Own { get; set; }
            public string Inherited { get; set; }
            public string State { get; set; }
            public bool Problem { get; set; }
            public string Note { get; set; }
            public string Description => Name + ", " + Note;
            internal PermissionReport.Profile Profile;
            public string Detail => Path + "\n" + State + (string.IsNullOrEmpty(Own) ? "" : "\n" + string.Format(Words.Get("Explicit: {0}"), Own))
                + (string.IsNullOrEmpty(Inherited) ? "" : "\n" + string.Format(Words.Get("Inherited: {0}"), Inherited));
        }
        /// <param name="selected">The item to stay on, where it is still listed; -1 for the first.</param>
        void ShowRows(int selected = -1)
        {
            var (report, matches) = (_report, _matches);
            int total = matches.Rows.Count;
            Row Make(int i)
            {
                var item = report.Items[matches.Rows[i]];
                var summary = matches.Summaries[item.Profile];
                string note = summary.ExplicitCount > 0 ? string.Format(Words.Get("{0} explicit"), summary.ExplicitCount.ToString("N0")) : "";
                if (summary.InheritedCount > 0) note += (note.Length > 0 ? ", " : "") + string.Format(Words.Get("{0} inherited"), summary.InheritedCount.ToString("N0"));
                if (summary.DeniedCount > 0) note += " " + (summary.DeniedCount == 1 ? Words.Get("(1 deny rule)")
                    : string.Format(Words.Get("({0} deny rules)"), summary.DeniedCount.ToString("N0")));
                if (note.Length == 0) note = summary.State;
                string name = _tree.GetName(item.Node), path = _tree.GetPath(item.Node);
                bool inside = _nodes.Length == 1 && item.Node != _nodes[0];   // said by its way from the folder asked about
                return new Row { Place = i, Node = item.Node, Icon = ItemSymbol.For(_tree, item.Node, name), Indent = V.Space(left: inside ? 16 : 0),
                    Name = inside ? path.Substring(_tree.GetPath(_nodes[0]).Length).TrimStart('\\') : ExploreView.ShortName(name),
                    Path = path, Owner = summary.Owner, Own = summary.Own,
                    Inherited = summary.Inherited, State = summary.State, Note = note, Profile = item.Profile,
                    Problem = item.Profile.Error != null || summary.DeniedCount > 0 };
            }
            Results.ItemsSource = new LazyRows<Row>(total, Make, row => row.Place);
            if (total > 0)
            {
                int at = selected < 0 ? 0 : Math.Max(0, matches.Rows.FindIndex(row => report.Items[row].Node == selected));
                Results.SelectedIndex = at;
                Results.ScrollIntoView(Results.SelectedItem);
            }
            Save.IsEnabled = total > 0 && _export == null;
            Count(total);
            Status.Text = ToolList.Count(report.Items.Length, "item", "items") + "    " + string.Format(Words.Get("Permissions read at {0}"), Format.Clock(_readAt));
            Message.Show(total == 0);
        }

        void Count(int shown) => ActiveFilters.Say(shown, _report.Items.Length,
            OwnerSearch.PatternNotice ?? Account.PatternNotice, "{0} of {1} items shown");

        void Selection_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (DetailPane == null) return;
            if (_matches == null || !(Results.SelectedItem is Row row))
            {
                DetailPane.Visibility = Visibility.Hidden;
                Preview.ItemsSource = null;
                return;
            }
            DetailPane.Visibility = Visibility.Visible;
            Inspect.IsEnabled = true;
            ItemPath.ShowPath(row.Path);
            var acl = row.Profile.Acl;
            DetailOwner.Text = string.Format(Words.Get("Owner: {0}"), string.IsNullOrEmpty(row.Owner) ? Words.Get("Unavailable") : row.Owner);
            DetailOwner.ToolTip = acl?.Owner?.Value;
            DetailState.Text = acl == null ? "" : acl.InheritanceEnabled ? Words.Get("Inheritance enabled") : Words.Get("Inheritance disabled");
            var rules = acl?.Entries.Where(rule => _report.Matches(rule, _matches.Filter)).ToArray() ?? Array.Empty<FilePermissions.Entry>();
            foreach (var rule in rules) if (rule.Identity != null) rule.SetAccount(_report.Name(rule.Identity));
            RulesTitle.Text = string.Format(Words.Get(_matches.Filter.HasRuleFilter ? "Matching rules ({0})" : "Access rules ({0})"), rules.Length.ToString("N0"));
            RuleMessage.Text = CopyStatus.Sentence(row.Profile.Error ?? acl?.EmptyMessage ?? "");
            RuleMessage.Visibility = RuleMessage.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Preview.ItemsSource = rules;
        }
        void Inspect_Click(object sender, RoutedEventArgs e)
        {
            if (_matches != null && Results.SelectedItem is Row r)
                PermissionsDialog.Show(_window, _tree, r.Node, r.Path);
        }

        async void Save_Click(object sender, RoutedEventArgs e)
        {
            var data = _report;
            var matches = _matches;
            if (data == null || matches == null || _export != null) return;
            var dialog = new SaveFileDialog { Title = Words.Get("Export matching permission entries"), FileName = "SpaceTide permissions",
                Filter = Words.Get("Excel workbook") + " (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv|HTML (*.html)|*.html|" + Words.Get("Text") + " (*.txt)|*.txt",
                AddExtension = true, OverwritePrompt = true };
            if (dialog.ShowDialog(_window) != true) return;
            string file = dialog.FileName;
            using var current = new CancellationTokenSource();
            _export = current;
            Refresh.IsEnabled = ScopePicker.IsEnabled = Filters.IsEnabled = Save.IsEnabled = false;
            Stop.Visibility = Visibility.Visible;
            Status.Text = Words.Get("Writing permission report…");
            try
            {
                using var exporting = Loading.Begin(this, Words.Get("Exporting permissions"), report: false);
                await Task.Run(() => PermissionExport.Write(file, data, matches, current.Token));
                Status.Text = string.Format(Words.Get("Saved {0}"), Path.GetFileName(file));
            }
            catch (OperationCanceledException) { Status.Text = Words.Get("Export stopped."); }
            catch (Exception ex) { if (_window.IsVisible) Dialogs.Failure(_window, Words.Get("Could not export permissions"), CopyStatus.Sentence(ex.Message)); }
            finally
            {
                _export = null;
                Stop.Visibility = Visibility.Collapsed;
                ScopePicker.IsEnabled = _nodes.Length == 1 && _tree.IsDir(_nodes[0]) && !_tree.Has(_nodes[0], NodeFlags.Junction);
                Save.IsEnabled = Filters.IsEnabled = Refresh.IsEnabled = true;
                if (_report != data && _window.IsVisible) Apply(false);
            }
        }
    }
}
