using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;

namespace Spacetide.UI.Views
{
    // How much of the action log is kept.
    public sealed partial class SettingsView
    {
        enum TransferUnit { All, Runs, MiB }

        FrameworkElement TransferHistoryOptions()
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            var amount = new TextBox { Width = 82, Margin = V.Space(left: 6), TextAlignment = TextAlignment.Center };
            System.Windows.Automation.AutomationProperties.SetAutomationId(amount, "settings-transfer-amount");
            System.Windows.Automation.AutomationProperties.SetName(amount, Words.Get("Transfer history limit"));
            amount.ToolTip = Words.Get("Enter a positive whole number.");
            TransferUnit unit = Selected();
            bool restoring = false;
            Button apply = null;
            Border choices = null;
            apply = V.Button(Words.Get("Apply"), (s, e) => SaveLimit(), "Quiet");
            apply.Margin = V.Space(left: 4);
            choices = V.Segments("settings-transfer-limit", unit, Choose,
                (Words.Get("All runs"), TransferUnit.All), (Words.Get("Run count"), TransferUnit.Runs), (Words.Get("Size (MiB)"), TransferUnit.MiB));
            panel.Children.Add(choices);
            panel.Children.Add(amount);
            panel.Children.Add(apply);
            amount.TextChanged += (s, e) => ValidateAmount();
            amount.KeyDown += (s, e) =>
            {
                if (e.Key != System.Windows.Input.Key.Enter) return;
                e.Handled = true;
                if (apply.IsEnabled) SaveLimit();
            };
            Restore();
            return panel;

            TransferUnit Selected() => S.TransferHistoryLimit.Value == 0 ? TransferUnit.All :
                S.TransferHistoryLimit.BySize ? TransferUnit.MiB : TransferUnit.Runs;

            void Restore()
            {
                restoring = true;
                unit = Selected();
                ((RadioButton)((StackPanel)choices.Child).Children[(int)unit]).IsChecked = true;
                ShowAmount();
                restoring = false;
            }

            void ShowAmount()
            {
                amount.Visibility = apply.Visibility = unit == TransferUnit.All ? Visibility.Collapsed : Visibility.Visible;
                amount.Text = unit == Selected() ? S.TransferHistoryLimit.Value.ToString() :
                    unit == TransferUnit.MiB ? "10" : "1000";
                ValidateAmount();
            }

            void Choose(TransferUnit next)
            {
                if (restoring) return;
                unit = next;
                ShowAmount();
                if (unit == TransferUnit.All) SaveLimit();
                else { amount.Focus(); amount.SelectAll(); }
            }

            int Amount() => unit == TransferUnit.All ? 0 :
                int.TryParse(amount.Text.Trim(), out int count) && count > 0 ? count : -1;

            void ValidateAmount() => apply.IsEnabled = Amount() > 0 &&
                (unit != Selected() || Amount() != S.TransferHistoryLimit.Value);

            async void SaveLimit()
            {
                int count = Amount();
                if (count < 0 || (count == S.TransferHistoryLimit.Value && unit == Selected())) return;
                var before = S.TransferHistoryLimit;
                var limit = new CopyHistory.Limit(count, unit == TransferUnit.MiB);
                if (count > 0 && (before.Value == 0 || before.BySize != limit.BySize || count < before.Value))
                {
                    string keep = limit.BySize ? string.Format(Words.Get("Keep the newest complete transfers that fit in {0} MiB."), count.ToString("N0")) :
                        count == 1 ? Words.Get("Keep only the newest transfer.") :
                        string.Format(Words.Get("Keep the newest {0} transfers."), count.ToString("N0"));
                    if (!Dialogs.Confirm(Window.GetWindow(this), Words.Get("Limit transfer history?"),
                        keep + " " + Words.Get("Older entries will be removed permanently. Files and Undo records stay unchanged."),
                        Words.Get("Apply limit"), danger: true))
                    {
                        Restore();
                        return;
                    }
                }
                S.TransferHistoryLimit = limit;
                if (!S.TrySave())
                {
                    S.TransferHistoryLimit = before;
                    S.Apply();
                    Restore();
                    _main.Toast(Words.Get("Could not save the transfer history limit."), kind: NoteKind.Problem);
                    return;
                }
                ValidateAmount();
                if (count == 0) return;
                panel.IsEnabled = false;
                try
                {
                    if (!await Task.Run(CopyHistory.Trim))
                        _main.Toast(Words.Get("The transfer log could not be trimmed yet."), kind: NoteKind.Problem);
                }
                finally { panel.IsEnabled = true; }
            }
        }

        async void SetUndoHistoryLimit(int limit)
        {
            int before = S.UndoHistoryLimit;
            if (limit != 0 && (before == 0 || limit < before) &&
                !Dialogs.Confirm(Window.GetWindow(this), Words.Get("Keep fewer Undo records?"),
                    string.Format(Words.Get("Keep the newest {0} Undo records. Older Undo actions will be removed. Files and transfer history stay unchanged."),
                        limit.ToString("N0")), Words.Get("Keep fewer runs"), danger: true))
            {
                _ = Dispatcher.BeginInvoke(new Action(Build));
                return;
            }
            S.UndoHistoryLimit = limit;
            if (!S.TrySave())
            {
                S.UndoHistoryLimit = before;
                S.Apply();
                _ = Dispatcher.BeginInvoke(new Action(Build));
                _main.Toast(Words.Get("Could not save the Undo history limit."), kind: NoteKind.Problem);
                return;
            }
            using var indicator = Loading.Begin(this, Words.Get("Updating undo history"), delayBar: true);
            if (!await Task.Run(OrganizeRun.TrimHistory))
                _main.Toast(Words.Get("Some older history records could not be removed yet"), kind: NoteKind.Problem);
        }
    }
}
