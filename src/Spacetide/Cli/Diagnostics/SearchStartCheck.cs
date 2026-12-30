#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        /// <summary>--view explore --action search-start-check: the panel under the empty search box opens on every way to the box, in Disk usage and in
        /// a panel of File manager alike, and stays away where nobody asked for it or it is switched off.  Writes <c>&lt;output&gt;.start.txt</c>, which ends with START PASSED.</summary>
        async Task<bool> CheckSearchStart(string output)
        {
            var report = new List<string>();
            void Check(bool ok, string what) => report.Add((ok ? "PASS  " : "FAIL  ") + what);
            async Task Idle() { for (int i = 0; i < 2; i++) await Dispatcher.InvokeAsync(UpdateLayout, DispatcherPriority.ApplicationIdle); }
            bool Open(SearchBox box) => _start?.IsVisible == true && _startOf == box && _start.ActualHeight > 100;
            void Click(UIElement on)
            {
                var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
                on.RaiseEvent(press);
                press.RoutedEvent = Mouse.MouseDownEvent;   // (handled if the preview was, as WPF raises it)
                on.RaiseEvent(press);
            }
            Button Cross() => Descendants<Button>(_start).Single(b => b.IsVisible && b.Style == V.StyleOf("CloseButton"));
            bool Asked() => _start?.IsVisible == true && _start.Asks;
            void Answer(string words) => Press(Descendants<Button>(_start).Single(b => b.IsVisible && Equals(b.Content, Words.Get(words))));
            void Press(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            void Lift(Key key, UIElement on) => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), Environment.TickCount, key) { RoutedEvent = Keyboard.KeyUpEvent });

            string folder = Path.Combine(Path.GetTempPath(), "SpaceTide search start " + Guid.NewGuid().ToString("N").Substring(0, 8)), bundle = Path.Combine(folder, "Bundle.zip");
            Directory.CreateDirectory(Path.Combine(folder, "Deep"));
            File.WriteAllText(Path.Combine(folder, "Deep", "budget plan.txt"), "budget");
            new Core.ZipMaker(new[] { Path.Combine(folder, "Deep") }, default).Write(bundle, _ => { }, default);
            foreach (string page in new[] { "explore", "commander", "files", "types" })
            {
                string named = page switch { "explore" => "Disk usage", "commander" => "File manager", "files" => "Largest files", _ => "File types" };
                bool filesAlone = page is "files" or "types";   // (Ctrl+Shift+F leads from there to the search for everything)
                ShowView(page);
                await Idle();
                var files = InUse as CommanderView;
                if (files != null)
                {
                    files.Current.Open(folder);
                    await files.Settled();
                }
                UIElement list = files != null ? files.Current.ListForTest : page == "files" ? GetView<LargestFilesView>("files").List : page == "types" ? GetView<FileTypesView>("types").List : GetView<ExploreView>("explore").TreeList;
                var box = files != null ? files.Current.SearchField : filesAlone ? PageBox : SearchField;
                void GoToBox()
                {
                    if (filesAlone) FocusPageBox();
                    else OpenSearch();
                }
                async Task Away()
                {
                    CloseStart();
                    if (box.Text.Length > 0) box.Text = "";
                    files?.Current.Search(false);
                    list.Focus();
                    await Idle();
                }
                async Task Stand()   // the empty box, without the panel
                {
                    await Away();
                    files?.Current.Search(true);
                    box.Focus();
                    await Idle();
                    CloseStart();
                }

                (_startAsked, Settings.Current.SearchSuggestions, Settings.Current.SearchSuggestionsAsked) = (true, true, false);
                await Away();
                Check(!Open(box), $"{named}: closed at first");
                PressForTest(Key.F, ModifierKeys.Control);
                await Idle();
                Check(PageBox == box && box.IsKeyboardFocusWithin && Open(box), $"{named}: Ctrl+F from the list goes to the search and opens it");
                await Away();
                Keyboard.ClearFocus();
                await Idle();
                PressForTest(Key.F, ModifierKeys.Control, this);
                await Idle();
                Check(box.IsKeyboardFocusWithin && Open(box), $"{named}: Ctrl+F where nothing had the keyboard");
                await Away();
                OpenSearch();
                await Idle();
                Check(filesAlone ? InUse is ExploreView && SearchField.IsKeyboardFocusWithin && Open(SearchField) : box.IsKeyboardFocusWithin && Open(box), $"{named}: Ctrl+Shift+F");
                if (filesAlone)
                {
                    ShowView(page);
                    await Idle();
                    Check(Equals(box.Tag, SearchField.Tag) && box.Searches, $"{named}: the box names the place it searches, as in Disk usage: {box.Tag}");
                }

                if (files != null)
                {
                    await Away();
                    Press(files.Current.SearchButton);
                    await Idle();
                    Check(box.IsKeyboardFocusWithin && Open(box), $"{named}: the button in the panel's head");
                    await Away();
                    Keyboard.ClearFocus();
                    files.Current.Search(true);   // (as from a menu, which had the keyboard)
                    await Idle();
                    Check(Open(box), $"{named}: from a menu");
                }
                else
                {
                    await Away();
                    Click(box);
                    box.Focus();   // (a text box takes the keyboard only from a button that is really down)
                    await Idle();
                    Check(Open(box), $"{named}: a click into the box");
                }

                Press(Cross());
                await Idle();
                Check(!Open(box) && box.IsKeyboardFocusWithin, $"{named}: its cross closes it, and the keyboard stays in the box (open: {Open(box)}, the keyboard in: {Keyboard.FocusedElement?.GetType().Name ?? "nothing"})");
                Click(box);
                await Idle();
                Check(Open(box), $"{named}: a click into the box that has the keyboard opens it again");

                await Stand();
                box.Text = "b";
                await Idle();
                Check(!Open(box), $"{named}: closed while something is typed");
                PressForTest(Key.Back, 0, box);
                box.Text = "";
                Lift(Key.Back, box);
                await Idle();
                Check(Open(box), $"{named}: emptied with a key it is there again");
                CloseStart();
                box.Text = "budget";
                await Idle();
                if (box.Template.FindName("PART_Clear", box) is ButtonBase clear) Press(clear);
                await Idle();
                Check(box.Text.Length == 0 && Open(box), $"{named}: emptied with its cross too");
                CloseStart();
                box.Text = "budget";
                await Idle();
                PressForTest(Key.Escape, 0, box);
                Lift(Key.Escape, box);
                await Idle();
                Check(box.Text.Length == 0 && !Open(box), $"{named}: Escape ends the search, and nothing lies over the list");

                await Stand();
                ToggleSearchGuide();
                await Idle();
                Check(!Open(box) && box.GuideOpen, $"{named}: the guide and suggestions never overlap");
                Click(box);
                await Idle();
                Check(Open(box) && !box.GuideOpen, $"{named}: clicking the field returns from the guide to suggestions");
                foreach (string query in new[] { "size:>10gb", "size:>10gb", "bob", "video:", "video: bob" })
                {
                    box.Text = query;
                    box.SelectAll();
                    var guide = (ButtonBase)box.GuideButton;
                    Press(guide);
                    await Idle();
                    Check(!Open(box) && box.GuideOpen, $"{named}: the guide replaces suggestions with a query present");
                    Click(box);
                    await Idle();
                    Check(Open(box) && !box.GuideOpen && box.Text == query, $"{named}: clicking a filled field reopens suggestions and keeps {query}");
                    Click(box);
                    await Idle();
                    Check(Open(box) && box.Text == query, $"{named}: another click keeps {query}");
                }
                box.Text = "";

                // the first time its cross asks whether it is to come back
                async Task Ask()
                {
                    (_startAsked, Settings.Current.SearchSuggestions, Settings.Current.SearchSuggestionsAsked) = (false, true, false);
                    await Stand();
                    Click(box);
                    await Idle();
                    Press(Cross());
                    await Idle();
                }
                await Ask();
                Check(Asked() && box.IsKeyboardFocusWithin && !Descendants<Button>(_start).Any(b => b.IsVisible && b.Style == V.StyleOf("Chip")), $"{named}: the first time its cross leaves one question in its place");
                Check(_start.ActualWidth < 520 && _start.ActualHeight < 160, $"{named}: which is small: {_start.ActualWidth:0} x {_start.ActualHeight:0}");
                box.Text = "b";
                await Idle();
                Check(_start?.IsVisible != true, $"{named}: typing goes on, and the question is gone");
                await Stand();
                Click(box);
                await Idle();
                Check(Open(box) && !Asked(), $"{named}: without an answer it is shown as before");
                Press(Cross());
                await Idle();
                Check(_start?.IsVisible != true, $"{named}: and does not ask again until the next start");
                await Ask();
                Press(Cross());
                await Idle();
                Check(_start?.IsVisible != true && Settings.Current.SearchSuggestions && !Settings.Current.SearchSuggestionsAsked, $"{named}: the cross of the question closes it without an answer");
                await Ask();
                Answer("Show again");
                await Idle();
                Check(_start?.IsVisible != true && box.IsKeyboardFocusWithin && Settings.Current.SearchSuggestions && Settings.Current.SearchSuggestionsAsked, $"{named}: Show again closes it for now");
                _startAsked = false;   // (as after the next start)
                Click(box);
                await Idle();
                bool back = Open(box) && !Asked();
                Press(Cross());
                await Idle();
                Check(back && _start?.IsVisible != true, $"{named}: it is shown again, and never asks again");
                await Ask();
                Answer("Don’t show again");
                await Idle();
                Check(_start?.IsVisible != true && box.IsKeyboardFocusWithin && !Settings.Current.SearchSuggestions, $"{named}: Don't show again");
                Click(box);
                await Idle();
                bool away = _start?.IsVisible != true;
                await Away();
                PressForTest(Key.F, ModifierKeys.Control);
                await Idle();
                away &= _start?.IsVisible != true && box.IsKeyboardFocusWithin;
                box.Text = "b";
                await Idle();
                box.Text = "";
                Lift(Key.Back, box);
                await Idle();
                Check(away && _start?.IsVisible != true, $"{named}: then no click, key or emptied box opens it, and the search works on");
                CheckBox Switch() => Descendants<CheckBox>(GetView<SettingsView>("settings")).Single(c => (System.Windows.Automation.AutomationProperties.GetLabeledBy(c) as TextBlock)?.Text == Words.Get("Search suggestions"));
                ShowView("settings");
                GetView<SettingsView>("settings").ShowCategory("layout");
                await Idle();
                bool off = Switch().IsChecked == false;
                Switch().IsChecked = true;
                Check(off && Settings.Current.SearchSuggestions, $"{named}: Settings shows it off, and turns it on again");
                ShowView(page);
                await Idle();
                GoToBox();
                await Idle();
                Check(Open(box) && !Asked(), $"{named}: which brings it back");

                await Stand();
                ShowView("home");
                await Idle();
                Check(_start?.IsVisible != true, $"{named}: it does not follow to another page");
                ShowView(page);
                await Idle();
                Check(!Open(box), $"{named}: and nobody asked for it on the way back");
                GoToBox();
                await Idle();
                Check(Open(box), $"{named}: it opens there again");
                Check(!Descendants<Button>(_start).Any(b => b.IsVisible && Equals(b.Content, Words.Get("Move and sort files…"))), $"{named}: only what a search can start with is in it");
                var first = Descendants<Button>(_start).First(b => b.Style == V.StyleOf("Chip"));
                Press(first);
                await Idle();
                Check(box.Text.Length > 0 && !Open(box) && box.IsKeyboardFocusWithin, $"{named}: a filter clicked in it goes into the box: {box.Text}");
                await Away();

                // a search left on screen for a moment is offered again
                RecentSearches.Clear();
                GoToBox();
                await Idle();
                box.Text = files != null ? "budget" : "te";
                await Task.Delay(3500);
                string sought = box.Text;
                Check(RecentSearches.All.Contains(sought), $"{named}: a search left on screen is kept");
                await Away();
                GoToBox();
                await Idle();
                Check(Open(box) && Descendants<TextBlock>(_start).Any(text => text.IsVisible && text.Text == sought), $"{named}: and offered in it");
                await Away();
                if (page == "files")
                {
                    // each part of what is asked has a chip of its own, and what another page asks for is no search made here
                    var largest = GetView<LargestFilesView>("files");
                    async Task<bool> Lists(string words)
                    {
                        for (int i = 0; i < 100 && !(largest.IsReady && largest.ShowsResultsFor(words)); i++) await Task.Delay(30);
                        return box.Text == words && largest.IsReady && largest.ShowsResultsFor(words);
                    }
                    async Task<bool> TakeOff(int chip, string left)
                    {
                        Press(Descendants<Button>(largest.ActiveFilters.ChipsForTest.Children.OfType<Border>().ElementAt(chip)).Single());
                        return await Lists(left);
                    }
                    box.Text = "te video:|pic: date:<1year";
                    Check(await Lists(box.Text) && largest.ActiveFilters.ChipsForTest.Children.OfType<Border>().Count() == 3, $"{named}: two filters and the words are three chips");
                    Check(await TakeOff(0, "te date:<1year") && await TakeOff(1, "date:<1year"), $"{named}: each goes alone and leaves the others in the box");
                    Press(largest.ActiveFilters.ShowAllForTest);
                    Check(await Lists("") && !largest.ActiveFilters.IsVisible, $"{named}: Show all empties the box");
                    RecentSearches.Clear();
                    largest.ShowExtension("dll");
                    Check(await Lists("*.dll") && largest.List.Items.Count > 0, $"{named}: opened from File types it lists that extension");
                    await Task.Delay(2600);
                    Check(RecentSearches.All.Count == 0, $"{named}: and that is not kept as a search");
                    await Away();
                }
                if (files == null) continue;

                // the one button over the list searches; what is in an archive is only listed, and there it filters
                var button = files.Current.SearchButton;
                files.Current.ViewsForTest.Items.OfType<MenuItem>().Single(item => Equals(item.Header, Words.Get("Filter by name"))).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                await Idle();
                Check(files.Current.Top.Box is { IsKeyboardFocusWithin: true, Searches: false } && _start?.IsVisible != true, "Files: View has the filter of the list, and nothing opens under it");
                files.Current.FilterForTest("deep");
                await files.Settled();
                Check(string.Join("/", files.Current.NamesForTest) == "Deep", "Files: it leaves what fits: " + string.Join("/", files.Current.NamesForTest));
                Check(Equals(button.ToolTip, Words.Get("Filter by name")), "Files: the button over the list is the one that closes it");
                Press(button);
                await files.Settled();
                Check(files.Current.Top.Box == null && files.Current.NamesForTest.Length == 2, "Files: closed, all are listed again");
                files.Current.FilterForTest("");
                files.Current.Filter(true);
                PressForTest(Key.F, ModifierKeys.Control);
                await Idle();
                Check(files.Current.Searches && Open(box), "Files: Ctrl+F leads from the filter to the search");
                await Away();
                files.Current.Open(bundle);
                await files.Settled();
                Check(!files.Current.Searchable && button.IsVisible && Equals(button.ToolTip, Words.Get("Filter by name")), "Files: in an archive the button filters");
                Press(button);
                await Idle();
                Check(files.Current.Top.Box is { IsKeyboardFocusWithin: true, Searches: false } && _start?.IsVisible != true, "Files: its filter opens there");
                Press(button);
                await Idle();
                PressForTest(Key.F, ModifierKeys.Control);
                await Idle();
                Check(files.Current.Top.Box is { IsKeyboardFocusWithin: true, Searches: false }, "Files: Ctrl+F opens it too");
                files.Current.Open(folder);
                await files.Settled();
                Check(files.Current.Top.Box == null && !Equals(button.ToolTip, Words.Get("Filter by name")), "Files: outside it the button searches again");
                files.Current.Open(null);
                await files.Settled();
            }
            try { Directory.Delete(folder, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { report.Add("left behind: " + folder); }
            return FinishCheck(output + ".start.txt", report, "START", !report.Any(line => line.StartsWith("FAIL")));
        }
    }
}
#endif
