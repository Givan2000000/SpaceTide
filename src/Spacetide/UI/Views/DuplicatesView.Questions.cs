using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Microsoft.Win32;
using Spacetide.Core;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // The questions before copies go, or links take their places: what each drive gets back, and every copy with the one that stays.
    public partial class DuplicatesView
    {
        /// <summary>What becomes of marked copies on another drive than the one that stays, where no hard link reaches.</summary>
        enum Others { Leave, Recycle, Link }

        internal static string Copies(int count, string one, string many) => ToolList.Say(count, one, many);

        bool AskRemove(Window owner, List<GoingCopy> plan, bool permanent)
        {
            var said = new StackPanel();
            string bytes = Format.Bytes(plan.Sum(c => c.Bytes)), count = plan.Count.ToString("N0");
            said.Children.Add(Line(string.Format(Words.Get(plan.Count == 1
                    ? permanent ? "1 copy ({1}) is deleted permanently. The copy shown next to it is kept." : "1 copy ({1}) is moved. The copy shown next to it is kept."
                    : permanent ? "{0} copies ({1}) are deleted permanently. The copy shown next to each one is kept." : "{0} copies ({1}) are moved. The copy shown next to each one is kept."), count, bytes),
                HowCompared(plan)));
            if (permanent) said.Children.Add(Quiet(Words.Get("This cannot be undone.") + Actions.ErasedNote(plan.Select(p => p.Path)).Replace("\n\n", " ")));
            Warn(said, plan, links: false);
            WarnCloud(said, plan);
            said.Children.Add(DriveLines(plan, permanent ? "{0} free now, {1} after" : "{0} free now, {1} when you empty the Recycle Bin"));
            return Ask(owner, permanent ? Copies(plan.Count, "Delete 1 copy permanently?", "Delete {0} copies permanently?") : Copies(plan.Count, "Move 1 marked copy to the Recycle Bin?", "Move {0} marked copies to the Recycle Bin?"),
                said, plan, new TextBlock { Text = permanent ? "" : Words.Get("You can restore them until you empty the Recycle Bin") },
                permanent ? Copies(plan.Count, "Delete 1 copy", "Delete {0} copies") : Copies(plan.Count, "Move 1 copy to Recycle Bin", "Move {0} copies to Recycle Bin"), danger: true, out _);
        }

        bool AskLinks(Window owner, List<GoingCopy> plan, List<GoingCopy> elsewhere, out Others others)
        {
            var said = new StackPanel();
            said.Children.Add(Quiet(Words.Get("A hard link is another name for the same file. Every path still opens it, and the space is used only once. When you change the file through one path, it changes at all of them."), "Text"));
            said.Children.Add(Quiet(Words.Get("Each copy is compared byte for byte first. There is no Undo for links: to have separate files again, copy one of them.")));
            Warn(said, plan, links: true);
            WarnCloud(said, elsewhere);
            said.Children.Add(Heading(Copies(plan.Count, "1 copy is on the same drive as the copy you keep", "{0} copies are on the same drive as the copy you keep")));
            said.Children.Add(DriveLines(plan, "{0} free now, {1} after"));
            long here = plan.Sum(c => c.Bytes), there = elsewhere.Sum(c => c.Bytes);
            var chosen = Others.Leave;
            var foot = new TextBlock { FontWeight = FontWeights.SemiBold };
            Button answer = null;
            void Said()
            {
                foot.Text = elsewhere.Count == 0 ? string.Format(Words.Get("Frees {0}"), Format.Bytes(here))
                    : string.Format(Words.Get("Frees {0} of the {1} marked"), Format.Bytes(here + (chosen == Others.Leave ? 0 : there)), Format.Bytes(here + there));
                if (answer != null) answer.Content = chosen == Others.Recycle ? string.Format(Words.Get(elsewhere.Count == 1 ? "Replace {0} and move 1 copy" : "Replace {0} and move {1} copies"), plan.Count.ToString("N0"), elsewhere.Count.ToString("N0"))
                    : Copies(plan.Count + (chosen == Others.Link ? elsewhere.Count : 0), "Replace 1 copy", "Replace {0} copies");
            }
            if (elsewhere.Count > 0)
            {
                said.Children.Add(Heading(Copies(elsewhere.Count, "1 copy is on another drive", "{0} copies are on another drive"), Words.Get("Hard links work only within one drive")));
                string more = string.Format(Words.Get("Frees another {0}."), Format.Bytes(there));
                bool links = Elevation.IsAdministrator || DeveloperMode;
                string drives = string.Join(", ", elsewhere.Select(c => Marks.DriveOf(c.Stays).Root).Distinct().Select(NameOf));
                void Offer(Others what, string title, string about, bool enabled = true)
                {
                    var choice = new RadioButton { Style = V.StyleOf("PickRow"), GroupName = "others", IsChecked = what == Others.Leave, IsEnabled = enabled, Opacity = enabled ? 1 : 0.55, Margin = new Thickness(-10, 0, 0, 0),
                        Content = new StackPanel { Children = { V.Text(Words.Get(title)), Plain(about) } } };
                    choice.Checked += (s, e) => { chosen = what; Said(); };
                    said.Children.Add(choice);
                }
                Offer(Others.Leave, "Leave them", Words.Get("They are not changed and keep their marks."));
                Offer(Others.Recycle, "Move them to the Recycle Bin", more);
                Offer(Others.Link, "Replace them with symbolic links", links ? more + " " + string.Format(Words.Get("A symbolic link stops working when {0} is not connected."), drives)
                    : Words.Get("Windows allows this only as administrator, or with its developer mode on."), links);
            }
            Said();
            bool yes = Ask(owner, Copies(plan.Count, "Replace 1 copy with a hard link?", "Replace {0} copies with hard links?"), said, elsewhere.Count > 0 ? elsewhere : plan, foot,
                Copies(plan.Count, "Replace 1 copy", "Replace {0} copies"), danger: false, out _, button => answer = button);
            others = chosen;
            return yes;
        }

        /// <summary>What is made sure of right before a copy goes.</summary>
        static string HowCompared(List<GoingCopy> plan)
        {
            int online = plan.Count(c => c.Copy.Online || c.Keeper.Online);
            string whole = Words.Get("Each copy is compared with it byte for byte first."), sum = Words.Get("In Google Drive the two are first compared by the fingerprint Google keeps of each, so they are not downloaded.");
            return online == 0 ? whole : online == plan.Count ? sum : whole + " " + sum;
        }

        static bool DeveloperMode
        {
            get
            {
                try { return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock", "AllowDevelopmentWithoutDevLicense", 0) is 1; }
                catch (Exception ex) when (ex is IOException || ex is System.Security.SecurityException) { return false; }
            }
        }

        // ------------------------------------------------------------------ the words

        static TextBlock Line(string strong, string more)
        {
            var line = new TextBlock { TextWrapping = TextWrapping.Wrap };
            foreach (var run in Reading.Runs(strong))
            {
                run.FontWeight = FontWeights.SemiBold;
                line.Inlines.Add(run);
            }
            line.Inlines.Add(" ");
            line.Inlines.AddRange(Reading.Runs(more));
            return line;
        }

        static TextBlock Quiet(string text, string ink = "Text2")
        {
            var line = V.Text(text, brush: V.Res(ink));
            line.TextWrapping = TextWrapping.Wrap;
            return line;
        }

        static TextBlock Plain(string text)
        {
            var line = V.Text(text, "Caption");
            line.FontWeight = FontWeights.Normal;
            return line;
        }

        static FrameworkElement Heading(string strong, string more = null)
        {
            var line = Line(strong, "");
            line.Margin = new Thickness(0, 16, 0, 4);
            if (more != null) line.Inlines.Add(new Run(" " + more) { Foreground = V.Res("Text2") });
            return line;
        }

        /// <summary>A program file among them: what can stop working.</summary>
        static void Warn(StackPanel said, List<GoingCopy> plan, bool links)
        {
            var risky = plan.FirstOrDefault(c => c.Copy.ProgramFile || links && c.Keeper.ProgramFile);
            if (risky == null) return;
            var line = Quiet(Words.Get(links ? "An update that writes to a linked program file can change another installation." : "A game or app may stop working if it expects a file at the removed path.") + " " + risky.Path, "Text");
            line.Margin = new Thickness(0, 6, 0, 0);
            said.Children.Add(line);
        }

        /// <summary>What goes from a folder that is kept the same in the cloud goes there as well: that is not seen from this PC.</summary>
        static void WarnCloud(StackPanel said, List<GoingCopy> going)
        {
            var folders = CloudFiles.Folders();
            if (!going.Exists(c => c.Copy.Online || folders.Exists(folder => Safety.IsUnder(c.Path, folder)))) return;
            var line = Quiet(Words.Get("Copies in OneDrive, Dropbox and other cloud folders also disappear from the cloud and your other devices."), "Text");
            line.Margin = new Thickness(0, 6, 0, 0);
            said.Children.Add(line);
        }

        /// <summary>What each drive gets back, one line each: "Windows (C:)  frees 5.56 GB  464 GB free now, 470 GB after".</summary>
        FrameworkElement DriveLines(IEnumerable<GoingCopy> copies, string room)
        {
            var grid = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            for (int i = 0; i < 4; i++) grid.ColumnDefinitions.Add(new ColumnDefinition { Width = i < 3 ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            foreach (var drive in copies.GroupBy(c => Marks.DriveOf(c.Path).Root).Select(d => (Root: d.Key, Bytes: d.Sum(c => c.Bytes))).OrderByDescending(d => d.Bytes))
            {
                int row = grid.RowDefinitions.Count;
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(24) });
                void Put(int column, FrameworkElement what)
                {
                    what.VerticalAlignment = VerticalAlignment.Center;
                    Grid.SetRow(what, row);
                    Grid.SetColumn(what, column);
                    grid.Children.Add(what);
                }
                Put(0, new ItemIcon { Symbol = ItemSymbol.ForPath(drive.Root, true), Margin = new Thickness(0, 0, 8, 0) });
                Put(1, V.Text(NameOf(drive.Root)));
                var frees = V.Text(Words.Alone(string.Format(Words.Get("frees {0}"), Format.Bytes(drive.Bytes))), weight: FontWeights.SemiBold);
                frees.Margin = new Thickness(28, 0, 28, 0);
                Put(2, frees);
                var (now, after) = FreeOn(drive.Root) is long free ? Format.Apart(free, free + drive.Bytes) : default;
                Put(3, Quiet(now == null ? "" : string.Format(Words.Get(room), now, after)));
            }
            return grid;
        }

        // ------------------------------------------------------------------ the card

        /// <summary>How a question is put; the pictures of the developer copy draw its card instead.</summary>
        internal static Action<Window> ShowQuestion = w => Dialogs.ShowModal(w);

        /// <summary>The words over the table, the table from edge to edge, and the answers on a band at its foot.  Cancel has the keyboard: these are questions to read.</summary>
        static bool Ask(Window owner, string title, FrameworkElement said, List<GoingCopy> copies, TextBlock aside, string answer, bool danger, out CopyTable table, Action<Button> made = null)
        {
            bool yes = false;
            var w = Question(owner, title, said, copies, aside, answer, danger, out table, made, () => yes = true);
            ShowQuestion(w);
            return yes;
        }

        internal static Window Question(Window owner, string title, FrameworkElement said, List<GoingCopy> copies, TextBlock aside, string answer, bool danger, out CopyTable table, Action<Button> made, Action yes)
        {
            var w = Dialogs.NewWindow(owner, title);
            var room = Dialogs.Room(owner);
            var whole = new DockPanel { Width = Math.Min(1040, room.Width) };
            var card = Dialogs.Card(w, whole);
            card.Padding = new Thickness(0);

            var no = V.Button(Words.Get("Cancel"), (s, e) => w.Close());
            no.IsCancel = no.IsDefault = true;
            no.MinWidth = 72;
            var ok = V.Button(answer, (s, e) => { yes(); w.Close(); }, danger ? "Danger" : "Primary");
            ok.Margin = new Thickness(8, 0, 0, 0);
            made?.Invoke(ok);
            w.Loaded += (s, e) => no.Focus();
            aside.VerticalAlignment = VerticalAlignment.Center;
            aside.TextTrimming = TextTrimming.CharacterEllipsis;
            aside.Margin = new Thickness(0, 0, 14, 0);
            var answers = new StackPanel { Orientation = Orientation.Horizontal, Children = { no, ok } };
            DockPanel.SetDock(answers, Dock.Right);
            var foot = new Border { Padding = new Thickness(20, 11, 12, 11), BorderThickness = new Thickness(0, 1, 0, 0), CornerRadius = new CornerRadius(0, 0, 13, 13), Child = new DockPanel { Children = { answers, aside } } };
            foot.SetResourceReference(Border.BackgroundProperty, "Elevated");
            foot.SetResourceReference(Border.BorderBrushProperty, "Line");
            DockPanel.SetDock(foot, Dock.Bottom);
            whole.Children.Add(foot);

            var top = new StackPanel { Margin = new Thickness(20, 14, 12, 14), Children = { Dialogs.Header(title, w.Close), new Border { Padding = new Thickness(0, 0, 8, 0), Child = said } } };
            DockPanel.SetDock(top, Dock.Top);
            whole.Children.Add(top);
            var shown = table = new CopyTable(copies, results: false) { MinHeight = 86, Height = Math.Min(30 + 28 * Math.Min(12, copies.Count) + 8, Math.Max(120, room.Height - 330)) };
            PathCopy.Attach<GoingCopy>(shown.List, copy => copy.Path, ignored: w.Close);   // (an exclusion changes what the question is about)
            whole.Children.Add(shown);
            w.MouseLeftButtonDown += (s, e) => Dialogs.MoveCard(w, e);
            w.KeyDown += (s, e) => { if (e.Key == Key.Escape) w.Close(); };
            return w;
        }
    }
}
