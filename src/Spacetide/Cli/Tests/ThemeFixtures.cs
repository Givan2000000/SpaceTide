using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Spacetide.Core;
using Spacetide.UI;
using static Spacetide.UI.Hues;

namespace Spacetide.Cli
{
    /// <summary>
    /// The looks of the app, measured: how clearly each one's text stands against what it is written on (the contrast
    /// ratio of the accessibility guidelines, 1 to 21), that the first dark look and the first light look - the ones
    /// the app starts with - are the easiest to read, and that the choice is kept in the settings.
    /// </summary>
    static class ThemeFixtures
    {
        static double Luminance(uint argb)
        {
            double Part(int shift)
            {
                double c = ((argb >> shift) & 255) / 255.0;
                return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Part(16) + 0.7152 * Part(8) + 0.0722 * Part(0);
        }

        /// <summary>How clearly one colour stands against another: 1 (the same) to 21 (black on white).</summary>
        internal static double Contrast(uint a, uint b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        /// <summary>A colour seen through (its alpha) on an opaque one: what the eye gets.</summary>
        static uint Over(uint colour, uint under)
        {
            double t = (colour >> 24) / 255.0;
            uint Part(int shift) => (uint)Math.Round(((under >> shift) & 255) + (((colour >> shift) & 255) - (double)((under >> shift) & 255)) * t) << shift;
            return 0xFF000000u | Part(16) | Part(8) | Part(0);
        }

        /// <summary>How far apart two colours are, red, green and blue together (0 to 441).</summary>
        static double Distance(uint a, uint b)
        {
            double d = 0;
            for (int shift = 0; shift <= 16; shift += 8) d += Math.Pow(((a >> shift) & 255) - (double)((b >> shift) & 255), 2);
            return Math.Sqrt(d);
        }

        /// <summary>The least contrast of a colour on the surfaces text is written on: the window, the side panel, a card.</summary>
        static double Least(Theme.Palette p, uint colour) => new[] { p.Bg, p.Panel, p.Card }.Min(surface => Contrast(colour, surface));

        /// <summary>The least contrast of the words that say good, careful or danger: on the window, the side panel and
        /// a card, and on their own soft tint over each (the title bar's Fast scan pill, a drive's health).</summary>
        static double OnTint(Theme.Palette p, uint colour, uint soft) =>
            new[] { p.Bg, p.Panel, p.Card }.Min(surface => Math.Min(Contrast(colour, surface), Contrast(colour, Over(soft, surface))));

        public static void Run(StringBuilder sb, string dir, Action<bool, string> check)
        {
            sb.AppendLine("-- the looks: how readable each is --");
            foreach (bool light in new[] { false, true })
            {
                var looks = Theme.Looks(light);
                looks = looks.Concat(new[] { light ? Theme.Classic : Theme.ClassicDark }).ToArray();
                string side = light ? "light" : "dark";
                check(looks.Count >= 3 && looks.All(p => p.Light == light && p.Name.Length > 0 && p.About.Length > 0) &&
                      looks.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == looks.Count,
                    $"there are several {side} looks to choose from, each with a name of its own ({string.Join(", ", looks.Select(p => p.Name))})");
                // every look: text that can be read by the guidelines' ordinary measure (4.5 to 1), wherever it is written
                var weak = new List<string>();
                foreach (var p in looks)
                {
                    void Needs(string what, double ratio, double atLeast)
                    {
                        if (ratio < atLeast) weak.Add($"{p.Name}: {what} {ratio:N1}");
                    }
                    Needs("text", Least(p, p.Text), 10);
                    Needs("second text", Least(p, p.Text2), 5.5);
                    Needs("small gray text", Least(p, p.Muted), 4.5);
                    Needs("text on a raised surface", Contrast(p.Text, p.Elevated), 10);
                    Needs("second text on a raised surface", Contrast(p.Text2, p.Elevated), 4.5);
                    Needs("links", Contrast(p.Accent2, p.Card), 4.5);
                    Needs("the accent", Contrast(p.Accent, p.Card), 4.5);
                    Needs("the main button's letters", Contrast(p.ButtonInk, p.ButtonFill), 4.5);
                    Needs("what is written on a bar", Math.Min(Contrast(p.PrimaryInk, p.PrimaryA), Contrast(p.PrimaryInk, p.PrimaryB)), 4.5);
                    Needs("a ticked box's tick, also when pointed at", Math.Min(Contrast(p.Panel, p.Text), Contrast(p.Panel, p.Text2)), 4.5);
                    Needs("good", OnTint(p, p.Success, p.SuccessSoft), 4.5);
                    Needs("careful", OnTint(p, p.Warning, p.WarningSoft), 4.5);
                    Needs("danger", OnTint(p, p.DangerText, p.DangerSoft), 4.5);
                    uint toast = p.Light ? p.Selection : Theme.PathGround(p);
                    Needs("the toast's words", Contrast(p.Light ? p.OnPick : p.Text, toast), 7);
                    Needs("the toast's details and close button", Contrast(p.Light ? p.OnPickSoft : p.Text2, toast), 4.5);
                    Needs("the toast's outline on the page", Least(p, p.Accent), 3);
                }
                check(weak.Count == 0, $"every {side} look's text can be read wherever it is written" + (weak.Count == 0 ? "" : " - too faint: " + string.Join("; ", weak)));
                // one color of someone's own for all words: whatever it is, they can be read, and the second words and the small
                // ones are never plainer than the first; its own color on the boxes of charts only where it can be read there
                var lost = new List<string>();
                foreach (var p in looks)
                    foreach (uint own in new[] { 0xFFFFD27Fu, 0xFF000000u, 0xFFFFFFFFu, 0xFFFF0000u, 0xFF808080u, 0xFF0F1318u, p.Bg, p.Accent })
                    {
                        var with = Theme.WithOwn(p, new Settings { OwnText = own });
                        double words = Least(with, with.Text), raised = Contrast(with.Text, with.Elevated), after = Least(with, with.Text2), small = Least(with, with.Muted);
                        if (Math.Min(words, raised) < 6.5 || after < 4.5 || small < 4.5 || after > words + 0.5 || small > after + 0.5 || with.Bg != p.Bg)
                            lost.Add($"{p.Name} with {own:X8}: {words:N1}, {after:N1}, {small:N1}");
                    }
                check(lost.Count == 0, $"words in a color of one's own can be read in every {side} look" + (lost.Count == 0 ? "" : " - not: " + string.Join("; ", lost)));
                uint kept = Settings.Current.OwnChartText;
                try
                {
                    double onBoxes = 21;
                    foreach (uint own in new[] { 0u, 0xFF000000u, 0xFFFFFFFFu, 0xFFFFD27Fu, 0xFF808080u })
                    {
                        Settings.Current.OwnChartText = own;
                        foreach (uint box in looks.SelectMany(p => p.Branches.Concat(FileTypes.All.Select(p.Of)).Concat(p.Ages)))
                        {
                            var ink = ((System.Windows.Media.SolidColorBrush)Theme.LettersOn(box)).Color;
                            onBoxes = Math.Min(onBoxes, Contrast(0xFF000000 | (uint)(ink.R << 16 | ink.G << 8 | ink.B), box));
                        }
                    }
                    check(onBoxes >= 3, $"the letters on every color of a chart stand at {onBoxes:N1} to 1 or more in every {side} look, in a color of one's own too");
                }
                finally { Settings.Current.OwnChartText = kept; }
                // what is not text but has to be found before it can be used: the thumb of a scroll bar and the
                // outline of a box to type in at 3 to 1 against whatever is behind them (the guidelines' measure for
                // the parts of a control); a row pointed at and a row picked seen as such, the text on a picked row
                // still as readable as text is anywhere
                var hidden = new List<string>();
                check(looks.All(p => FileTypes.All.All(c => Math.Min(Contrast(Theme.ItemInk(p, c), p.Card),
                        Contrast(Theme.PickedItemInk(p, c), Over(p.Selection, p.Card))) >= 3)),
                    $"The file icons remain visible on normal and selected {side} rows.");
                double leastThumb = 21, leastField = 21, leastSegment = 21, leastPointed = 21, leastPicked = 21;
                foreach (var p in looks)
                {
                    double thumb = Least(p, p.Thumb);
                    double field = new[] { p.Panel, p.SegHost, p.Card }.Min(fill => Contrast(p.FieldLine, fill));
                    // the chosen part of a segmented choice is found by its fill or the line round it at 3 to 1; or, as flat buttons have a deep
                    // blue under white words (never pale words on it), by the two together: a fill plainly of another color, and words
                    // that alone are white on it at 9 to 1
                    double segment = Math.Max(Contrast(p.SegOn, p.SegHost), Math.Min(Contrast(p.SegOnLine, p.SegOn), Contrast(p.SegOnLine, p.SegHost)));
                    double fill = Math.Min(Apart(p.SegOn, p.SegHost), Apart(p.SegOn, p.Card)), eyes = Eyes.Min(e => Math.Min(Apart(p.SegOn, p.SegHost, e), Apart(p.SegOn, p.Card, e)));
                    bool flat = !p.Light && p.SegOn == p.Selection && fill >= 12 && eyes >= 10 && Contrast(p.OnPick, p.SegOn) >= 9;
                    uint pointedRow = Over(p.Hover, p.Card), pickedRow = Over(p.Selection, p.Card);
                    double pointed = Contrast(pointedRow, p.Card), picked = Contrast(pickedRow, p.Card);
                    leastThumb = Math.Min(leastThumb, thumb);
                    leastField = Math.Min(leastField, field);
                    leastSegment = Math.Min(leastSegment, segment);
                    leastPointed = Math.Min(leastPointed, pointed);
                    leastPicked = Math.Min(leastPicked, picked);
                    if (thumb < 3) hidden.Add($"{p.Name}: the scroll bar's thumb {thumb:N1}");
                    if (field < 3) hidden.Add($"{p.Name}: the outline of a box to type in {field:N1}");
                    if (segment < 3 && !flat) hidden.Add($"{p.Name}: the selected segment {segment:N1}, {fill:N1} apart, {eyes:N1} to color-blind eyes");
                    if (!p.Edged && !p.Light)
                        foreach (uint plate in new[] { Theme.PlateOn(p, p.Card), Theme.PlateOn(p, p.Bar) })
                            if (!Plain(p.SegOn, plate) && Math.Min(Contrast(p.SegOnLine, p.SegOn), Contrast(p.SegOnLine, plate)) < 3)
                                hidden.Add($"{p.Name}: the selected segment against the other choices");
                    // (by its color as much as by its lightness, told from the page, from the gray of a bar and from what is chosen)
                    double page = new[] { p.Card, p.Bg, p.Panel, p.Bar }.Min(under => Apart(Over(p.Hover, under), under));
                    double bar = Apart(pointedRow, p.Track), chosen = Apart(pointedRow, pickedRow);
                    if (page < 5 || bar < 1.5 || chosen < 4) hidden.Add($"{p.Name}: a row pointed at ({p.Hover:X8}) is {page:N1} from the page, {bar:N1} from a gray bar and {chosen:N1} from a chosen row");
                    sb.AppendLine($"   {p.Name}: hover {p.Hover:X8}, from the page {page:N1}, a gray bar {bar:N1}, what is chosen {chosen:N1}; {pointed:N2} to 1, small words {Contrast(p.Muted, pointedRow):N1}");
                    if (pointed < 1.15) hidden.Add($"{p.Name}: a row pointed at {pointed:N2}");
                    if (picked < 1.3 || picked <= pointed) hidden.Add($"{p.Name}: a row picked {picked:N2}");
                    if (Contrast(p.OnPick, pickedRow) < 9) hidden.Add($"{p.Name}: text on a picked row {Contrast(p.OnPick, pickedRow):N1}");
                    if (Contrast(p.ThumbHover, p.Card) <= Contrast(p.Thumb, p.Card) || Contrast(p.ThumbDrag, p.Card) <= Contrast(p.ThumbHover, p.Card))
                        hidden.Add($"{p.Name}: the thumb does not stand out more when pointed at and when dragged");
                }
                check(hidden.Count == 0,
                    $"every {side} look shows what is to be found: a scroll bar's thumb at {leastThumb:N1} to 1 or more, the outline of a box to type in at {leastField:N1}, " +
                    $"the selected segment at {leastSegment:N1}, a row pointed at {leastPointed:N2} and a row picked {leastPicked:N2} against the card" + (hidden.Count == 0 ? "" : " - hard to see: " + string.Join("; ", hidden)));
                // The colors of files, ages and charts turn towards the look's own, also one somebody chose - and no two of them
                // may come near each other, to any eyes.  Ages and branches are told from their neighbours; what is good
                // from what is dangerous.
                var alike = new List<string>();
                double least = 99, leastEyes = 99, faint = 99;
                foreach (var p in looks.SelectMany(p => new[] { p }.Concat(UI.Views.SettingsView.AccentChoices.Select(c => Theme.WithOwn(p, new Settings { OwnAccent = c })))))
                {
                    void Tell(uint a, uint b, string what, double normal, double eyes)
                    {
                        double all = Apart(a, b), some = Eyes.Min(e => Apart(a, b, e));
                        (least, leastEyes) = (Math.Min(least, all), Math.Min(leastEyes, some));
                        if (all < normal || some < eyes) alike.Add($"{p.Name} ({p.Accent:X8}): {what} {all:N1}, {some:N1}");
                    }
                    foreach (var a in FileTypes.All)
                        foreach (var b in FileTypes.All.Where(b => b > a)) Tell(p.Of(a), p.Of(b), a + " and " + b, 9, 4.5);
                    for (int i = 1; i < p.Ages.Length; i++) Tell(p.Ages[i - 1], p.Ages[i], "ages " + i, 9, 6);
                    var branches = p.Branches;
                    for (int i = 0; i < branches.Length; i++) Tell(branches[i], branches[(i + 1) % branches.Length], "branches " + i, 14, 8);
                    Tell(p.Success, p.Danger, "good and danger", 15, 7);
                    faint = Math.Min(faint, ShareBars.Tones(p, full: false).Min(tone => Theme.Contrast(p.Text2, tone)));
                    Tell(p.DangerText, p.Success, "the words for good and danger", 15, 7);
                }
                check(alike.Count == 0, $"no two colors of files, ages and charts are taken for each other in any {side} look, with an accent of one's own too: at least {least:N1} apart, {leastEyes:N1} to color-blind eyes" +
                    (alike.Count == 0 ? "" : " - too near: " + string.Join("; ", alike)));
                // the color-blind mode: all of it twice as far apart, and each sign from the two others
                var same = new List<string>();
                double leastSafe = 99, leastWords = 21;
                foreach (var p in looks.Select(p => Theme.WithOwn(p, new Settings { ColorBlind = true })))
                {
                    void Tell(uint a, uint b, string what, double eyes)
                    {
                        double some = Math.Min(Apart(a, b), Eyes.Min(e => Apart(a, b, e)));
                        leastSafe = Math.Min(leastSafe, some);
                        if (some < eyes) same.Add($"{p.Name}: {what} {some:N1}");
                    }
                    foreach (var a in FileTypes.All)
                        foreach (var b in FileTypes.All.Where(b => b > a)) Tell(p.Of(a), p.Of(b), a + " and " + b, 10);
                    for (int i = 1; i < p.Ages.Length; i++) Tell(p.Ages[i - 1], p.Ages[i], "ages " + i, 10);
                    for (int i = 0; i < p.Branches.Length; i++) Tell(p.Branches[i], p.Branches[(i + 1) % p.Branches.Length], "branches " + i, 10);
                    Tell(p.Success, p.DangerText, "good and danger", 9);
                    Tell(p.Success, p.Warning, "good and careful", 9);
                    Tell(p.Warning, p.DangerText, "careful and danger", 9);
                    Tell(p.DiffAdd, p.DiffGone, "added and removed", 9);
                    leastWords = Math.Min(leastWords, new[] { OnTint(p, p.Success, p.SuccessSoft), OnTint(p, p.Warning, p.WarningSoft), OnTint(p, p.DangerText, p.DangerSoft),
                        Contrast(p.DiffAddText, p.DiffAdd), Contrast(p.DiffGoneText, p.DiffGone) }.Min());
                }
                check(same.Count == 0 && leastWords >= 4.4, $"in the color-blind mode files, charts and signs are at least {leastSafe:N1} apart to every eye in every {side} look, and the words in them stand at {leastWords:N1} to 1 or more" +
                    (same.Count == 0 ? "" : " - too near: " + string.Join("; ", same)));
                check(faint >= 4.5, $"the words of a row stay readable on the bars by size and by age in every {side} look: {faint:N1} to 1 or more");
                // what a pattern found (Search's matches, a regular expression's groups): the text on each mark as
                // readable as the defaults' text anywhere (7 to 1); each mark plain to see on a card; the groups' lines
                // under their letters far apart from each other and seen as a line (3 to 1, the guidelines' measure
                // for lines and shapes)
                var dull = new List<string>();
                double leastText = 21, leastLine = 21, closest = 999;
                foreach (var p in looks)
                {
                    var (tints, lines) = Theme.MarkColours(p);
                    foreach (uint tint in tints)
                    {
                        uint on = Over(tint, p.Card);
                        leastText = Math.Min(leastText, Contrast(p.Text, on));
                        if (Distance(on, p.Card) < 40) dull.Add(p.Name + ": a mark hardly differs from the card");
                    }
                    for (int i = 0; i < lines.Length; i++)
                    {
                        leastLine = Math.Min(leastLine, Contrast(lines[i], p.Card));
                        for (int j = i + 1; j < lines.Length; j++) closest = Math.Min(closest, Distance(lines[i], lines[j]));
                    }
                    if (tints.Length != 5 || lines.Length != 4 || tints.Distinct().Count() != 5) dull.Add(p.Name + ": not the match and four groups, each its own");
                }
                check(dull.Count == 0 && leastText >= 7 && leastLine >= 3 && closest >= 60,
                    $"every {side} look marks what a search found readably: text on a mark at {leastText:N1} to 1 or more, the groups' lines {leastLine:N1} to 1 against a card and at least {closest:N0} apart" +
                    (dull.Count == 0 ? "" : " - " + string.Join("; ", dull)));
                // the first: the stricter measure (7 to 1) for every text colour, the small grey captions too - and no
                // other look of its side has clearer small text, but for the one on pure black (which is there for
                // those who want the most contrast, and glares for many others)
                var first = looks[0];
                double text = Least(first, first.Text), second = Least(first, first.Text2), grey = Least(first, first.Muted);
                double greyPicked = Contrast(first.OnPickSoft, Over(first.Selection, first.Card));
                check(text >= 13 && second >= 7 && grey >= 7 && Contrast(first.Muted, first.Elevated) >= 5.5 && greyPicked >= 4.5,
                    $"{first.Name}, the {side} look the app starts with, is easy to read: text {text:N1}, second text {second:N1}, small gray text {grey:N1} to 1 ({greyPicked:N1} on a picked row)");
                var better = looks.Skip(1).Where(p => Least(p, p.Muted) > grey && p.Bg != 0xFF000000).Select(p => p.Name).ToList();
                var was = looks.First(p => p.Name == (light ? "Sand and foam" : "Deep tide"));
                check(better.Count == 0 && grey > Least(was, was.Muted) + 1,
                    $"its small gray text is clearer than that of {was.Name}, the look the app had ({grey:N1} against {Least(was, was.Muted):N1})" +
                    (better.Count == 0 ? "" : " - but clearer still in " + string.Join(", ", better)));
                check(ReferenceEquals(Theme.Find(light, ""), first) && ReferenceEquals(Theme.Find(light, "no such look"), first) &&
                      ReferenceEquals(Theme.Find(light, looks[1].Name.ToUpperInvariant()), looks[1]),
                    $"no choice, or a name that is none of them, is {first.Name}; a name is found whatever its letter case");
            }

            var near = new List<string>();
            foreach (var theme in new[] { ChartTheme.Rainbow, ChartTheme.Vivid, ChartTheme.Aurora, ChartTheme.Meadow, ChartTheme.Autumn, ChartTheme.Sandstone, ChartTheme.Pastel, ChartTheme.Slate, ChartTheme.Contrast })
            {
                uint[] colors = new Settings().Treemap.ColoursOf(theme);
                double all = theme == ChartTheme.Contrast ? 16 : 9, blind = theme == ChartTheme.Contrast ? 10 : 4.5;
                if (colors.Length != 12) near.Add(theme + ": " + colors.Length + " colors");
                foreach (uint a in colors)
                    foreach (uint b in colors.Where(b => b > a))
                        if (Apart(a, b) < all || Eyes.Min(e => Apart(a, b, e)) < blind) near.Add($"{theme}: {a:X8} and {b:X8} {Apart(a, b):N1}, {Eyes.Min(e => Apart(a, b, e)):N1}");
            }
            check(near.Count == 0, "no two of the twelve colors of a chart's set are taken for each other, by color-blind eyes neither" + (near.Count == 0 ? "" : " - too near: " + string.Join("; ", near)));

            // the choice is kept: written to the settings and read back, each side by itself
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, "settings.ini");
            File.WriteAllText(file, "Theme=Light\r\nThemeChosen=True\r\n");
            var before = Settings.Read(file);
            check(before.Icons == IconTheme.SpaceTide && before.SidebarIcons == SidebarColors.Neutral,
                "existing settings keep the SpaceTide icons and neutral sidebar");
            File.AppendAllText(file, "IconTheme=Unknown\r\nSidebarIcons=42\r\n");
            var unknown = Settings.Read(file);
            check(unknown.Icons == IconTheme.SpaceTide && unknown.SidebarIcons == SidebarColors.Neutral,
                "unknown icon presets and colors fall back to the default style");
            string oldData = Environment.GetEnvironmentVariable("SPACETIDE_DATA");
            var s = Settings.Current;
            string wasDark = s.DarkTheme, wasLight = s.LightTheme;
            bool wasClassic = s.ClassicLayout, wasChosen = s.ThemeChosen;
            var wasMode = s.Theme;
            var wasIcons = s.Icons;
            var wasSidebar = s.SidebarIcons;
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", dir);
            try
            {
                s.ThemeChosen = true;
                s.Theme = ThemeMode.Classic;
                s.ClassicLayout = false;
                s.Icons = IconTheme.Outline;
                s.SidebarIcons = SidebarColors.Multicolor;
                s.Save();
                var themed = Settings.Read(file);
                check(themed.Icons == IconTheme.Outline && themed.SidebarIcons == SidebarColors.Multicolor,
                    "the icon preset and sidebar colors are saved independently");
                check(themed.Theme == ThemeMode.Classic && themed.UseClassicLayout && !themed.ClassicLayout,
                    "Classic is remembered without changing the layout choice for other themes");
                s.Theme = ThemeMode.Light;
                s.ClassicLayout = true;
                s.DarkTheme = "Midnight";
                s.LightTheme = "Sepia";
                s.Icons = IconTheme.Pixel;
                s.SidebarIcons = SidebarColors.Accent;
                s.Save();
                var back = Settings.Read(file);
                check(back.Icons == IconTheme.Pixel && back.SidebarIcons == SidebarColors.Accent,
                    "switching the icon preset and color survives reopening");
                check(!before.ClassicLayout && back.ClassicLayout, "Classic layout is off for old settings and saved independently of the palettes");
                check(before.DarkTheme == "" && before.LightTheme == "" && back.DarkTheme == "Midnight" && back.LightTheme == "Sepia" &&
                      Theme.DarkName == "Midnight" && Theme.LightName == "Sepia",
                    "settings from before there were looks to choose have none chosen; a dark and a light one, chosen, are saved and read back");
            }
            finally
            {
                s.Theme = wasMode;
                s.Icons = wasIcons;
                s.SidebarIcons = wasSidebar;
                s.ThemeChosen = wasChosen;
                s.ClassicLayout = wasClassic;
                s.DarkTheme = wasDark;
                s.LightTheme = wasLight;
                s.Save();
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", oldData);
            }
        }
    }
}
