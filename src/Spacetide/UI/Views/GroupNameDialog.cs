using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    /// <summary>Drives and folders that are scanned together: chosen, given a name, changed.</summary>
    static class GroupNameDialog
    {
        /// <summary>Asks for the name of a group; without one it goes by what is in it.</summary>
        internal static void Ask(Window owner, string target, bool created = false)
        {
            var settings = Settings.Current;
            string had = settings.GroupName(target) ?? "";
            NameBox box = null;
            void Look()
            {
                string name = box.Name.Text.Trim();
                bool taken = name.Length > 0 && settings.HasGroupName(name, target);
                box.Say(taken ? Words.Sentence(Words.Get("this name is taken")) : string.Join(", ", ScanSet.Parts(target)), taken);
                box.Rename.IsEnabled = !taken && name != had;
            }
            box = new NameBox(owner, Words.Get(created ? "New group" : "Rename"), Words.Get("Name"), Look, (s, e) =>
            {
                settings.NameGroup(target, box.Name.Text);
                settings.Save();
                box.Window.Close();
            }, Words.Get("Save"));
            box.Name.MaxLength = Settings.LongestName;
            box.Name.Text = had;
            Look();
            box.Window.Loaded += (s, e) => { box.Name.Focus(); box.Name.SelectAll(); };
            box.Show();
        }

        /// <summary>New drives and folders to scan together; it is on Overview and in the menu of locations from then on.  Null when none was made.</summary>
        internal static async Task<string> Create(Window owner)
        {
            string target = await ScanSetDialog.AskAsync(owner, null, LocationUse.Group);
            if (string.IsNullOrEmpty(target)) return null;
            target = ScanSet.Canonical(target);
            if (!ScanSet.IsSet(target)) return target;   // (a single one needs no name)
            Settings.Current.RememberSet(target);
            Ask(owner, target, created: true);
            return target;
        }

        /// <summary>Other drives and folders for a group.  Null when it stays as it is.</summary>
        internal static async Task<string> Change(Window owner, string target)
        {
            string changed = await ScanSetDialog.AskAsync(owner, target, LocationUse.Group);
            if (string.IsNullOrEmpty(changed)) return null;
            changed = ScanSet.Canonical(changed);
            if (string.Equals(changed, target, StringComparison.OrdinalIgnoreCase)) return null;
            var place = await Task.Run(() => SchedulePlace.Of(changed));
            Settings.Current.ReplaceGroup(target, changed, place);
            Settings.Current.Save();
            return changed;
        }
    }
}
