using System;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.Core.Rename;
using PartKind = Spacetide.Core.Organize.Organizer.CompiledTemplate.PartKind;

namespace Spacetide.UI.Views
{
    public partial class RenameView
    {
        static (string Token, string Label, string Example) Variable(PartKind kind) => kind switch
        {
            PartKind.Name => ("name", "Name without extension", "IMG_1234"),
            PartKind.Original => ("original name", "Name before any rules", "IMG_1234"),
            PartKind.Ext => ("extension", "Extension without dot", "JPG"),
            PartKind.Number => ("number", "Number in list order", "01"),
            PartKind.FolderNumber => ("folder number", "Number starting over in each folder", "01"),
            PartKind.Folder => ("folder", "Containing folder", "Holiday"),
            PartKind.Kind => ("file type", "File type group", "Images"),
            PartKind.Size => ("size bytes", "File size in bytes", "245760"),
            PartKind.Date => ("date modified", "Windows date modified", "2024-07-15"),
            PartKind.Created => ("date created", "Windows date created", "2024-07-16"),
            PartKind.Taken => ("date taken", "Photo EXIF or video creation date", "2024-07-12"),
            PartKind.TakenOrModified => ("date taken or modified", "Prefer date taken, else use modified", "2024-07-15"),
            PartKind.Camera => ("camera model", "Camera model", "Canon EOS 5D"),
            PartKind.Track => ("track number", "Track number", "03"),
            PartKind.Artist => ("artist", "Artist", "Ella Fitzgerald"),
            PartKind.Title => ("title", "Song or document title", "Blue Skies"),
            PartKind.Album => ("album", "Album", "Songbook"),
            _ => default
        };

        static string DescribeTemplate(RuleItem item)
        {
            var parts = item.Template.Parts;
            if (parts == null) return item.Rule.Text;
            var description = new StringBuilder();
            foreach (var part in parts)
                if (part.Kind == PartKind.Literal) description.Append(part.Text);
                else description.Append('[').Append(Words.Get(Variable(part.Kind).Label)).Append(']');
            return description.ToString();
        }

        static string TakenSource(FileTags tags) => tags == null || tags.Taken == 0
            ? Words.Get("Photo EXIF date taken or digitized, or video creation date")
            : tags.TakenFrom switch
            {
                FileTags.DateSource.Digitized => Words.Get("EXIF date digitized (may be the scan date)"),
                FileTags.DateSource.Video => Words.Get("Video creation date"),
                _ => Words.Get("EXIF date taken (original)")
            };

        /// <param name="whole">With what can be used instead, which does not have to be read.</param>
        static string ExplainReads(RuleSet rules, bool whole = true)
        {
            var fields = rules.EmbeddedFields().Distinct().ToArray();
            if (fields.Length == 0) return "";
            var numbers = fields.Select(x => x.Rule).Distinct().ToArray();
            // the sentence for one rule, a few named or many counted
            string Who(string one, string few, string many, string names = null) => numbers.Length == 1 ? string.Format(Words.Get(one), numbers[0], names) :
                numbers.Length <= 4 ? string.Format(Words.Get(few), string.Join(", ", numbers), names) : string.Format(Words.Get(many), numbers.Length, names);
            var keys = fields.Select(x => x.Field).Distinct().ToArray();
            if (keys.All(k => k is PartKind.Taken or PartKind.TakenOrModified))
                return Who("Rule {0} needs the date taken, which is stored inside each photo or video.", "Rules {0} need the date taken, which is stored inside each photo or video.",
                        "{0} rules need the date taken, which is stored inside each photo or video.") + (!whole ? "" : " " +
                    (keys.Contains(PartKind.TakenOrModified) ? Words.Get("“Date taken or modified” uses the Windows date when there is no date taken.")
                        : Words.Get("Windows date modified is available without opening files.")));
            if (keys.Length == 1 && keys[0] == PartKind.Camera)
                return Who("Rule {0} needs the camera model, which is stored inside each photo.", "Rules {0} need the camera model, which is stored inside each photo.",
                    "{0} rules need the camera model, which is stored inside each photo.");
            string names = string.Join(", ", keys.Select(k => Variable(k).Token));
            return Who("Rule {0} needs tags stored inside files ({1}).", "Rules {0} need tags stored inside files ({1}).",
                "{0} rules need tags stored inside files ({1}).", names) + (whole ? " " + Words.Get("Windows doesn’t include these in the folder listing.") : "");
        }

        RuleSet.Example _example;
        FileTags _exampleTags;

        void ShowVariables(RuleSet.Example example, FileTags tags)
        {
            _example = example;
            _exampleTags = tags;
            UpdateGuide();
        }

