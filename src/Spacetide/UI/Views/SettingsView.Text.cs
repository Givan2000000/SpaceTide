using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        /// <summary>Text and size: how large everything is, the font, how its letters are drawn, and their colors.</summary>
        void AddText(Panel page)
        {
            page.Children.Add(Section("Size",
                Row("Interface size", null,
                    Choice("uiscale", S.UiScale, v =>
                    {
                        S.UiScale = v;
                        _main.ApplyScale();
                    }, (Words.Get("Automatic"), UiScaleMode.Auto), (Words.Get("Compact"), UiScaleMode.Compact), (Words.Get("Normal"), UiScaleMode.Normal), (Words.Get("Large"), UiScaleMode.Large))),
                Row("Zoom", "Or hold Ctrl and turn the mouse wheel.",
                    ZoomControl())));
            page.Children.Add(Section("Text",
                Row("Font", null, FontChoice()),
                Row("Sharpness", null,
                    Choice("letters", S.LetterEdges, v =>
                    {
                        S.LetterEdges = v;
                        _main.ApplyScale();
                        LettersChanged();
                    }, (Words.Get("Automatic"), LetterEdges.Automatic), (Words.Get("Sharp"), LetterEdges.Sharp), (Words.Get("Smooth"), LetterEdges.Smooth)))));
            page.Children.Add(Section("Text colors",
                Row("Text in the window", null,
                    OneColor("text", "Automatic", () => S.OwnText, v => S.OwnText = v, Theme.Look.Text)),
                Row("Text on charts", null,
                    OneColor("charttext", "Automatic", () => S.OwnChartText, v => S.OwnChartText = v, 0xFF000000))));
        }

        /// <summary>A few that are easy to read, each written in itself.</summary>
        FrameworkElement FontChoice()
        {
            var choice = Choice("font", S.Font, name =>
            {
                S.Font = name;
                Reading.SetFont(name);
                LettersChanged();
            }, Reading.Fonts.Select(name => (name.Length == 0 ? Reading.UsualFont : name, name)).ToArray());
            foreach (RadioButton font in ((Panel)((Border)choice).Child).Children) font.FontFamily = new FontFamily((string)font.Content);
            return choice;
        }

        /// <summary>The color SpaceTide chooses, or one of your own, which stands beside the choice while it is in use.</summary>
        FrameworkElement OneColor(string group, string automatic, Func<uint> get, Action<uint> set, uint first)
        {
            void Use(uint color)
            {
                set(color);
                S.Save();
                if (Theme.Apply(S.Theme) || group == "charttext") _main.Recolor();
                Dispatcher.BeginInvoke(new Action(Rebuild));
            }
            var choice = Choice(group, get() != 0, own => Use(own ? first : 0), (Words.Get(automatic), false), (Words.Get("One color"), true));
            return get() == 0 ? choice : Pair(ColourButton(Words.Get("One color"), get, "Text", Use), choice);
        }

        /// <summary>Texts take other room now: every page measures its columns and draws its charts again.</summary>
        void LettersChanged()
        {
            Core.Region.TextsChanged();
            _main.FormatsChanged();
            RefreshPreview();
        }
    }
}
