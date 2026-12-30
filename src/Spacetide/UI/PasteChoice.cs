using System;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    internal sealed class PasteChoice : Window
    {
        internal enum Action { Cancel, Explorer, Paste, Replace }
        internal Action Choice { get; private set; }
        internal CheckBox Verify { get; }
        /// <summary>The answers, one under the other, and where the files come from and go.</summary>
        internal readonly StackPanel Options = new StackPanel();
        internal readonly Grid Locations = new Grid { Margin = new Thickness(20, 11, 20, 0) };
        static bool _initialized, _fromRight;

        /// <summary>The question for <paramref name="paths"/>, of which <paramref name="folders"/> are folders (-1: not known,
        /// see <see cref="Core.PickedKinds"/>). It says what they are, where they come from and where they go, never an item
        /// one by one: a selection of a million items costs it no more than one of two.</summary>
        internal PasteChoice(string[] paths, int folders, string folder, bool move, IntPtr owner = default)
        {
            string picked = paths.Length > 1 ? ToolList.Picked(paths.Length, folders) : null;
            Title = picked == null ? Words.Get(move ? "Move" : "Copy") : string.Format(Words.Get(move ? "Move {0}" : "Copy {0}"), picked);
            MinWidth = 520;
            MaxWidth = 620;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (owner != IntPtr.Zero)
            {
                // The listener runs in the background. Own the modal question with
                // the requesting Explorer frame so it cannot appear behind that frame.
                new WindowInteropHelper(this) { Owner = owner };
                WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            ResizeMode = ResizeMode.NoResize;
            UseLayoutRounding = true;
            Background = V.Res("CardBg");
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 42, GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });
            var panel = new StackPanel();
            Content = new Border { Child = panel, Background = Background, BorderBrush = V.Res("BorderBrush"), BorderThickness = new Thickness(1),
                FlowDirection = Reading.Flow };
            var header = new DockPanel { Height = 40, Margin = new Thickness(20, 0, 8, 0) };
            var close = V.Button(null, (s, e) => Close(), "CloseButton");
            close.IsCancel = true;
            close.ToolTip = Words.Get("Close (Esc)");
            AutomationProperties.SetName(close, Words.Get("Close"));
            WindowChrome.SetIsHitTestVisibleInChrome(close, true);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            var logo = V.Icon("IcLogo", 17, V.Res("Accent"));
            logo.Margin = V.Space(right: 10);
            header.Children.Add(logo);
            var title = V.Text(Title, size: 15, weight: FontWeights.SemiBold);
            title.VerticalAlignment = VerticalAlignment.Center;
            header.Children.Add(title);
            // (sections from edge to edge, as in the window that copies: the title, what goes where, the answers, the band)
            Border Section(UIElement child, string ground, Thickness lines) =>
                new Border { Child = child, Background = V.Res(ground), BorderBrush = V.Res("SectionLine"), BorderThickness = lines };
            panel.Children.Add(Section(header, "Bg", new Thickness(0, 0, 0, Pane.Line)));

            // Measure the translated labels together. Both paths and any wrapped
            // continuation lines start in the same column.
            Locations.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Locations.ColumnDefinitions.Add(new ColumnDefinition());
            panel.Children.Add(Locations);
            void Location(string label, string text)
            {
                int row = Locations.RowDefinitions.Count;
                Locations.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                int gap = row == 0 ? 0 : 6;
                var caption = V.Text(label, brush: V.Res("Muted"));
                caption.Margin = V.Space(top: gap, right: 18);
                Grid.SetRow(caption, row);
                Locations.Children.Add(caption);
                var path = V.Text(text);
                path.Margin = V.Space(top: gap);
                path.TextWrapping = TextWrapping.Wrap;
                path.MaxHeight = 64;
                path.ToolTip = text;
                Grid.SetRow(path, row);
                Grid.SetColumn(path, 1);
                Locations.Children.Add(path);
            }
            // (one item by its full path; several by the folder they are in, or "Several folders")
            Location(Words.Get("Source"), paths.Length == 1 ? paths[0] : ToolList.From(paths));
            Location(Words.Get("Destination"), folder);

            var answers = Section(Options, "CardBg", new Thickness(0, Pane.Line, 0, 0));
            answers.Margin = V.Space(top: 14);
            panel.Children.Add(answers);
            Button Option(Action action, string label, string about)
            {
                var words = new StackPanel();
                words.Children.Add(V.Text(label, "OwnInk", weight: FontWeights.SemiBold));
                var hint = V.Text(about, "OwnInk", 12);
                hint.Margin = V.Space(top: 2);
                hint.Opacity = 0.8;
                hint.TextWrapping = TextWrapping.Wrap;
                words.Children.Add(hint);
                var button = new Button { Content = words, Style = V.StyleOf("AnswerRow") };
                if (Options.Children.Count == 0) button.BorderThickness = new Thickness();   // (the section's line is over the first)
                AutomationProperties.SetName(button, label);
                AutomationProperties.SetHelpText(button, about);
                button.Click += (s, e) => { Choice = action; DialogResult = true; };
                Options.Children.Add(button);
                return button;
            }
            // Copied into the folder they are in: each gets a copy beside it under a numbered name, and nothing there is
            // replaced (CopyPlan.CopyName), so there is no Replace to offer.
            bool beside = !move && paths.Length > 0 && Core.Copy.CopyPlan.Elsewhere(paths, folder).Length == 0;
            string about = !beside ? Words.Get("Ask before replacing files with the same name.")
                : paths.Length > 1 ? Words.Get("Create a numbered copy of each in the same folder.")
                : string.Format(Words.Get("Create a copy in the same folder, named {0}."), CopyNameOf(paths[0]));
            var normal = Option(Action.Paste, Words.Get("Paste with SpaceTide…"), about);
            if (!beside)
                Option(Action.Replace, Words.Get("Paste and Replace with SpaceTide…"),
                    Words.Get("Replace files with the same name without asking, for this paste only."));
            Option(Action.Explorer, Words.Get("Paste with File Explorer"), Words.Get("File Explorer does it, or the copy program you use with it."));
            bool required = move && Settings.Current.VerifyMoves;
            Verify = new CheckBox
            {
                Content = Words.Get(move ? "Verify moves between drives" : "Verify each copy with SpaceTide"),
                IsChecked = move ? required : Settings.Current.PasteVerify,
                IsEnabled = !required, VerticalAlignment = VerticalAlignment.Center
            };
            if (move)
            {
                Verify.ToolTip = Words.Get(required ? "Change move verification in Settings under Copy / Move." :
                    "Verify each copy before removing the original");
                ToolTipService.SetShowOnDisabled(Verify, true);
            }
            var foot = new DockPanel();
            var cancel = V.Button(Words.Get("Cancel"), (s, e) => Close());
            cancel.MinWidth = 82;
            cancel.Margin = V.Space(left: 16);
            DockPanel.SetDock(cancel, Dock.Right);
            foot.Children.Add(cancel);
            foot.Children.Add(Verify);
            panel.Children.Add(new Border { Child = foot, Style = V.StyleOf("PopFoot"), CornerRadius = new CornerRadius() });
            Loaded += (s, e) =>
            {
                if (owner != IntPtr.Zero && !IsActive) Activate();
                normal.Focus();
            };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Down && e.Key != Key.Up) return;
                int index = Options.Children.IndexOf(Keyboard.FocusedElement as UIElement), count = Options.Children.Count;
                if (index < 0) return; // (the other controls keep their own keys)
                Options.Children[(index + (e.Key == Key.Down ? 1 : count - 1)) % count].Focus();
                e.Handled = true;
            };
        }

        static string CopyNameOf(string path)
        {
            bool folder;
            try { folder = Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0; }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { folder = false; }
            return Core.Copy.CopyPlan.CopyName(Path.GetDirectoryName(path), Path.GetFileName(path), folder);
        }

        // The settings, words and look each question takes as they are then. The first time also when files are copied
        // (ExplorerPaste.Prepare): the look's first load is a good part of the first question's time.
        internal static void PrepareLook()
        {
            Settings.LoadForTransfer();
            Words.Initialize(Settings.Current.DisplayLanguage);
            Core.Region.Use(Settings.Current.RegionalFormat);
            var theme = Settings.Current.PasteTheme switch
            {
                TransferTheme.Light => ThemeMode.Light, TransferTheme.Dark => ThemeMode.Dark,
                TransferTheme.App => Settings.Current.Theme, _ => ThemeMode.System
            };
            bool turned = _initialized && _fromRight != Reading.FromRight;   // a language read the other way since
            if (turned)
                Application.Current.Resources = new ResourceDictionary { MergedDictionaries =
                    { new ResourceDictionary { Source = new Uri("/UI/Theme/Theme.xaml", UriKind.Relative) } } };
            if (!_initialized || turned) App.ApplyLook(Array.Empty<string>(), theme);
            else Theme.Apply(theme);
            _initialized = true;
            _fromRight = Reading.FromRight;
        }

        // Ask each time's question, about what the listener took from the clipboard (ExplorerPaste.Choose).
        internal static void ShowFor(ExplorerFolder folder, uint sequence, IntPtr owner, string[] selection, int folders, bool move)
        {
            PrepareLook();
            ExplorerPaste.Check(sequence);
            var paths = TransferWindow.TransferSources(selection);
            if (paths == null) throw new IOException(Words.Get("Copy or cut files or folders in File Explorer first."));
            // A cut pasted into the folder it is in changes nothing, as in File Explorer: what is there already is left
            // out, and when that is all of it, there is nothing to ask.
            int picked = paths.Length;
            if (move && (paths = Core.Copy.CopyPlan.Elsewhere(paths, folder.Path)).Length == 0) return;
            // (which of those left out were folders is not known: the rest are then called items)
            if (paths.Length != picked) folders = -1;
            var prompt = new PasteChoice(paths, folders, folder.Path, move, owner);
            ExplorerPaste.Check(sequence);
#if TESTS
            // --bench-listener --ask: the question on the bench's own desktop, closed as soon as it is drawn.
            if (ExplorerPaste.Probe) prompt.ContentRendered += (s, e) => { ExplorerPaste.ProbeShown(); prompt.Close(); };
#endif
            if (owner != ExplorerPaste.Foreground && !ExplorerPaste.Probe)
                throw new IOException(Words.Get("Paste did not start. Try again."));
            if (prompt.ShowDialog() != true) return;
            if (ExplorerPaste.Status != PasteMode.Ask)
                throw new IOException(Words.Get("Paste did not start. Try again."));
            Launch(folder, sequence, owner, paths, move, prompt.Choice, prompt.Verify.IsChecked);
        }

        static void Launch(ExplorerFolder folder, uint sequence, IntPtr owner, string[] paths, bool move, Action choice, bool? verify)
        {
            if (choice == Action.Cancel) return;
            ExplorerPaste.Check(sequence);
            if (choice == Action.Explorer)
            {
                folder.Paste(sequence);
                return;
            }
            if (!ExplorerPaste.Permitted(folder, ref sequence, owner, paths, move, out bool administrator, out string into)) return;
            ExplorerPaste.Launch(folder, sequence, owner, choice == Action.Replace, verify, administrator, into)?.Dispose();
        }
    }
}
