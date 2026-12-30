using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>The Kind filter that Largest files, Recover and Duplicates share: "All", then a check box for each kind of file.
    /// The kinds checked are kept as bits, one for each <see cref="FileCategory"/>.</summary>
    static class KindFilter
    {
        internal static int Bit(FileCategory kind) => 1 << (int)kind;

        /// <summary>Adds a check box for each kind under the picker's "All".</summary>
        internal static void Fill(Picker picker, RoutedEventHandler changed)
        {
            foreach (var kind in FileTypes.All)
            {
                var choice = new CheckBox { Content = Words.Get(FileTypes.ShortName(kind)), Tag = Bit(kind) };
                choice.Checked += changed;
                choice.Unchecked += changed;
                picker.Choices.Add(choice);
            }
        }

        internal static int Checked(Picker picker)
        {
            int kinds = 0;
            foreach (var choice in picker.Choices)
                if (choice is CheckBox && choice.IsChecked == true) kinds |= (int)choice.Tag;
            return kinds;
        }

        internal static void Set(Picker picker, RadioButton all, int kinds)
        {
            foreach (var choice in picker.Choices)
                if (choice is CheckBox) choice.IsChecked = ((int)choice.Tag & kinds) != 0;
            all.IsChecked = kinds == 0;
        }

        /// <summary>The kinds checked, by name, as the filter chip lists them.</summary>
        internal static string[] Names(int kinds) => kinds == 0 ? new string[0]
            : FileTypes.All.Where(kind => (kinds & Bit(kind)) != 0).Select(kind => Words.Get(FileTypes.ShortName(kind))).ToArray();

        /// <summary>What the filter chip says: the kind, or how many when there are several.</summary>
        internal static string Chip(string[] names) =>
            names.Length == 0 ? null : names.Length == 1 ? names[0] : string.Format(Words.Get("{0} kinds"), names.Length);
    }
}
