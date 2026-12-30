using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.Core.Drives;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>Windows' own reports about checking a volume (chkdsk), the latest one first.</summary>
    internal static class CheckDialog
    {
        internal static void Show(MainWindow main, char letter, List<VolumeCheck> checks)
        {
            var window = Dialogs.NewWindow(Window.GetWindow(main), string.Format(Words.Get("Checks of {0}:"), letter));
            var shown = checks[0];
            var text = new TextBox
            {
                IsReadOnly = true, AcceptsReturn = true, FontFamily = new FontFamily("Consolas"), FontSize = 12.5, FlowDirection = FlowDirection.LeftToRight, Height = 340, Text = shown.Text,
                VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Padding = V.Space(10, 8, 10, 8),
            };
            System.Windows.Automation.AutomationProperties.SetName(text, window.Title);
            var picker = Picker.Of(Words.Get("Check"), "volume-check", shown, check => { shown = check; text.Text = check.Text; text.ScrollToHome(); },
                checks.Select(check => (Format.Moment(check.When) + (Ending(check) is string ending ? "  " + ending : ""), check)).ToArray());
            picker.Margin = V.Space(bottom: 12);
            var copy = V.Button(Words.Get("Copy"), (s, e) => { if (Actions.CopyText(shown.Text, main)) main.Toast(Words.Get("Report copied."), kind: NoteKind.Done); }, icon: "IcCopy");
            var close = V.Button(Words.Get("Close"), (s, e) => window.Close(), "Primary");
            close.IsCancel = close.IsDefault = true;
            Dialogs.Fill(window, 620, new UIElement[] { picker, text }, new[] { copy, close });
            Dialogs.ShowModal(window);
        }

        internal static string Ending(VolumeCheck check) => check.Result switch
        {
            CheckResult.Fine => Words.Get("no problems"),
            CheckResult.Repaired => Words.Get("errors repaired"),
            CheckResult.Problems => Words.Get("problems found"),
            CheckResult.NotRepaired => Words.Get("could not be repaired"),
            _ => null,
        };
    }
}
