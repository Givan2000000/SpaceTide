using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // Panels kept under a name, with their folders and tabs: one click opens all of them again.  They are presets, as those of Rename are.
    internal partial class CommanderView
    {
        sealed class PanelSet
        {
            internal string Name, Layout, Tabs;
            internal int Active;
        }

        static List<PanelSet> Sets
        {
            get
            {
                var parts = Settings.Current.CommanderSets.Split('<');
                var sets = new List<PanelSet>();
                for (int i = 0; i + 3 < parts.Length; i += 4)
                    sets.Add(new PanelSet { Name = parts[i], Layout = parts[i + 1], Active = int.TryParse(parts[i + 2], out int active) && active > 0 ? active : 0, Tabs = parts[i + 3] });
                return sets;
            }
        }

        /// <summary>False when the settings could not be saved: then all is as it was.</summary>
        static bool Keep(IEnumerable<PanelSet> sets)
        {
            var s = Settings.Current;
            string before = s.CommanderSets;
            s.CommanderSets = string.Join("<", sets.Select(set => set.Name + "<" + set.Layout + "<" + set.Active + "<" + set.Tabs));
            if (s.TrySave()) return true;
            s.CommanderSets = before;
            return false;
        }

        void AddSets(PageMenu m)
        {
            var sets = Sets;
            m.Line();
            if (sets.Count > 0) m.Heading(Words.Get("My presets"));
            foreach (var set in sets) m.Add(set.Name.Replace("_", "__"), () => Open(set), tip: Folders(set.Tabs, "\n")).Icon = PanelRoom.Picture(set.Layout);
            m.Line();
            m.Add(Words.Get("Save preset…"), SaveSet, tip: Words.Get("Keeps these panels, with their folders and tabs, to open them again."));
            if (sets.Count == 0) return;
            var delete = m.Sub(Words.Get("Delete preset…"));
            foreach (var set in sets)
                delete.Add(set.Name.Replace("_", "__"), () =>
                {
                    if (Dialogs.Confirm(_main, Words.Get("Delete preset?"), set.Name, Words.Get("Delete preset"), danger: true) && !Keep(Sets.Where(one => one.Name != set.Name)))
                        Dialogs.Info(_main, Words.Get("Could not delete preset"), Words.Get(RenameView.SaveError));
                });
        }

        /// <summary>The folder on show in each panel.</summary>
        static string Folders(string tabs, string between) => string.Join(between, tabs.Split('|').Select(panel => panel.Split('>')).Select(tab =>
            FilePanel.NameOf(tab.Length > 1 && int.TryParse(tab[0].TrimEnd('+'), out int at) && at >= 0 && at + 1 < tab.Length && tab[at + 1].Split('*', '?')[0] is { Length: > 0 } path ? FilePanel.Written(path, back: true) : null)));

        void Open(PanelSet set)
        {
            var before = _shown;
            Restore(set.Layout, set.Tabs, set.Active);
            var use = _active;
            foreach (var panel in before) Gone(panel);
            _main.UpdateNavigation();
            // (all panels are new, and take the keyboard once they are drawn: until then the first one would get it)
            if (Keyboard.FocusedElement is not TextBox) Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { if (IsVisible && _shown.Contains(use)) use.ToList(); }));
        }

        void SaveSet()
        {
            NameBox box = null;
            string Named() => box.Name.Text.Replace("<", "").Trim();
            bool Is(PanelSet set) => string.Equals(set.Name, Named(), StringComparison.CurrentCultureIgnoreCase);
            void Look()
            {
                bool taken = Sets.Any(Is);
                box.Say(taken ? Words.Get("A preset with that name already exists.") : "");
                box.Rename.Content = Words.Get(taken ? "Replace preset" : "Save preset");
                box.Rename.IsEnabled = RenamePreset.ValidName(Named());
            }
            var (layout, tabs, active) = AsTheyAre;
            box = new NameBox(_main, Words.Get("Save preset"), Words.Get("Preset name"), Look, (s, e) =>
            {
                var sets = Sets;
                var set = new PanelSet { Name = Named(), Layout = layout, Tabs = tabs, Active = active };
                int at = sets.FindIndex(Is);
                if (at < 0) sets.Add(set);
                else sets[at] = set;
                if (!Keep(sets))
                {
                    Dialogs.Info(box.Window, Words.Get("Could not save preset"), Words.Get(RenameView.SaveError));
                    return;
                }
                box.Window.Close();
                _main.Toast(AppData.WritesHeld ? Words.Get("The preset is saved as soon as Recover has finished with the drive.") : Words.Get("Preset saved in My presets."), kind: NoteKind.Done);
            }, Words.Get("Save preset"));
            box.Name.MaxLength = RenamePreset.NameLimit;
            box.Window.Loaded += (s, e) =>
            {
                box.Name.Text = NameText.Shorter(Folders(tabs, ", "), RenamePreset.NameLimit);
                box.Name.Focus();
                box.Name.SelectAll();
            };
            box.Show();
        }
    }
}
