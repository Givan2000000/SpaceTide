using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    /// <summary>The time one bar stands for.</summary>
    internal enum TideBars { Auto, Hour, Day, Week, Month }

    /// <summary>What the height of the chart is: what is in sight, from nothing up to it, or all the drive has room for.</summary>
    internal enum TideScale { Sight, Zero, Drive }

    /// <summary>One thing the size over time can be set to, for its menu and for its page in Settings.</summary>
    internal sealed class TideOption
    {
        internal string Key, Name, About;
        internal (string Label, int Value)[] Values;   // none: it is on or off
        internal Func<int> Get;
        internal Action<int> Put;

        internal bool On => Get() != 0;

        /// <summary>Sets it, keeps it and has the chart drawn again.</summary>
        internal void Choose(int value)
        {
            if (Get() == value) return;
            Put(value);
            Settings.Current.Save();
            TideLook.Tell();
        }

        internal bool Takes(int value) => Values == null ? value is 0 or 1 : Values.Any(one => one.Value == value);
    }

    // How the size over time is drawn.  Each of its forms has settings of its own, as it has colors of its own (PageCharts).
    internal sealed class TideLook
    {
        internal int Folders = 6;
        internal bool Labels = true, Shorten = true, Largest = true, Ahead = true, Dots = true, Fill = true;
        internal TideBars Bars;
        internal TideScale Scale;

        internal static event Action Changed;
        internal static void Tell() => Changed?.Invoke();

        internal static readonly (string Name, TideShape Shape)[] Shapes = { ("Bars", TideShape.Changes), ("Layers", TideShape.Layers), ("Line", TideShape.Line) };

        /// <summary>The form the chart has, kept with the parts of its page.</summary>
        internal static TideShape Shape
        {
            get => ColumnFit.Load("panes").TryGetValue("changes.shape", out double kept) && Shapes.Any(one => (int)one.Shape == (int)kept - 100) ? (TideShape)((int)kept - 100) : TideShape.Changes;
            set
            {
                if (Shape == value) return;
                var kept = ColumnFit.Load("panes");
                kept["changes.shape"] = 100 + (int)value;
                ColumnFit.Save("panes", kept);
                Tell();
            }
        }

        internal IEnumerable<TideOption> Options(TideShape shape)
        {
            TideOption Pick(string key, string name, string about, Func<int> get, Action<int> put, params (string, int)[] values) =>
                new TideOption { Key = key, Name = name, About = about, Get = get, Put = put, Values = values };
            TideOption Switch(string key, string name, string about, Func<bool> get, Action<bool> put) =>
                new TideOption { Key = key, Name = name, About = about, Get = () => get() ? 1 : 0, Put = value => put(value != 0) };

            bool bars = shape == TideShape.Changes, line = shape == TideShape.Line;
            if (!line) yield return Pick("Folders", "Folders to show", null, () => Folders, value => Folders = value, ("3", 3), ("6", 6), ("10", 10));
            if (bars)
                yield return Pick("Bars", "One bar for each", null, () => (int)Bars, value => Bars = (TideBars)value,
                    ("Automatic", (int)TideBars.Auto), ("Hour", (int)TideBars.Hour), ("Day", (int)TideBars.Day), ("Week", (int)TideBars.Week), ("Month", (int)TideBars.Month));
            else if (line)
                yield return Pick("Scale", "Height", null, () => (int)Scale, value => Scale = (TideScale)value,
                    ("Changes", (int)TideScale.Sight), ("From zero", (int)TideScale.Zero), ("Whole drive", (int)TideScale.Drive));
            else
                yield return Pick("Scale", "Height", null, () => (int)Scale, value => Scale = (TideScale)value,
                    ("Used space", (int)TideScale.Sight), ("Whole drive", (int)TideScale.Drive));
            if (!line) yield return Switch("Labels", "Show labels", null, () => Labels, value => Labels = value);
            if (bars)
            {
                yield return Switch("Shorten", "Shorten very long bars", "Keeps small changes in sight. An arrow marks the shortened bar.", () => Shorten, value => Shorten = value);
                yield break;
            }
            if (line) yield return Switch("Fill", "Fill under the line", null, () => Fill, value => Fill = value);
            yield return Switch("Largest", "Name the largest changes", null, () => Largest, value => Largest = value);
            yield return Switch("Ahead", "Show when the drive will be full", "Continues the line at the rate the drive has been filling up.", () => Ahead, value => Ahead = value);
            yield return Switch("Dots", "A dot for each scan", null, () => Dots, value => Dots = value);
        }
    }

    public sealed partial class Settings
    {
        readonly TideLook[] _tide = { new TideLook(), new TideLook(), new TideLook() };

        internal TideLook Tide(TideShape shape) => _tide[(int)shape];

        const string TideKey = "SizeOverTime.";

        void ReadTide(Dictionary<string, string> map)
        {
            foreach (var (_, shape) in TideLook.Shapes)
                foreach (var option in Tide(shape).Options(shape))
                    if (map.TryGetValue(TideKey + shape + "." + option.Key, out string text) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && option.Takes(value))
                        option.Put(value);
        }

        void WriteTide(Action<string, object> write)
        {
            foreach (var (_, shape) in TideLook.Shapes)
            {
                var usual = new TideLook().Options(shape).ToDictionary(option => option.Key, option => option.Get());
                foreach (var option in Tide(shape).Options(shape))
                    if (option.Get() != usual[option.Key]) write(TideKey + shape + "." + option.Key, option.Get());
            }
        }
    }
}
