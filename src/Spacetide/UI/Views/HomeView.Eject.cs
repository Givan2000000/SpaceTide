using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Interop;
using Spacetide.Core;
using Spacetide.Core.Drives;

namespace Spacetide.UI.Views
{
    public partial class HomeView
    {
        async Task EjectDrive(VolumeInfo drive)
        {
            var target = drive.Eject;
            if (_ejecting || target == null) return;
            var affected = _drives.Where(v => target.SameDevice(v.Eject)).ToList();
            string volumes = string.Join(", ", affected.Select(v => v.DisplayNameIn(Words.Get)));
            string name = drive.DisplayNameIn(Words.Get);
            if (_main.ScanningDrives(affected))
            {
                Dialogs.Info(_main, Words.Get("Scan in progress"), string.Format(Words.Get("Finish or stop the scan on {0} before ejecting."), volumes));
                return;
            }
            bool media = target.DeviceId == null;
            string effect = media ? "Windows will eject the media from its reader." : "Windows will disconnect the device and all drives on it.";
            if (!Dialogs.Confirm(_main, string.Format(Words.Get("Eject {0}?"), name),
                Words.Get("Finish any transfers and close open files.") + " " + Words.Get(effect) + "\n\n" + volumes, Words.Get("Eject"))) return;

            _ejecting = true;
            RefreshDriveCards();
            using var loading = Loading.Begin(this, string.Format(Words.Get("Ejecting {0}"), name));
            try
            {
                // A letter can belong to a different disk by the time the confirmation closes.
                string error = await Task.Run(() =>
                {
                    // Bound only the identity checks. A late reply cannot trigger an eject.
                    var current = DriveQuestion<VolumeInfo>.Ask(null, _ => VolumeInfo.Query(drive.Root)).InTime();
                    if (current == null || current.IsReady && DriveReader.FindEjectTargets(new List<VolumeInfo> { current }, fresh: true) != null)
                        return Words.Get("The drive did not answer");
                    if (!current.IsReady || !target.Matches(current.Eject)) return Words.Get("The drive was disconnected or replaced.");
                    return current.Eject.DeviceId == null ? null : DriveReader.RequestDeviceEject(current.Eject.DeviceId, Words.Get);
                });
                if (error == null && media)
                    error = ShellOps.RequestMediaEject(drive, new WindowInteropHelper(_main).Handle);
                if (error != null) Dialogs.Error(_main, string.Format(Words.Get("Could not eject {0}"), name), Words.Get(error));
                else _main.Toast(media ? Words.Get("Eject requested. Wait for Windows to confirm you can remove the media.")
                    : string.Format(Words.Get("Safe to remove {0}"), name));
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Dialogs.Error(_main, string.Format(Words.Get("Could not eject {0}"), name), ex.Message);
            }
            finally
            {
                _ejecting = false;
                DrivesChanged();
            }
        }
    }
}
