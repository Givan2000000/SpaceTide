using System;
using System.Windows;
using System.Windows.Input;
using PartKind = Spacetide.Core.Organize.Organizer.CompiledTemplate.PartKind;
using Spacetide.Core.Rename;

namespace Spacetide.UI.Views
{
    // The guide to rules and variables, beside the rules (MainWindow.Guide.cs).
    public partial class RenameView
    {
        void RuleGuide_Click(object sender, RoutedEventArgs e) => ToggleGuide();

        // (Esc closes the guide from its button too, as in Explore's search)
        void RuleGuide_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape || RuleGuide.IsChecked != true) return;
            ToggleGuide();
            e.Handled = true;
        }

        internal void ToggleGuide() => _main.ToggleGuide(MakeGuide);

        /// <summary>A guide was opened or closed.</summary>
        internal void GuideChanged() => RuleGuide.IsChecked = _main.Guides(MakeGuide);

        GuidePane MakeGuide()
        {
            var guide = new GuidePane(Words.Get("Rename guide"));
            const string example = "Trip {date modified} {number:3}";
            guide.Section("Overview");
            guide.Line("Start with Presets for a common task, or choose Add a rule. A rule makes one change to every matching name. Select a file to follow it through the rules from top to bottom.");
            guide.Line("For example, replace IMG with Trip, then add a number: IMG.jpg → Trip.jpg → Trip 01.jpg. Clear the check box of a rule to compare, or use the arrows to change the order.");
            guide.Row(example, "New name", "Trip 2024-07-15 001.jpg", "Use", () => InsertVariable(example, whole: true), below: true);
            guide.Line("If a rule uses the artist or the date taken, choose Preview all names first. Then you can rename. Files without that detail keep their names.");

            guide.Section("Rename rules");
            foreach (var (kind, name, tip, icon) in Kinds) guide.Row(name, tip, null, "Add", () => AddRuleOf(kind), copy: false, icon: icon);

            guide.Section("Variables");
            guide.Line("Choose Build whole name, then Insert variable or type { to see suggestions. Use the arrow keys and Tab or Enter to insert one. Escape closes the list. Type spaces or words between variables. The extension stays.");
            void Variables(string description, params PartKind[] kinds)
            {
                foreach (var kind in kinds)
                {
                    var (key, label, sample) = Variable(kind);
                    string token = "{" + key + "}";
                    guide.Row(token, description ?? label, description == null ? sample : null, "Insert", () => InsertVariable(token), below: description != null);
                }
            }
            foreach (PartKind kind in Enum.GetValues(typeof(PartKind)))
                if (!(kind is PartKind.Literal or PartKind.Date or PartKind.Created or PartKind.Taken or PartKind.TakenOrModified)) Variables(null, kind);

            guide.Section("File dates");
            Variables("Windows last change time. Shown in the Last change column.", PartKind.Date);
            Variables("When Windows created this copy. Copying can change the date.", PartKind.Created);
            Variables("When the photo or video was taken, as the camera noted it.", PartKind.Taken);
            Variables("Use the recorded date when available. Otherwise use Windows date modified. Check the source below the editor.", PartKind.TakenOrModified);
            guide.Line("Reading the date taken is a little slower, because it is stored inside each photo or video.");
            guide.Line("Rules that read details such as the artist show a few examples first. Select a file to see its own.");
            guide.Line("The next preview is faster, because SpaceTide remembers which photos have no details. It keeps no names or pictures.");
            return guide;
        }

        /// <summary>Into the rule for the whole name that is open, at the caret; else into the last one there is, or a new one that begins with it.</summary>
        void InsertVariable(string token, bool whole = false)
        {
            if (_running || _done != null) return;
            if (_template == null)
            {
                int at = Rules.FindLastIndex(r => r.Kind == RuleKind.Name);
                if (at < 0)
                {
                    Rules.Add(new Rule(RuleKind.Name) { Text = "" });
                    BuildRules(at = Rules.Count - 1);
                }
                else SelectRule(at);
                _template.CaretIndex = _template.Text.Length;
            }
            Panes.SideOpen = true;
            if (whole) _template.SelectAll();
            int start = _template.SelectionStart;
            _template.SelectedText = token;
            _template.Select(start + token.Length, 0);
            RulesChanged();
        }
    }
}
