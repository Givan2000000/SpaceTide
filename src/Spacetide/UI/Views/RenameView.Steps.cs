using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Organize;
using Spacetide.Core.Rename;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public partial class RenameView
    {
        // Rows describe the whole sequence even when only one rule's fields are open.
        sealed class RuleItem : INotifyPropertyChanged
        {
            public int Number { get; }
            public Rule Rule { get; private set; }
            public bool Enabled => Rule.On;
            public bool Open { get; private set; }
            public string Spoken => string.Format(Words.Get("Rule {0}: {1}"), Number, Kind) + ". " + Description;
            public string Kind => Words.Get(Array.Find(Kinds, k => k.Kind == Rule.Kind).Name);
            public Geometry Icon => IconThemes.Live(Array.Find(Kinds, k => k.Kind == Rule.Kind).Icon);
            public string SwitchName => string.Format(Words.Get("Enable {0} rule {1}"), Kind, Number);
            public string Description => Describe(Rule);
            string _templateText;
            Organizer.CompiledTemplate _template;
            public Organizer.CompiledTemplate Template
            {
                get
                {
                    string text = Rule.Text ?? "";
                    if (_templateText != text)
                    {
                        _templateText = text;
                        _template = Organizer.CompiledTemplate.Compile(text, true);
                    }
                    return _template;
                }
            }
            public bool Problem { get; private set; }
            public string Explanation => _after == null ? _tip : $"{_before}\n→ {_after}";
            string _before, _after, _status, _tip;

            public RuleItem(int number, Rule rule)
            {
                Number = number;
                Rule = rule;
            }

            public event PropertyChangedEventHandler PropertyChanged;
            public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
            public void RefreshDescription() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Description)));

            public void SetOpen(bool open)
            {
                Open = open;
                Refresh();
            }

            public void SetRule(Rule rule)
            {
                if (Rule == rule) return;
                Rule = rule;
                Refresh();
            }

            public void Show(string before, string after, string status, string tip, bool problem)
            {
                if (before == _before && after == _after && _status == status && tip == _tip && Problem == problem) return;
                _before = before;
                _after = after;
                _status = status;
                _tip = tip;
                Problem = problem;
                Refresh();
            }

            // WPF requests the diff only for visible steps, as in the file preview.
            public NameLine Result
            {
                get
                {
                    if (_after == null)
                        return new NameLine { Parts = Array.Empty<NamePart>(), Note = _status, NoteInk = Problem ? "DangerText" : "Muted" };
                    // (what a pattern found in the colors of its groups, as in the list)
                    if (Rule.Kind != RuleKind.Replace || !RuleSet.Compile(new[] { Rule }).Explain(_before, _after, out _, out var added))
                        NameDiff.Compare(_before, _after, out _, out added);
                    return new NameLine { Parts = added, KeepInView = true, Ink = "Text" };
                }
            }

            string Describe(Rule r)
            {
                string Quote(string text) => text == " " ? Words.Get("a space") : $"“{text}”";
                string Separator() => r.With == " " ? "" : string.IsNullOrEmpty(r.With) ? Words.Get(", no separator") : string.Format(Words.Get(", separated by {0}"), Quote(r.With));
                switch (r.Kind)
                {
                    case RuleKind.Replace:
                        if (string.IsNullOrEmpty(r.Text)) return Words.Get("Enter text to find");
                        string find = r.Pattern || Slashed(r.Text) ? string.Format(Words.Get("Pattern {0}"), Quote(r.Text)) : Quote(r.Text);
                        return (string.IsNullOrEmpty(r.With) ? string.Format(Words.Get("Remove {0}"), find) : find + " → " + Quote(r.With)) +
                            (r.MatchCase ? Words.Get(", match case") : "") + (r.WholeName ? Words.Get(", include extension") : "") + (r.KeepSpaces ? Words.Get(", keep spaces") : "");
                    case RuleKind.Add:
                        return string.IsNullOrEmpty(r.Text) ? Words.Get("Enter text to add")
                            : string.Format(r.AtEnd ? Words.Get("{0} after the name") : Words.Get("{0} before the name"), Quote(r.Text));
                    case RuleKind.Remove:
                        return r.Count == 1 ? (r.AtEnd ? Words.Get("Last 1 character") : Words.Get("First 1 character"))
                            : string.Format(r.AtEnd ? Words.Get("Last {0} characters") : Words.Get("First {0} characters"), r.Count);
                    case RuleKind.Number:
                        return string.Format(r.AtEnd ? Words.Get("Start at {0} after the name") : Words.Get("Start at {0} before the name"), r.Start) +
                            (r.Digits > 0 ? r.Digits == 1 ? Words.Get(", 1 digit") : string.Format(Words.Get(", {0} digits"), r.Digits) : "") +
                            (r.PerFolder ? Words.Get(", restart per folder") : "") + Separator();
                    case RuleKind.Date:
                        string date = r.Of == DateOf.Taken ? (r.AtEnd ? Words.Get("Date taken after the name ({0})") : Words.Get("Date taken before the name ({0})"))
                            : r.Of == DateOf.Made ? (r.AtEnd ? Words.Get("Created after the name ({0})") : Words.Get("Created before the name ({0})"))
                            : r.AtEnd ? Words.Get("Last changed after the name ({0})") : Words.Get("Last changed before the name ({0})");
                        return string.Format(date, string.IsNullOrWhiteSpace(r.Text) ? "yyyy-MM-dd" : r.Text) + Separator();
                    case RuleKind.Extension when r.Case == CaseMode.Keep:
                        string from = string.IsNullOrWhiteSpace(r.FromExtensions) ? Words.Get("Any extension") : r.FromExtensions;
                        string to = r.Text.Trim().TrimStart('.');
                        return to.Length == 0 ? Words.Get("Enter a new extension") : $"{from} → .{to}";
                    case RuleKind.Extension: return r.Case == CaseMode.Upper ? Words.Get("Uppercase") : Words.Get("Lowercase");
                    case RuleKind.Case:
                        return r.Case == CaseMode.Upper ? Words.Get("UPPER CASE") : r.Case == CaseMode.Title ? Words.Get("Title Case") :
                            r.Case == CaseMode.Sentence ? Words.Get("Sentence case") : Words.Get("lower case");
                    case RuleKind.Tidy:
                        return Words.Get("Clean up spaces, dots, underscores and copy markers");
                    default:
                        return string.IsNullOrWhiteSpace(r.Text) ? Words.Get("Enter a name or insert a variable") : DescribeTemplate(this);
                }
            }
        }

        int _exampleVersion, _problemRule = -1;

        void ResetExample()
        {
            foreach (RuleItem item in RuleList.Items)
                item.Show(null, null, item.Enabled ? "…" : Words.Get("Off"), null, false);
            ShowVariables(null, null);
        }

        static string RuleError(string reason) => reason switch
        {
            "it does not say its track" => Words.Get("Missing track number"),
            "it does not say its file size" => Words.Get("File size unavailable"),
            "it does not say its title" => Words.Get("Missing title"),
            "it does not say its album" => Words.Get("Missing album"),
            "it does not say its artist" => Words.Get("Missing artist"),
            "it does not say when it was taken" => Words.Get("Missing date taken"),
            "it does not say the camera it was taken with" => Words.Get("Missing camera model"),
            _ => Reason(reason)
        };

        /// <summary>Why an item is not renamed or moved, as Core gives it in English (it compares these), in the reader's language.</summary>
        internal static string Reason(string note) => CopyStatus.Reason(note);

        void ShowRuleProblem(int index, string error, bool specific)
        {
            _problemRule = index;
            ShowFixRule();
            FixRule.Content = string.Format(Words.Get("Fix rule {0}"), index + 1);
            ShowProblem();
            if (index < 0) return;
            string action = specific ? Words.Get("Later rules are skipped for this item. Edit or turn off this rule.")
                                     : Words.Get("Preview paused. Edit or turn off this rule to continue.");
            RuleProblem.Text = specific ? RuleError(error).TrimEnd('.') + ". " + action : action + " " + error;
            ShowProblem();
        }

        void ShowFixRule() => FixRule.Visibility = _problemRule >= 0 && _done == null ? Visibility.Visible : Visibility.Collapsed;

        // under the settings of the rule it is about, where its result would stand
        void ShowProblem()
        {
            bool here = _problemRule >= 0 && _problemRule == RuleList.SelectedIndex;
            RuleProblem.Visibility = here ? Visibility.Visible : Visibility.Collapsed;
            Gives.Visibility = here ? Visibility.Collapsed : Visibility.Visible;
        }

        void Example_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_running || _planning || _filtering || _shown == null) return;
            if (_done == null && List.SelectedItem is Row { IsName: true } row && _shown.State[row.Index] == FileState.Pending) Replan();
            else ShowExample();
        }

        // A mixed folder often starts with an unrelated file. Prefer a change among the first names until
        // the user picks an item, without altering file selection or constructing any preview rows.
        int ExampleIndex(RenamePlan plan)
        {
            if (List.SelectedItem is Row { IsName: true } row) return row.Index;
            int end = Math.Min(MatchCount, 2000);
            for (int position = 0; position < end; position++)
            {
                int i = _included?[position] ?? position;
                if (RenamePlan.WillRename(plan.State[i]) || plan.State[i] == FileState.Renamed) return i;
            }
            return _included?[0] ?? 0;
        }

        async void ShowExample()
        {
            int version = ++_exampleVersion;
            var plan = _shown;
            int problem = plan?.ProblemRule ?? -1;
            int count = Rules.Count;
            bool sample = _list.Count == 0;
            int index = -1;
            string name = null, reason = null;
            FileTags tags = null;
            RuleSet.Example example = null;
            if (count == 0) reason = "";
            else if (plan?.Problem != null) reason = plan.Problem;
            else if (sample) name = "IMG_20240715_143207.JPG";
            else if (MatchCount == 0) reason = "-";   // (the list says that nothing matches)
            else if (plan == null) reason = Words.Get("Preparing preview…");
            else
            {
                index = ExampleIndex(plan);
                name = plan.List.Name[index];
                tags = plan.List.Tags[index];
                if (plan.State[index] == FileState.Protected) reason = Words.Get("Protected item");
                else if (plan.State[index] == FileState.Gone) reason = Words.Get("Item no longer available");
            }

            if (reason == null && plan != null)
            {
                example = new RuleSet.Example(count);
                if (sample)
                {
                    long time = new DateTime(2024, 7, 15, 14, 32, 7).ToFileTime();
                    tags = new FileTags { Taken = time, Camera = "Camera" };
                    plan.Rules.Apply(name, time, time, tags, "Photos",
                        0, 1, 0, 1, out example.Error, false, example, 245760);
                }
                else if (plan.Numbers && MatchCount > 4000)
                {
                    var included = _included;
                    await Task.Run(() => plan.ShowSteps(index, included, example));
                    if (version != _exampleVersion) return;
                }
                else plan.ShowSteps(index, _included, example);
            }
            DisplayExample(name, tags, example, reason, problem, sample);
        }

        void DisplayExample(string name, FileTags tags, RuleSet.Example example, string reason, int problem, bool sample)
        {
            int failed = example?.FailedAt ?? -1;
            ShowRuleProblem(problem >= 0 ? problem : failed, problem >= 0 ? reason : example?.Error, failed >= 0);
            ShowVariables(example, tags);
            ExampleLabel.Text = reason != null && reason != "-" ? "" : sample ? Words.Get("Sample") : Words.Get("Example");
            ExampleName.Text = problem >= 0 ? Words.Get("Preview paused") : reason ?? name;
            ExampleName.ToolTip = reason ?? name + "\n" + Words.Get("Each step uses the previous result. Select an item in the list to follow its name before conflicts are resolved.");
            string before = name;
            for (int i = 0; i < Rules.Count; i++)
            {
                var item = (RuleItem)RuleList.Items[i];
                string after = example?.After[i];
                string status = !item.Enabled ? Words.Get("Off") : i == problem ? Words.Get("Check this rule") :
                    i > _problemRule && _problemRule >= 0 ? string.Format(Words.Get("Waits for rule {0}"), _problemRule + 1) :
                    reason != null ? Format.Unknown : failed == i ? RuleError(example.Error) :
                    after == null ? Words.Get("Not set") : after == before ? Words.Get("No change") : after.Length == 0 ? Words.Get("Empty name") : null;
                // a rule that does not match this item, as it does not say what the rule asks: no change, as any rule that
                // finds nothing to change, and the tip says why
                string why = example?.Why[i];
                string tip = i == problem ? reason : why != null && after == before ? string.Format(Words.Get("No change: {0}"), Reason(why))
                    : status == Words.Get("No change") ? before : status;
                item.Show(before, status == null ? after : null, status, tip, i == problem || example?.FailedAt == i);
                if (after != null) before = after;
            }
        }
    }
}
