#if TESTS   // the developer copy only: screenshots use it
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Views
{
    public partial class RenameView : IRenderPrep
    {
        /// <summary>
        /// Screenshots: --view rename --action "folder|rule|rule" - the folder's files, and rules written as
        /// replace:find=with, add:text, add:text@end, remove:4, number, date, case:title, ext, tidy, name:{date} {n};
        /// then, in the order written: "type:IMG_" types into the first rule's first box, "sort:changed" sorts by that
        /// column, "clicks:NameColumn" clicks that column's header twice in a row (the second before the first sort is
        /// done), "off:2" takes the first two rows off the list, "run" presses Rename (or, on the result of a run, the button for what
        /// it left), "stop:9" does the same and stops after nine names, "undo" presses Undo,
        /// "leave:search" goes to another page; "pick:Number" picks that rule from "Add a rule", "preset:Use .jpg for JPEG files"
        /// picks a preset from its submenu, "open:1" opens the first rule, "drop:1" presses its "Remove rule", "clear-rules"
        /// clears the rules, "picks:3-5" picks those rows, "only:Attention" lists only those names, "uses:0" opens the choice
        /// of the first added folder, "choose:1=Self,Files" makes one, "folder:D:\Photos" adds another folder, "guide" shows the guide,
        /// "press:Presets" clicks that button and "menu:rule" (or row, list) opens that menu, "filter:lis" types into the filter, and
        /// "lock:5" keeps the fifth file open, so it cannot be renamed.
        /// What each did is written to <see cref="RenderReport"/>.
        /// </summary>
        public void PrepareForRender(string action) => RenderSteps = RunSteps(action);

        internal Task<bool> RenderSteps { get; private set; } = Task.FromResult(true);

        internal bool HasSize(string path, long size) =>
            Enumerable.Range(0, _list.Count).Any(i => _list.PathOf(i) == path && _list.Size[i] == size);

        internal bool PreviewingOnly(string name) => PreviewIdle && _check == null && !_checkComes && _done == null &&
            Current && _shown.Ready == 1 && _view?.Length == 1 && _list.Name[_view[0]] == name && _shown.NewName[_view[0]] != null;

        async Task<bool> RunSteps(string action)
        {
            if (string.IsNullOrEmpty(action)) return true;
            if (action == "scale-check")
            {
                await CheckLargePreview();
                return true;
            }
            if (action == "count-drives")
            {
                await FindFilesDialog.TimeCounting(RenderReport.Add);
                return true;
            }
            if (action.StartsWith("memory:", StringComparison.OrdinalIgnoreCase))
            {
                await CheckListMemory(action.Substring("memory:".Length));
                return true;
            }
            var parts = action.Split('|');
            Rules.Clear();
            var then = new List<string>();
            foreach (string part in parts.Skip(1))
            {
                int colon = part.IndexOf(':');
                string kind = (colon < 0 ? part : part.Substring(0, colon)).Trim().ToLowerInvariant(), arg = colon < 0 ? "" : part.Substring(colon + 1);
                bool end = arg.EndsWith("@end");
                if (end) arg = arg.Substring(0, arg.Length - 4);
                switch (kind)
                {
                    case "replace": Rules.Add(new Rule(RuleKind.Replace) { Text = arg.Split('=')[0], With = arg.Contains("=") ? arg.Substring(arg.IndexOf('=') + 1) : "" }); break;
                    case "add": Rules.Add(new Rule(RuleKind.Add) { Text = arg, AtEnd = end }); break;
                    case "remove": Rules.Add(new Rule(RuleKind.Remove) { Count = int.TryParse(arg, out int n) ? n : 1, AtEnd = end }); break;
                    case "number": Rules.Add(new Rule(RuleKind.Number)); break;
                    case "date": Rules.Add(new Rule(RuleKind.Date) { Of = arg == "taken" ? DateOf.Taken : arg == "made" ? DateOf.Made : DateOf.Changed }); break;
                    case "case": Rules.Add(new Rule(RuleKind.Case) { Case = Enum.TryParse(arg, true, out CaseMode c) ? c : CaseMode.Title }); break;
                    case "ext": Rules.Add(new Rule(RuleKind.Extension)); break;
                    case "tidy": Rules.Add(new Rule(RuleKind.Tidy)); break;
                    case "name": Rules.Add(new Rule(RuleKind.Name) { Text = arg }); break;
                    default: then.Add(part); break;
                }
            }
            BuildRules();
            if (parts[0].Length > 0) TakeFolder(parts[0]);
            RulesChanged();
            async Task Settled()
            {
                for (int i = 0; i < 300 && (!PreviewIdle || _running); i++) await Task.Delay(20);
            }
            var locked = new List<System.IO.FileStream>();   // held to the end
            bool passed = true;
            foreach (string step in then)
            {
                await Settled();
                string arg = step.Contains(":") ? step.Substring(step.IndexOf(':') + 1) : "";
                if (step == "rules-check")
                {
                    passed &= await CheckRuleEditor();
                    continue;
                }
                if (step.StartsWith("sort:")) SortBy(arg, false);
                else if (step == "fold") Panes.SideOpen = false;
                else if (step == "guide") _main.ToggleGuide(MakeGuide);
                else if (step.StartsWith("only:")) ShowOnly((Only)Enum.Parse(typeof(Only), arg, true));
                else if (step.StartsWith("picks:")) List.Pick(int.Parse(arg.Split('-')[0]) - 1, int.Parse(arg.Split('-')[1]) - 1);
                else if (step.StartsWith("folder:")) TakeFolder(arg);
                else if (step.StartsWith("choose:")) Use((FolderUse)Enum.Parse(typeof(FolderUse), arg.Substring(arg.IndexOf('=') + 1)), int.Parse(arg.Split('=')[0]));
                else if (step.StartsWith("uses:"))
                {
                    var choice = Descend(List).OfType<Button>().Where(b => b.IsVisible && b.DataContext is FolderHead).ElementAt(int.Parse(arg));
                    choice.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                }
                else if (step.StartsWith("press:") && (FindName(arg) ?? Descend(this).OfType<System.Windows.Controls.Primitives.ButtonBase>().First(b => b.IsVisible && Equals(b.Content, arg))) is System.Windows.Controls.Primitives.ButtonBase pressed)
                    pressed.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                else if (step.StartsWith("filter:")) NameFilter.Text = arg;
                else if (step.StartsWith("lock:")) locked.Add(System.IO.File.Open(_list.PathOf(int.Parse(arg) - 1), System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None));
                else if (step.StartsWith("menu:"))
                {
                    var menu = arg is "rule" or "list" ? new ContextMenu() : RowMenu();
                    if (arg == "rule") FillRuleMenu(new PageMenu(menu.Items), RuleList.SelectedIndex);
                    else if (arg == "list") FillListMenu(new PageMenu(menu.Items));
                    menu.IsOpen = true;
                }
                else if (step.StartsWith("rule-off:") && int.TryParse(arg, out int off) && off >= 1 && off <= Rules.Count)
                {
                    Rules[off - 1].On = false;   // as its switch turned off
                    ((RuleItem)RuleList.Items[off - 1]).Refresh();
                    RefreshRuleCount();
                    RulesChanged();
                }
                else if (step.StartsWith("clicks:") && FindName(arg) is GridViewColumn clicked && HeaderOf(List, clicked) is GridViewColumnHeader header)
                {
                    // a column's header clicked twice in a row, the second click before the first sort is done (a quick
                    // double click): the list must end the other way round, as the arrow says
                    for (int k = 0; k < 2; k++) header.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, header));
                }
                else if (step.StartsWith("off:"))
                {
                    List.Pick(0, Math.Min(int.Parse(arg), List.Items.Count) - 1);
                    RemovePicked();
                }
                else if (step.StartsWith("type:") && FirstBox(EditorFields) is TextBox box) box.Text = arg;   // as typed into the first rule
                else if (step.StartsWith("pick:"))
                {
                    // "Add a rule" pressed, and the rule of that name picked from the list it opens
                    AddStep.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    var item = AddStep.ContextMenu?.Items.OfType<MenuItem>().FirstOrDefault(m => (m.Header as string) == arg);
                    if (AddStep.ContextMenu != null) AddStep.ContextMenu.IsOpen = false;
                    item?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                }
                else if (step.StartsWith("preset:"))
                {
                    var menu = PresetMenu(Presets);
                    var groups = menu.Items.OfType<MenuItem>().ToArray();
                    var preset = groups.SelectMany(group => group.Items.OfType<MenuItem>()).Single(p => Equals(p.Header, arg));
                    RenderReport.Add($"Presets: {groups.Length} submenus, {groups.Sum(g => g.Items.Count)} recipes. Picked {arg}.");
                    preset.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                }
                else if (step.StartsWith("open:") && int.TryParse(arg, out int ruleRow)) SelectRule(ruleRow - 1);
                else if (step.StartsWith("drop:") && int.TryParse(arg, out int goes) && goes >= 1 && goes <= Rules.Count)
                {
                    // that rule's "Remove rule" clicked
                    SelectRule(goes - 1);
                    RemoveRule.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                else if (step == "clear-rules")
                    ClearRules.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                else if (step == "preview-all" && PreviewBtn.Visibility == Visibility.Visible && PreviewBtn.IsEnabled)
                    PreviewBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else if (step.StartsWith("select:") && int.TryParse(arg, out int selected)) List.SelectedIndex = selected - 1;
                else if (step == "run" || step == "cancel-run" || step.StartsWith("stop:"))
                {
                    Dialogs.PictureIn = null;   // (the question is answered, not pictured)
                    bool cancel = step == "cancel-run";
                    int stopAt = step.StartsWith("stop:") ? int.Parse(arg) : 0;
                    if (stopAt > 0) RenameRun.DoneForTests = done => { if (done == stopAt) _run.Cancel(); };
                    string accept = "Rename " + (_done == null ? Items(_shown?.Ready ?? 0, _shown?.DirectoriesReady ?? 0) : Items(_done.Left, _done.LeftFolders));
                    var answer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                    answer.Tick += (s, e) =>
                    {
                        var dialog = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.Title == accept + "?");
                        if (dialog == null) return;
                        var buttons = Descend(dialog).OfType<Button>().ToList();
                        // (Enter does what the button says: Undo takes a rename back)
                        bool ready = buttons.Any(b => b.IsDefault && Equals(b.Content, accept)) && buttons.Any(b => b.IsCancel && !b.IsDefault);
                        buttons.First(b => Equals(b.Content, !cancel && ready ? accept : "Cancel"))
                            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        answer.Stop();
                    };
                    answer.Start();
                    Rename_Click(null, null);
                    await Settled();
                    answer.Stop();
                    RenameRun.DoneForTests = null;
                }
                else if (step == "back-to-list") BackBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else if (step == "start-over") StartOver.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else if (step == "undo") Undo_Click(null, null);
                else if (step == "undo-elsewhere" && _logs.Count > 0)
                {
                    // the last run undone as Settings undoes it, without this page: the page is to follow it
                    string log = _logs[0];
                    await Task.Run(() => OrganizeRun.Undo(log, new OrganizeRun.Progress(), CancellationToken.None, out _));
                    for (int i = 0; i < 100 && _logs.Count > 0; i++) await Task.Delay(20);
                    await Settled();
                    RenderReport.Add($"undo-elsewhere: Undo offered {UndoBtn.IsVisible}, run shown {_done != null}");
                }
                else if (step.StartsWith("leave:"))
                {
                    // to another page (and "leave:rename" back here): the scan is brought up to date on the way, if files of it were renamed
                    _main.ShowView(arg);
                    await Task.Delay(200);
                    for (int i = 0; i < 600 && _main.IsBusy; i++) await Task.Delay(50);
                }
                await Task.Delay(40);
                await Settled();
                var p = _shown;
                var t = AppState.I.Tree;
                int last = _list.Count - 1;
                RenderReport.Add($"{step}: {_list.Count} listed, first \"{(last >= 0 ? _list.Name[0] : "")}\", last \"{(last >= 0 ? _list.Name[last] : "")}\"; {Summary.Text}" +
                                 (p != null ? $" [{p.State.Count(s => s == FileState.Renamed)} renamed, {p.State.Count(s => s == FileState.Failed)} failed]" : "") +
                                 (p?.Pending > 0 ? $" [{p.Pending} pending, {PreviewBtn.Content}]" : "") +
                                 (t != null && last >= 0 ? $" [the scan {(t.FindByPath(_list.PathOf(last)) >= 0 ? "has" : "DOES NOT have")} the last file under this name]" : "") +
                                 (step.StartsWith("clicks:") && FindName(arg) is GridViewColumn col ? $" [header \"{col.Header}\"]" : "") +
                                 (step.StartsWith("pick:") || step.StartsWith("preset:") || step.StartsWith("open:") || step.StartsWith("drop:") || step == "clear-rules"
                                     ? $" [rules: {string.Join(", ", Rules.Select(r => r.Kind))}; options of the open rule: {string.Join(", ", Descend(EditorFields).OfType<CheckBox>().Where(c => c.IsVisible && c.Content is string).Select(c => c.Content))}]" : ""));
            }
            return passed;
        }

        /// <summary>Everything drawn below an element, itself first.</summary>
        static IEnumerable<DependencyObject> Descend(DependencyObject parent)
        {
            yield return parent;
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
                foreach (var below in Descend(System.Windows.Media.VisualTreeHelper.GetChild(parent, i))) yield return below;
        }

        static GridViewColumnHeader HeaderOf(DependencyObject parent, GridViewColumn column)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is GridViewColumnHeader h && ReferenceEquals(h.Column, column)) return h;
                var found = HeaderOf(child, column);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>What the steps of the last <see cref="PrepareForRender"/> did, a line each.</summary>
        internal static readonly List<string> RenderReport = new List<string>();

        /// <summary>The figures over the rules, with three names that change and one that does not: a click lists the names one counts.</summary>
        internal void CheckFigures(Action<bool, string> check)
        {
            check(Figures.IsVisible && _newNames.Value == "3" && _sameNames.Value == "1" && _attention.Value == "0", $"Rename: the figures count 3 new names, 1 that stays and 0 to look at ({_newNames.Value}, {_sameNames.Value}, {_attention.Value})");
            int all = List.Items.Count;
            _newNames.ClickForTest();
            check(_only == Only.New && List.Items.Count == all - 1, "Rename: a click on New names lists just those");
            _sameNames.ClickForTest();
            check(_only == Only.Same && List.Items.Count == all - 3, "Rename: a click on another figure lists the names that one counts");
            _sameNames.ClickForTest();
            check(_only == Only.All && List.Items.Count == all, "Rename: a second click lists all of them again");
            _attention.ClickForTest();
            check(_only == Only.All, "Rename: a figure that counts nothing does nothing");
        }
    }
}
#endif
