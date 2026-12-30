using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;
using static Spacetide.Core.FileErasure;

namespace Spacetide.UI
{
    /// <summary>How picked items go: into the Recycle Bin or for good, and then whether they are written over first.  Where they are deleted right on a page, the question
    /// has this choice in it.</summary>
    internal sealed class DeleteChoice
    {
        CheckBox _verify;
        bool _verified;

        internal DeleteChoice(Method method, int passes = 1, bool verify = false) => (Method, Passes, _verified) = (method, passes, verify);

        internal Method Method { get; private set; }
        internal bool Recycles => Method == Method.Recycle;
        internal bool Overwrites => Method >= Method.Zero;

        /// <summary>How often each file is written over.</summary>
        internal int Passes { get; private set; }

        /// <summary>The last write is read back and compared.</summary>
        internal bool Verifies => Overwrites && (Method == Method.ThreePass || _verified);

        /// <summary>What is being done, for the line of its task.</summary>
        internal string Action => Words.Get(Recycles ? "Move to Recycle Bin" : Overwrites ? "Overwrite and delete" : "Delete permanently");

        internal string Question => Recycles ? "Move {0} to Recycle Bin?" : Overwrites ? "Overwrite and delete {0}?" : "Delete {0} permanently?";
        internal string Answer => Recycles ? "Move {0} to Recycle Bin" : Overwrites ? "Overwrite and delete {0}" : "Delete {0} permanently";

        /// <summary>What it means for the items, over the list of them.</summary>
        internal string Means => Recycles ? Words.Get("You can restore these items until the Recycle Bin is emptied.") : !Overwrites ? Words.Get("Skip the Recycle Bin. This cannot be undone.") :
            string.Format(Words.Get(Passes == 1
                ? Verifies ? "{0}. 1 full write per file, then read back and verify before permanent deletion. Stopping can leave a partly overwritten file."
                    : "{0}. 1 full write per file before permanent deletion. Stopping can leave a partly overwritten file."
                : Verifies ? "{0}. {1} full writes per file, then read back and verify before permanent deletion. Stopping can leave a partly overwritten file."
                    : "{0}. {1} full writes per file before permanent deletion. Stopping can leave a partly overwritten file."), Kinds()[(int)Method].Name, Passes);

        /// <summary>What to know about writing over files on this drive; null for nothing.</summary>
        internal string Mind(VolumeInfo drive) => Overwrites && drive?.Trim == true
            ? string.Format(Words.Get("{0} is an SSD. It can keep older copies of a file even after overwriting, and so can restore points and backups."), DriveRoom.Short(drive)) : null;

        /// <summary>How much there is to write, and to read back.</summary>
        internal string Writes(long bytes) => string.Format(Words.Get(Verifies ? "{0} to write, {1} to read back" : "{0} to write"), Format.Bytes(bytes * Passes), Format.Bytes(bytes));

        static (string Name, string Tip)[] Kinds() => new[]
        {
            (Words.Get("Recycle Bin"), Words.Get("You can restore the files until you empty the Recycle Bin, which frees the space.")),
            (Words.Get("Delete permanently"), Words.Get("Skip the Recycle Bin. Recovery software may still find the file contents.")),
            (Words.Get("Overwrite with zeros"), Words.Get("Write zeros across each file before deleting it. One pass covers its current contents on a conventional hard disk.")),
            (Words.Get("Overwrite with random data"), Words.Get("Write new random data on each pass, then delete the file.")),
            (Words.Get("DoD-style (3 passes)"), Words.Get("The 1995 DoD 5220.22-M pattern writes zeros, then ones, then a repeated random byte. The final pass is read back before deletion.")),
            (Words.Get("Alternating (7 passes)"), Words.Get("Alternate zeros and ones for six passes, then write random data on the seventh.")),
            (Words.Get("Gutmann (35 passes)"), Words.Get("For older magnetic disks. Uses eight random passes and 27 shuffled recording patterns.")),
        };

        /// <summary>Puts the methods of deleting for good into a picker: without overwriting, and below a line those that write over the files.</summary>
        internal static void Fill(Picker picker)
        {
            foreach (var (name, tip) in Kinds().Skip((int)Method.Delete))
            {
                bool first = picker.Choices.Count == 0;
                var choice = new RadioButton { Content = first ? Words.Get("Without overwriting") : name, ToolTip = tip, IsChecked = first };
                if (picker.Choices.Count == Method.Zero - Method.Delete) (choice.BorderThickness, choice.Margin, choice.Padding) = (new Thickness(0, 1, 0, 0), new Thickness(0, 5, 0, 0), new Thickness(0, 5, 0, 0));
                picker.Choices.Add(choice);
            }
        }

        /// <summary>The choice, for the question; <paramref name="changed"/> is told when it says something else.</summary>
        internal FrameworkElement Row(Action changed)
        {
            var picker = new Picker { Caption = Words.Get("Method"), Explained = true, HorizontalAlignment = HorizontalAlignment.Left };
            Fill(picker);
            var asked = Recycles ? Method.Delete : Method;
            _verify = new CheckBox { Content = Words.Get("Verify final write"), IsChecked = _verified, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0),
                ToolTip = Words.Get("Read the whole file back and compare its contents before deleting it.") };
            var levels = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0), Children = { picker, _verify } };
            void Take(Method method)
            {
                (Method, Passes) = (method, Math.Max(1, FixedPasses(method)));
                Show();
                _verify.IsEnabled = method != Method.ThreePass;   // (that one always is)
                _verify.IsChecked = Verifies;
                changed();
            }
            void Show()
            {
                levels.Visibility = Recycles ? Visibility.Collapsed : Visibility.Visible;
                _verify.Visibility = Overwrites ? Visibility.Visible : Visibility.Collapsed;
            }
            for (int i = 0; i < picker.Choices.Count; i++)
            {
                var method = Method.Delete + i;
                picker.Choices[i].IsChecked = method == asked;
                picker.Choices[i].Checked += (s, e) => Take(asked = method);
            }
            _verify.Click += (s, e) =>
            {
                _verified = _verify.IsChecked == true;
                changed();
            };
            var ways = V.Segments("delete-how", Recycles ? 0 : 1, way => Take(way == 0 ? Method.Recycle : asked), (Words.Get("Recycle Bin"), 0), (Words.Get("Delete permanently"), 1));
            Show();
            return new StackPanel { Margin = new Thickness(0, 6, 0, 10), Children = { ways, levels } };
        }
    }
}
