using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Spacetide.Core.Copy;
using Spacetide.Core.Organize;

namespace Spacetide.UI.Views
{
    // How much of the action log is kept.
    public sealed partial class SettingsView
    {
        enum LimitUnit { All, Runs, MiB }

        /// <summary>One of the two histories a limit can be set for, and its words.</summary>
        sealed class Kept
        {
            internal string Id, Name, Question, Answer, NotSaved, NotTrimmed;
            internal int Runs, Size;   // what is offered first
            internal Func<CopyHistory.Limit> Get;
            internal Action<CopyHistory.Limit> Set;
            /// <summary>What a smaller limit means, in one or two sentences.</summary>
            internal Func<CopyHistory.Limit, string> Means;
            internal Func<bool> Trim;
        }

        FrameworkElement TransferHistoryOptions() => HistoryOptions(new Kept
        {
            Id = "settings-transfer",
            Name = Words.Get("Transfer history limit"),
            Runs = 1000,
            Size = 10,
            Get = () => S.TransferHistoryLimit,
            Set = limit => S.TransferHistoryLimit = limit,
            Question = Words.Get("Limit transfer history?"),
            Answer = Words.Get("Apply limit"),
            Means = limit => (limit.BySize ? string.Format(Words.Get("Keep the newest complete transfers that fit in {0} MB."), limit.Value.ToString("N0")) :
                limit.Value == 1 ? Words.Get("Keep only the newest transfer.") :
                string.Format(Words.Get("Keep the newest {0} transfers."), limit.Value.ToString("N0"))) +
                " " + Words.Get("Older entries will be removed permanently. Files and Undo records stay unchanged."),
            NotSaved = Words.Get("Could not save the transfer history limit."),
            NotTrimmed = Words.Get("The transfer log could not be trimmed yet."),
            Trim = CopyHistory.Trim,
        });

        FrameworkElement UndoHistoryOptions() => HistoryOptions(new Kept
        {
            Id = "settings-undo",
            Name = Words.Get("Undo history"),
            Runs = 1000,
            Size = 100,
            Get = () => S.UndoHistoryLimit,
            Set = limit => S.UndoHistoryLimit = limit,
            Question = Words.Get("Keep fewer Undo records?"),
            Answer = Words.Get("Keep fewer records"),
            Means = limit => limit.BySize ? string.Format(Words.Get("Keep the newest Undo records that fit in {0} MB. Older Undo actions will be removed. Files and transfer history stay unchanged."), limit.Value.ToString("N0")) :
                limit.Value == 1 ? Words.Get("Keep only the newest Undo record. Older Undo actions will be removed. Files and transfer history stay unchanged.") :
                string.Format(Words.Get("Keep the newest {0} Undo records. Older Undo actions will be removed. Files and transfer history stay unchanged."), limit.Value.ToString("N0")),
            NotSaved = Words.Get("Could not save the Undo history limit."),
            NotTrimmed = Words.Get("Some older history records could not be removed yet"),
            Trim = OrganizeRun.TrimHistory,
        });

        FrameworkElement HistoryOptions(Kept kept)
        {
            var panel = new StackPanel { Orientation = Orientation.Horizontal };
            var amount = new TextBox { Width = 82, Margin = V.Space(left: 6), TextAlignment = TextAlignment.Center };
            AutomationProperties.SetAutomationId(amount, kept.Id + "-amount");
            AutomationProperties.SetName(amount, kept.Name);
            amount.ToolTip = Words.Get("Enter a positive whole number.");
            LimitUnit unit = Selected();
            bool restoring = false;
            Button apply = null;
            Border choices = null;
            apply = V.Button(Words.Get("Apply"), (s, e) => SaveLimit(), "Quiet");
            apply.Margin = V.Space(left: 4);
            choices = V.Segments(kept.Id + "-limit", unit, Choose,
                (Words.Get("All runs"), LimitUnit.All), (Words.Get("Run count"), LimitUnit.Runs), (Words.Get("Size (MB)"), LimitUnit.MiB));
            panel.Children.Add(choices);
            panel.Children.Add(amount);
            panel.Children.Add(apply);
            amount.TextChanged += (s, e) => ValidateAmount();
            amount.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                if (apply.IsEnabled) SaveLimit();
            };
            Restore();
            return panel;

            LimitUnit Selected() => kept.Get().Value == 0 ? LimitUnit.All : kept.Get().BySize ? LimitUnit.MiB : LimitUnit.Runs;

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
                // Keep the choices under the pointer when the amount and Apply appear.
                amount.Visibility = apply.Visibility = unit == LimitUnit.All ? Visibility.Hidden : Visibility.Visible;
                amount.Text = (unit == Selected() ? kept.Get().Value : unit == LimitUnit.MiB ? kept.Size : kept.Runs).ToString();
                ValidateAmount();
            }

            void Choose(LimitUnit next)
            {
                if (restoring) return;
                unit = next;
                ShowAmount();
                if (unit == LimitUnit.All) SaveLimit();
                else { amount.Focus(); amount.SelectAll(); }
            }

            int Amount() => unit == LimitUnit.All ? 0 :
                int.TryParse(amount.Text.Trim(), out int count) && count > 0 ? count : -1;

            void ValidateAmount() => apply.IsEnabled = Amount() > 0 && (unit != Selected() || Amount() != kept.Get().Value);

            async void SaveLimit()
            {
                int count = Amount();
                var before = kept.Get();
                if (count < 0 || (count == before.Value && unit == Selected())) return;
                var limit = new CopyHistory.Limit(count, unit == LimitUnit.MiB);
                if (count > 0 && (before.Value == 0 || before.BySize != limit.BySize || count < before.Value) &&
                    !Dialogs.Confirm(Window.GetWindow(this), kept.Question, kept.Means(limit), kept.Answer, danger: true))
                {
                    Restore();
                    return;
                }
                kept.Set(limit);
                if (!S.TrySave())
                {
                    kept.Set(before);
                    S.Apply();
                    Restore();
                    _main.Toast(kept.NotSaved, kind: NoteKind.Failure);
                    return;
                }
                ValidateAmount();
                if (count == 0) return;
                panel.IsEnabled = false;
                try
                {
                    if (!await Task.Run(kept.Trim)) _main.Toast(kept.NotTrimmed, kind: NoteKind.Problem);
                }
                finally { panel.IsEnabled = true; }
                ShowHistoryUse();
            }
        }

        /// <summary>What the two histories take, beside their limits.</summary>
        async void ShowHistoryUse()
        {
            var (undo, transfers) = (_undoUse, _transferUse);
            if (undo == null || _main.IsClosed) return;
            var (records, log) = await Task.Run(() => (OrganizeRun.HistoryBytes(), CopyHistory.Bytes()));
            undo.Text = records == 0 ? Words.Get("None") : Core.Format.Bytes(records);
            transfers.Text = log == 0 ? Words.Get("None") : Core.Format.Bytes(log);
        }
    }
}
