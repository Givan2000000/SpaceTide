using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        /// <summary>Which form the chart has and what that form shows; its colors are with those of all other charts.</summary>
        void AddChanges(Panel page)
        {
            var shape = TideLook.Shape;
            var rows = new List<FrameworkElement>
            {
                Row("Chart", null, Picker.Of("", "settings-changes-chart", shape, value =>
                {
                    TideLook.Shape = value;
                    Build();
                }, TideLook.Shapes.Select(one => (Words.Get(one.Name), one.Shape)).ToArray())),
            };
            rows.AddRange(S.Tide(shape).Options(shape).Select(option => Row(option.Name, option.About, option.Values == null
                ? Toggle(option.On, on => option.Choose(on ? 1 : 0))
                : Choice("tide-" + option.Key, option.Get(), option.Choose, option.Values.Select(one => (Words.Get(one.Label), one.Value)).ToArray()))));
            rows.Add(ColorsLead(PageCharts.Of(shape)));
            page.Children.Add(Section("Size over time", rows.ToArray()));
            page.Children.Add(Section("Scheduled scans",
                Leads("Scan automatically", GrowthView.Often(S.Schedule), () => ShowCategory("schedule")),
                Leads("Scan history", Words.Get(S.KeepHistory ? "On" : "Off"), () => ShowCategory("data"))));
        }

        /// <summary>From the settings of a page to the colors of its chart, which says where they come from.</summary>
        FrameworkElement ColorsLead(ChartKind kind) => Leads("Chart colors", ColorSource(kind), () => EditChart(kind));

        /// <summary>What is set in another section: how it is set now, and the way there.</summary>
        static SettingRow Leads(string name, string says, Action there)
        {
            var row = new SettingRow(name, null, V.Button(Words.Get("Change…"), (s, e) => there()), wide: false, says: says);
            AutomationProperties.SetName(row.Control, Words.Get("Change…") + " " + row.TitleText);
            AutomationProperties.SetHelpText(row.Control, row.AboutText);
            return row;
        }
    }
}