        void UpdateGuide()
        {
            bool date = _editing?.Kind == RuleKind.Date;
            VariableGuide.Visibility = date || _editing?.Kind == RuleKind.Name ? Visibility.Visible : Visibility.Collapsed;
            if (VariableGuide.Visibility != Visibility.Visible) return;
            var runs = VariableGuide.Inlines;
            runs.Clear();
            void Say(string text, string colour = null)
            {
                foreach (var run in Reading.Runs(text))
                {
                    if (colour != null) run.Foreground = V.Res(colour);
                    runs.Add(run);
                }
            }
            if (date)
            {
                Say(_editing.Of == DateOf.Taken ? TakenSource(_exampleTags) + ". " + Words.Get("Items without this date keep their names.") :
                    _editing.Of == DateOf.Made ? Words.Get("When the file came onto this drive. A copy gets a new date.") :
                    Words.Get("Windows date modified, shown in the Last change column."));
            }
            else
            {
                var parts = ((RuleItem)RuleList.SelectedItem).Template.Parts;
                string[] values = null;
                _example?.Values.TryGetValue(RuleList.SelectedIndex, out values);
                bool embedded = false;
                if (parts != null)
                    for (int i = 0; i < parts.Count; i++)
                    {
                        var kind = parts[i].Kind;
                        if (kind == PartKind.Literal) continue;
                        string label = Words.Get(Variable(kind).Label);
                        if (kind == PartKind.Taken) label = TakenSource(_exampleTags);
                        if (kind == PartKind.TakenOrModified && values?.Length == parts.Count && values[i] != null)
                            label = _exampleTags?.Taken > 0 ? TakenSource(_exampleTags) : Words.Get("Windows date modified (no date taken)");
                        embedded |= kind >= PartKind.Taken && kind != PartKind.TakenOrModified;
                        if (runs.Count > 0) runs.Add(new LineBreak());
                        Say("{" + parts[i].Token + "}", "Text");
                        Say("  " + label);
                        if (values?.Length != parts.Count || values[i] == null) continue;
                        Say(Reading.To);
                        Say(values[i], "Text");
                    }
                if (parts == null) Say(Words.Get("Choose a suggestion or type } to finish a variable."));
                else if (embedded)
                {
                    runs.Add(new LineBreak());
                    Say(Words.Get("Missing required details leave the name unchanged."));
                }
                else if (runs.Count == 0) Say(Words.Get("For example, Trip {number} gives Trip 01, Trip 02…"));
            }
        }

        static readonly (string Format, string Example)[] DateFormats = {
            ("yyyy-MM-dd HH.mm.ss", "2024-07-12 14.32.07"), ("yyyyMMdd", "20240712"),
            ("yyyy-MM", "2024-07"), ("yyyy", "2024"), ("HH.mm.ss", "14.32.07")
        };

        static Button VariablePicker(TextBox template)
        {
            var button = new Button
            {
                Style = V.StyleOf("HeadMenu"), Content = Words.Get("Insert variable"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-9, 0, 0, 0),
                ToolTip = Words.Get("Pick a value for each item. Insert at the cursor or replace the selected text.")
            };
            button.Click += (s, e) => ButtonMenu.Toggle(button, () =>
            {
                int start = template.SelectionStart, length = template.SelectionLength;
                var menu = new ContextMenu();
                void Heading(string text) => menu.Items.Add(new MenuItem { Header = text, Style = (Style)button.FindResource("MenuHeading") });
                void Add(ItemsControl parent, PartKind kind, string format = null, string example = null)
                {
                    var (key, english, sample) = Variable(kind);
                    string label = Words.Get(english);
                    string token = "{" + key + (format == null ? "" : ":" + format) + "}";
                    var item = new MenuItem { Header = label, InputGestureText = token + "  →  " + (example ?? sample) };
                    AutomationProperties.SetName(item, label + ", " + item.InputGestureText);
                    item.Click += (sender, args) =>
                    {
                        template.Select(start, length);
                        template.SelectedText = token;
                        template.Select(start + token.Length, 0);
                        template.Dispatcher.BeginInvoke(new Action(() => template.Focus()), DispatcherPriority.Input);
                    };
                    parent.Items.Add(item);
                }
                Heading(Words.Get("Insert at the cursor or replace selected text"));
                Add(menu, PartKind.Name);
                Add(menu, PartKind.Original);
                Add(menu, PartKind.Number);
                Add(menu, PartKind.FolderNumber);
                Add(menu, PartKind.Folder);
                Add(menu, PartKind.Kind);
                Add(menu, PartKind.Ext);
                Add(menu, PartKind.Size);
                Heading(Words.Get("Windows dates from the file or folder"));
                Add(menu, PartKind.Date);
                Add(menu, PartKind.Created);
                Heading(Words.Get("Reads inside files once. Items missing a value keep their names."));
                Add(menu, PartKind.Taken);
                Add(menu, PartKind.TakenOrModified);
                Add(menu, PartKind.Camera);
                var music = new MenuItem { Header = Words.Get("Music and document tags") };
                foreach (var kind in new[] { PartKind.Track, PartKind.Artist, PartKind.Title, PartKind.Album }) Add(music, kind);
                menu.Items.Add(music);
                menu.Items.Add(new Separator());
                var formats = new MenuItem { Header = Words.Get("Date, time and number formats") };
                foreach (var kind in new[] { PartKind.Date, PartKind.Created, PartKind.Taken, PartKind.TakenOrModified })
                    foreach (var (format, example) in DateFormats) Add(formats, kind, format, example);
                Add(formats, PartKind.Number, "3", "001");
                Add(formats, PartKind.FolderNumber, "3", "001");
                Add(formats, PartKind.Track, "3", "003");
                menu.Items.Add(formats);
                return menu;
            });
            return button;
        }
    }
}
