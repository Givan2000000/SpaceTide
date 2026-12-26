using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        CheckBox _automatic;
        TextBlock _updateStatus;
        Button _checkNow;
        string _skippedVersion;
        bool _updatesShown;

        // Only a publisher-signed copy can check. A manual check never changes the automatic preference.
        void AddUpdates(Panel page)
        {
            _updatesShown = UpdateNotice.Official == true;
            if (!_updatesShown) return;
            _automatic = new CheckBox { IsChecked = S.CheckForUpdates };
            _automatic.Checked += (s, e) => { if (!S.CheckForUpdates) UpdateNotice.Choose(true); };
            _automatic.Unchecked += (s, e) => { if (S.CheckForUpdates) UpdateNotice.Choose(false); };
            _checkNow = V.Button(Words.Get("Check now"), (s, e) => UpdateNotice.CheckNow());
            _updateStatus = new TextBlock { Style = V.StyleOf("Caption"), MaxWidth = 240, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetLiveSetting(_updateStatus, System.Windows.Automation.AutomationLiveSetting.Polite);
            _skippedVersion = S.UpdateSkip;
            page.Children.Add(Section("Updates",
                Row("Check automatically",
                    "Tells you when there is a new version. Nothing about you or your PC is sent.", _automatic),
                Row("Check for updates", string.Format(Words.Get("Version {0}"), UpdateNotice.Running.ToString(3)), Pair(_updateStatus, _checkNow)),
                string.IsNullOrEmpty(_skippedVersion) ? null :
                    Row("Skipped version", _skippedVersion, V.Button(Words.Get("Show again"), (s, e) => UpdateNotice.ClearSkip()))));
            ShowUpdateStatus();
        }

        void ShowUpdateStatus()
        {
            _automatic.IsChecked = S.CheckForUpdates;
            _checkNow.IsEnabled = UpdateNotice.Last != UpdateNotice.Status.Checking;
            _updateStatus.Text = UpdateNotice.Last switch
            {
                UpdateNotice.Status.Checking => Words.Get("Checking…"),
                UpdateNotice.Status.Offline => Words.Get("Not connected"),
                UpdateNotice.Status.Failed => Words.Get("Could not check for updates."),
                UpdateNotice.Status.Current => Words.Get("You’re up to date."),
                UpdateNotice.Status.Available => string.Format(Words.Get("{0} is available"), Branding.AppName + " " + UpdateNotice.Latest),
                _ => "",
            };
        }

        // Update the controls in place while a check runs, keeping keyboard focus and search results.
        internal void UpdatesKnown()
        {
            if (_updatesShown != (UpdateNotice.Official == true) || _updatesShown && _skippedVersion != S.UpdateSkip)
            {
                _updatesShown = UpdateNotice.Official == true;
                _skippedVersion = S.UpdateSkip;
                Refresh();
            }
            else if (_updatesShown && _checkNow != null) ShowUpdateStatus();
        }
    }
}
