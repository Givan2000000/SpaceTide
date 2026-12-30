using System;
using System.ComponentModel;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    internal partial class PermissionsDialog : UserControl
    {
        /// <param name="tree">A scan that has it, for the report on everything inside.</param>
        internal static void AddItem(ItemsControl menu, Window owner, string path, FileTree tree = null, int node = -1)
        {
            if (Wsl.IsBridgePath(path)) return;
            var item = new MenuItem { Header = Words.Get("Inspect NTFS permissions"), Icon = V.Icon("IcShield", 14, V.Res("Text2")) };
            item.Click += (s, e) => Show(owner, tree, node, path);
            menu.Items.Add(item);
        }

        PermissionsDialog(Window window, string path)
        {
            InitializeComponent();
            HeaderHost.Content = Dialogs.Header(window.Title, window.Close);
            ItemPath.ShowPath(path);
        }

        internal static async void Show(Window owner, FileTree tree, int node, string path)
        {
            var reading = Task.Run(() => FilePermissions.Read(path, Words.Get));
            var window = Dialogs.NewWindow(owner, Words.Get("NTFS permissions"));
            var room = Dialogs.Room();
            var view = new PermissionsDialog(window, path)
            {
                Width = Math.Min(760, room.Width + 48),
                Height = Math.Min(440, room.Height + 40),
            };
            Dialogs.Card(window, view).Padding = new Thickness();   // (the table goes from edge to edge)
            window.KeyDown += (s, e) => { if (e.Key == Key.Escape) window.Close(); };
            if (tree == null) view.ReportButton.Visibility = Visibility.Collapsed;
            view.ReportButton.Click += (s, e) => PermissionReportDialog.Show(window, tree, new[] { node });
            window.Show();
            await view.Load(window, reading);
        }

        async Task Load(Window window, Task<FilePermissions> reading)
        {
            using var indicator = Loading.Begin(this, Words.Get("Reading permissions and accounts"), report: false);
            FilePermissions permissions;
            try { permissions = await reading; }
            catch (Exception ex) when (ex is Win32Exception || ex is NotSupportedException || ex is ArgumentException)
            {
                if (window.IsVisible) Message.Text = Words.Get("Could not read permissions.") + " " + CopyStatus.Sentence(ex.Message);
                return;
            }
            if (!window.IsVisible) return;
            string owner = permissions.Owner?.Value;
            OwnerLine.Text = string.Format(Words.Get("Owner: {0}"), owner ?? Words.Get("Unspecified"));
            OwnerLine.ToolTip = owner;
            int count = permissions.Entries.Length;
            Sources.IsEnabled = count > 0;
            CopyRules.IsEnabled = true;
            CopyRules.Click += (s, e) =>
            {
                try { Clipboard.SetText(permissions.Sddl()); }
                catch (Exception ex) { Dialogs.Info(window, Words.Get("Could not copy the security descriptor"), CopyStatus.Sentence(ex.Message)); }
            };
            Status.Text = count == 1
                ? Words.Get(permissions.InheritanceEnabled ? "Inheritance enabled (1 permission entry)" : "Inheritance disabled (1 permission entry)")
                : string.Format(Words.Get(permissions.InheritanceEnabled ? "Inheritance enabled ({0} permission entries)" : "Inheritance disabled ({0} permission entries)"),
                    count.ToString("N0"));
            if (count == 0) Message.Text = permissions.EmptyMessage;
            else
            {
                Message.Visibility = Visibility.Collapsed;
                Rules.ItemsSource = permissions.Entries;
                Rules.Visibility = Visibility.Visible;
            }
            void Filter(object sender, RoutedEventArgs args)
            {
                if (count == 0) return;
                Rules.Items.Filter = row => All.IsChecked == true || ((FilePermissions.Entry)row).Inherited == (Inherited.IsChecked == true);
                Message.Text = Inherited.IsChecked == true ? Words.Get("No inherited entries.") : Words.Get("No explicit entries.");
                Message.Visibility = Rules.Items.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
            }
            All.Checked += Filter;
            Own.Checked += Filter;
            Inherited.Checked += Filter;
            if (!Settings.Current.ResolvePermissionAccounts) return;
            var names = await Task.Run(permissions.ResolveAccounts);
            if (!window.IsVisible || names.Count == 0) return;
            if (permissions.Owner != null && names.TryGetValue(permissions.Owner, out string ownerName))
                OwnerLine.Text = string.Format(Words.Get("Owner: {0}"), ownerName);
            foreach (var entry in permissions.Entries)
                if (entry.Identity != null && names.TryGetValue(entry.Identity, out string name)) entry.SetAccount(name);
        }
    }
}
