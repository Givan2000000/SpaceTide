using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Spacetide.Core.Drives
{
    public static partial class DriveReader
    {
        internal sealed class EjectTarget
        {
            internal readonly string VolumeName, DeviceId;
            internal readonly int DiskNumber;
            internal EjectTarget(string volumeName, string deviceId, int diskNumber)
            {
                VolumeName = volumeName;
                DeviceId = deviceId;
                DiskNumber = diskNumber;
            }

            internal bool SameDevice(EjectTarget other) => other != null &&
                (DeviceId == null ? other.DeviceId == null && other.DiskNumber == DiskNumber :
                    string.Equals(DeviceId, other.DeviceId, StringComparison.OrdinalIgnoreCase));

            internal bool Matches(EjectTarget current) => SameDevice(current) && VolumeName != null &&
                string.Equals(VolumeName, current.VolumeName, StringComparison.OrdinalIgnoreCase);
        }

        // Discovery belongs to Overview. Ordinary scans never need to walk the Plug and Play device tree.
        // A confirmation needs fresh identities, even when a question from Overview is still pending.
        internal static Task FindEjectTargets(List<VolumeInfo> drives, int patience = DriveQuestion<EjectTarget>.Patience, bool fresh = false,
            Action<VolumeInfo> ready = null)
        {
            drives = drives.FindAll(v => v.IsReady && v.Letter != '\0' && (v.Kind == DriveKind.Fixed || v.Kind == DriveKind.Removable));
            if (drives.Count == 0) return null;
            var devices = DriveQuestion<Dictionary<int, string>>.Ask(fresh ? null : "removable", _ =>
            {
                var found = new Dictionary<int, string>();
                foreach (string path in N.DiskInterfaces())
                {
                    string id = N.RemovalDevice(N.InstanceId(path));
                    if (id == null) continue;
                    int number = DeviceNumber(path);
                    if (number >= 0) found[number] = id;
                }
                return found;
            });
            return EjectTargets(drives, patience, Environment.SystemDirectory[0], devices.Answer,
                letter => DriveQuestion<List<int>>.Ask(fresh ? null : "disks" + letter, _ => DisksOf(letter)).Answer,
                letter => DriveQuestion<string>.Ask(fresh ? null : "volume" + letter, _ => VolumeInfo.VolumeName(letter)).Answer, ready);
        }

        // One deadline covers discovery, Windows' own disk, the other disks and their volume names.
        // A late answer completes the same lookup, without starting the slow queries all over again.
        internal static Task EjectTargets(List<VolumeInfo> drives, int patience, char system, Task<Dictionary<int, string>> devices,
            Func<char, Task<List<int>>> disks, Func<char, Task<string>> volumeName, Action<VolumeInfo> ready = null)
        {
            async Task Find()
            {
                try
                {
                    var removable = await devices.ConfigureAwait(false);
                    if (removable.Count == 0 && !drives.Any(v => v.Kind == DriveKind.Removable)) return;
                    var windows = await disks(system).ConfigureAwait(false);
                    if (windows.Count == 0) return;
                    async Task One(VolumeInfo v)
                    {
                        if (v.Letter == system) return;
                        var numbers = await disks(v.Letter).ConfigureAwait(false);
                        if (!Ejectable(v.Kind, numbers, windows, removable, out string id)) return;
                        string name = await volumeName(v.Letter).ConfigureAwait(false);
                        if (name == null) return;
                        v.Eject = new EjectTarget(name, id, numbers[0]);
                        ready?.Invoke(v);
                    }
                    await Task.WhenAll(drives.ConvertAll(One)).ConfigureAwait(false);
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException)) { }   // without a complete identity that drive has no Eject
            }
            var search = Find();
            if (!search.IsCompleted) Task.WaitAny(new[] { search }, patience);
            return search.IsCompleted ? null : search;
        }

        internal static bool Ejectable(DriveKind kind, List<int> disks, List<int> windows, Dictionary<int, string> removable, out string device)
        {
            device = null;
            if (windows.Count == 0 || disks.Count != 1 || windows.Contains(disks[0])) return false;
            if (removable.TryGetValue(disks[0], out device))
            {
                foreach (int n in windows)
                    if (removable.TryGetValue(n, out string system) && string.Equals(system, device, StringComparison.OrdinalIgnoreCase)) return false;
                return kind == DriveKind.Fixed || kind == DriveKind.Removable;
            }
            // A built-in reader stays attached when Explorer ejects the card in it.
            return kind == DriveKind.Removable;
        }

        /// <param name="say">translates each English message (null: English)</param>
        internal static string RequestDeviceEject(string deviceId, Func<string, string> say = null) => N.RequestEject(deviceId, say);

        static partial class N
        {
            [DllImport("cfgmgr32.dll")]
            static extern int CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);

            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
            static extern int CM_Get_Device_IDW(uint devInst, StringBuilder id, uint chars, uint flags);

            [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
            static extern int CM_Request_Device_EjectW(uint devInst, out int veto, StringBuilder vetoName, uint chars, uint flags);

            static readonly Guid ContainerKey = new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c");
            static readonly Guid SystemContainer = new Guid("00000000-0000-0000-ffff-ffffffffffff");

            static unsafe Guid Container(uint dev)
            {
                var key = new DEVPROPKEY { Fmtid = ContainerKey, Pid = 2 };
                Guid id = default;
                uint size = 16;
                return CM_Get_DevNode_PropertyW(dev, ref key, out uint type, (byte*)&id, ref size, 0) == 0 &&
                    type == 13 && size == 16 ? id : Guid.Empty; // DEVPROP_TYPE_GUID
            }

            // USB enclosures can report a fixed disk. Its removable node can be the storage bridge.
            // Stay inside this physical device, even when it is connected through a removable hub.
            internal static string RemovalDevice(string diskId)
            {
                if (diskId == null || CM_Locate_DevNodeW(out uint dev, diskId, 0) != 0) return null;
                Guid container = Container(dev);
                while (CM_Get_DevNode_Status(out uint status, out _, dev, 0) == 0)
                {
                    if ((status & 0x4000) != 0) // DN_REMOVABLE
                    {
                        var id = new StringBuilder(200); // MAX_DEVICE_ID_LEN
                        return CM_Get_Device_IDW(dev, id, (uint)id.Capacity, 0) == 0 ? id.ToString() : null;
                    }
                    if (container == Guid.Empty || container == SystemContainer ||
                        CM_Get_Parent(out uint parent, dev, 0) != 0 || Container(parent) != container) break;
                    dev = parent;
                }
                return null;
            }

            internal static string RequestEject(string id, Func<string, string> say)
            {
                string Say(string english) => say == null ? english : say(english);
                if (string.IsNullOrEmpty(id) || CM_Locate_DevNodeW(out uint dev, id, 0) != 0)
                    return Say("The device is no longer connected.");
                var detail = new StringBuilder(512);
                int result = CM_Request_Device_EjectW(dev, out _, detail, (uint)detail.Capacity, 0);
                if (result == 0) return null;
                if (result == 0x17) // CR_REMOVE_VETOED
                    return Say("Windows blocked removal. Finish any scans or transfers and close files on the device before trying again.") +
                        (detail.Length == 0 ? "" : "\n\n" + string.Format(Say("Reported by Windows: {0}"), detail));
                return string.Format(Say("Windows could not prepare the device for removal (0x{0})."), result.ToString("X"));
            }
        }
    }
}
