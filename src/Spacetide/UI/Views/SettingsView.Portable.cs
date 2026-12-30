using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        const string Preferences = "Portable preferences";
        const string ImportHistory = "Import scan history";
        const string TransferDetails = "Copies your language, colors, charts and layout from one PC to another.";
        const string HistoryDetails = "Adds scans from an older Data folder. The scans you already have are kept.";
        const string PortableWarning = "SpaceTide cannot save portable preferences here. Use Export in Settings to save a copy in a writable folder.";
        const string PasteOff = "Pasting with SpaceTide in File Explorer is off on this PC. Turn it on separately in Settings → File Explorer.";

        internal static void CheckPortable(MainWindow main, string first, bool showNotice)
        {
            // A local acknowledgement never travels in the ZIP. Opening its preferences on a second
            // computer must not silently opt that account in or display a switch copied from the first.
            void Warn() => main.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!main.IsClosed && main.IsVisible) main.Toast(Words.Get(PortableWarning), kind: NoteKind.Problem);
            }));
            Settings.PortableWriteFailed += Warn;
            main.Closed += (s, e) => Settings.PortableWriteFailed -= Warn;
            main.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (main.IsClosed || !main.IsVisible) return;
                if (S.PortableUnavailable) Warn();
                if (first != null && !S.PortableUnavailable &&
                    !first.Equals(AppData.PortablePreferences, StringComparison.OrdinalIgnoreCase))
                    OfferPreferences(main, first);
                else if (showNotice && ExplorerPaste.Status == PasteMode.System)
                    PasteNotice(main, Words.Get(TransferDetails));
                if (!S.PortableNoticeSeen && !main.IsClosed)
                {
                    S.PortableNoticeSeen = true;
                    S.Save();
                }
            }));
        }

        void ExportPreferences()
        {
            var dialog = new SaveFileDialog
            {
                Title = Words.Get(Preferences), FileName = AppData.PreferencesFile,
                DefaultExt = ".ini", Filter = Words.Get(Preferences) + " (*.ini)|*.ini"
            };
            string program = AppDomain.CurrentDomain.BaseDirectory;
            if (File.Exists(Path.Combine(program, AppData.PortableMarker))) dialog.InitialDirectory = program;
            if (dialog.ShowDialog(_main) != true) return;
            try
            {
                S.ExportPreferences(dialog.FileName);
                _main.Toast(Words.Get("Preferences exported"), kind: NoteKind.Done);
            }
            catch (Exception ex) { Dialogs.Error(_main, Words.Get("Could not save settings"), ex.Message); }
        }

        void ImportPreferences()
        {
            var dialog = new OpenFileDialog
            {
                Title = Words.Get(Preferences), DereferenceLinks = false,
                Filter = Words.Get(Preferences) + " (*.ini)|*.ini"
            };
            if (AppData.Portable is string folder) dialog.InitialDirectory = folder;
            if (dialog.ShowDialog(_main) == true) OfferPreferences(_main, dialog.FileName);
        }

        FrameworkElement PreferencesRow() => Row(Preferences, S.PortableUnavailable ? PortableWarning : TransferDetails,
            Pair(V.Button(Words.Get("Export") + "…", (s, e) => ExportPreferences()), V.Button(Words.Get("Import") + "…", (s, e) => ImportPreferences())));

        internal static void OfferPreferences(MainWindow main, string file)
        {
            // Only a local registration can enable Paste. Never infer consent from a
            // settings file, including one beside the portable app on a different PC.
            bool off = ExplorerPaste.Status == PasteMode.System;
            string message = Words.Get(TransferDetails);
            if (off) message += "\n\n" + Words.Get(PasteOff);
            if (!Dialogs.Confirm(main, Words.Get("Import preferences?"), message, Words.Get("Import"), paths: new[] { file })) return;
            try { S.ImportPreferences(file); }
            catch (Exception ex) { Dialogs.Error(main, Words.Get("Could not import preferences"), ex.Message); return; }
            string restart = Words.Get("Restart SpaceTide to apply the imported preferences.");
            if (!off) { Dialogs.Info(main, Words.Get(Preferences), restart); return; }
            PasteNotice(main, restart);
        }

        static void PasteNotice(MainWindow main, string message)
        {
            if (Dialogs.Choose(main, Words.Get(Preferences), message + "\n\n" + Words.Get(PasteOff),
                new[] { Words.Get("Paste settings"), Words.Get("Done") }, primaryIndex: 1) == 0)
            {
                main.ShowView("settings");
                main.GetView<SettingsView>("settings").ShowCategory("explorer");
            }
        }

        async void ImportScans(object sender, RoutedEventArgs e)
        {
            string title = Words.Get(ImportHistory);
            string folder = FolderPicker.Pick(_main, title, AppData.Portable);
            if (folder == null || !Dialogs.Confirm(_main, title,
                Words.Get("Only import scans made on this PC. The same drive letter can refer to a different drive on another PC."),
                Words.Get("Import"), paths: new[] { folder })) return;
            using var cancel = new CancellationTokenSource();
            string result;
            try
            {
                using var busy = _main.ShowBusy("settings", Words.Get("Reading scan history"), cancel.Cancel, Words.Get("Stop"), holdsResults: false);
                var counts = await Task.Run(() => Snapshots.ImportHistory(folder, cancel.Token));
                result = string.Format(Words.Get("Added {0:N0} snapshots and {1:N0} scan records. {2:N0} already present. {3:N0} skipped."),
                    counts.Snapshots, counts.Runs, counts.Duplicates, counts.Skipped);
            }
            catch (OperationCanceledException) { result = Words.Get("Import stopped. Completed imports are kept."); }
            catch (Exception ex) { result = CopyStatus.Sentence(ex.Message); }
            if (_main.IsClosed) return;
            UpdateUsage();
            _main.RefreshImportedHistory();
            Dialogs.Info(_main, title, result);
        }
    }
}
