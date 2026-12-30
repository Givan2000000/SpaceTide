using System;
using System.Collections.Generic;
using System.Linq;

namespace Spacetide.Core.Drives
{
    public enum AdviceLevel { Tip, Watch, Urgent }

    /// <summary>What a piece of advice can open: a page of the app or a tool of Windows.</summary>
    public enum AdviceAction { None, Backup, Cleanup, LargestFiles, Optimize, DeviceManager }

    public sealed class Advice
    {
        public AdviceLevel Level;
        public string Text = "";
        public AdviceAction Action;
        public char Letter;     // the volume it is about, if one
    }

    /// <summary>
    /// What would help a drive, from its readings, its volumes and its last speed test - in plain words, the most
    /// important first, each with the one thing to open that does it where there is one.  Nothing here changes a
    /// setting by itself: the advice says what to do, and the person does it.
    /// </summary>
    public static class DriveAdvice
    {
        /// <summary>The advice for a drive; each English pattern is passed through <paramref name="say"/> (null: English) to translate it.</summary>
        public static List<Advice> For(DriveHealth d, SpeedResult latest = null, SpeedResult before = null, bool? windowsSendsTrim = null, Func<string, string> say = null)
        {
            var list = new List<Advice>();
            string Say(string english) => say == null ? english : say(english);
            void Add(AdviceLevel level, string text, AdviceAction action = AdviceAction.None, char letter = '\0') =>
                list.Add(new Advice { Level = level, Text = text, Action = action, Letter = letter });

            // ---- its health
            if (d.Verdict == HealthVerdict.Bad)
                Add(AdviceLevel.Urgent, Say("Back up important files to another drive now and plan to replace this drive."), AdviceAction.Backup);
            else if (d.Verdict == HealthVerdict.Watch && !d.Silent)   // (there is nothing read to check again)
                Add(AdviceLevel.Watch, Say("Keep a current backup and check these readings again. Replace the drive if the warning counts rise."), AdviceAction.Backup);

            // ---- heat: a drive too hot slows itself down to cool off
            if (d.Hot) Add(AdviceLevel.Watch, Say("Check that air can circulate around the drive."));   // (how hot is said beside its name: Heat)
            else if (d.MinutesOverWarning >= 60)
                Add(AdviceLevel.Tip, string.Format(Say("The drive recorded {0} above its warning temperature. Check that air can circulate around it."), DriveHealth.HeatDuration(d.MinutesOverWarning.Value, say)));

            // ---- how it is connected
            if (d.LinkSlower)
                Add(AdviceLevel.Tip, d.IsNvme
                    ? string.Format(Say("The drive is connected at {0}. It supports {1}, a link up to {2} times as fast. Check your motherboard manual for a compatible slot. " +
                                        "A drive speed test measures actual transfer speeds."), d.Link, d.LinkMax, (d.LinkMaxMBps / Math.Max(1, d.LinkMBps)).ToString("0.#"))
                    : string.Format(Say("The drive supports {0} and is connected at {1}. Check the SATA port and cable if transfers seem slow."), d.LinkMax, d.Link));
            if (d.CrcErrors > 0)
                Add(AdviceLevel.Tip, d.CrcErrors == 1
                    ? Say("The drive has reported 1 transfer error. If the count rises, check the SATA cable at both ends or try another cable.")
                    : string.Format(Say("The drive has reported {0} transfer errors. If the count rises, check the SATA cable at both ends or try another cable."), (d.CrcErrors ?? 0).ToString("N0")));

            // ---- its settings
            if (d.WriteCache == false && !d.Removable && !d.IsUsb)
                Add(AdviceLevel.Tip, Say("Write caching is off for this drive, which makes writing much slower. Turn it on in Device Manager: the drive's Properties, Policies, " +
                                         "\"Enable write caching on the device\"."), AdviceAction.DeviceManager);
            if (d.Ssd == true && d.Trim == true && windowsSendsTrim == false && d.Volumes.Any(v => v.Info.IsNtfs))
                Add(AdviceLevel.Tip, string.Format(Say("Windows is set not to tell this SSD what was deleted (TRIM is off), which slows an SSD down as it fills up. To turn it on, run in an " +
                                                       "administrator PowerShell:  {0}"), "fsutil behavior set DisableDeleteNotify 0"));

            // ---- its volumes: room, and Windows' upkeep.  A full drive is a slower one: said of one nearly full, and earlier where its last test was slow
            bool tested = latest != null && latest.Error == null && latest.SeqRead > 0;
            bool slower = tested && before != null && before.Error == null && before.SeqRead > 0 && latest.SeqRead < 0.7 * before.SeqRead;
            bool slow = slower || tested && UsualSpeed.AnySlower(UsualSpeed.Of(d), Enumerable.Range(0, SpeedRow.All.Length), latest);
            foreach (var v in d.Volumes)
            {
                var info = v.Info;
                char l = info.Letter;
                bool nearly = info.FreeBytes < info.TotalBytes / 10, slowed = slow && l == latest.Letter && info.FreeBytes < info.TotalBytes / 5;
                if (info.TotalBytes > 0 && (nearly || slowed))
                {
                    string full = Format.Percent(info.UsedBytes / (double)info.TotalBytes);
                    if (d.Ssd == true && nearly)
                        Add(AdviceLevel.Watch, string.Format(Say("{0}: is {1} full ({2} free). An SSD that is nearly full writes more slowly and wears faster: " +
                                                                 "keeping 10-20% of it free helps both."), l, full, Format.Bytes(info.FreeBytes)), AdviceAction.Cleanup, l);
                    else if (d.Ssd == false || slowed)
                        Add(AdviceLevel.Tip, string.Format(Say("{0}: is {1} full ({2} free). A drive slows down as it fills up, so freeing space can speed it up again."), l, full, Format.Bytes(info.FreeBytes)),
                            d.Ssd == true ? AdviceAction.Cleanup : AdviceAction.LargestFiles, l);
                    else
                        Add(AdviceLevel.Tip, string.Format(Say("{0}: is {1} full ({2} free). To free space, look at the largest files and at what Cleanup can remove."), l, full, Format.Bytes(info.FreeBytes)),
                            AdviceAction.LargestFiles, l);
                }
                if (d.Ssd == false && v.FragmentedPercent >= 10)
                    Add(AdviceLevel.Tip, string.Format(Say("{0}: was {1}% fragmented when Windows last optimized it. Optimizing defragments the files, so a hard disk " +
                                                           "can read them much faster."), l, v.FragmentedPercent), AdviceAction.Optimize, l);
                else if (v.Optimized is DateTime when && !d.Removable && (DateTime.Now - when).TotalDays > 45)
                    Add(AdviceLevel.Tip, string.Format(d.Ssd == true
                            ? Say("Windows last optimized {0}: {1} days ago. On an SSD that means telling it which space is free to reuse, which keeps it fast. Check that Optimize Drives runs on a schedule.")
                            : Say("Windows last optimized {0}: {1} days ago. Check that Optimize Drives runs on a schedule."), l, (int)(DateTime.Now - when).TotalDays),
                        AdviceAction.Optimize, l);
            }

            // ---- age and power cuts
            if (d.Ssd == false && d.PowerOnHours > 5 * 8766)
                Add(AdviceLevel.Tip, string.Format(Say("It has been running for {0}. Hard disks often start to fail after about five years of running: " +
                                                       "keep its backup current."), DriveHealth.Hours(d.PowerOnHours.Value, say)), AdviceAction.Backup);
            if (d.UnsafeShutdowns >= 20 && d.PowerCycles > 0 && d.UnsafeShutdowns * 5 > d.PowerCycles)
                Add(AdviceLevel.Tip, string.Format(Say("It lost power without warning {0} times in {1} starts. To protect your data, shut down from Start instead of " +
                                                       "holding the power button, and use a battery backup (UPS) if the power often goes out."),
                    (d.UnsafeShutdowns ?? 0).ToString("N0"), (d.PowerCycles ?? 0).ToString("N0")));

            // ---- its speed, from the last test
            if (tested)
            {
                double link = d.LinkMBps;
                string read = latest.SeqRead.ToString("N0");
                if (d.IsNvme && link > 0 && latest.SeqRead < 0.4 * link)
                    Add(AdviceLevel.Tip, string.Format(Say("It read {0} MB/s, while its connection carries up to about {1} MB/s. A drive this far below that is often " +
                                                           "too hot, nearly full, or busy with other work during the test: test it again when the PC is quiet."), read, link.ToString("N0")));
                else if (d.IsSata && d.Ssd == true && latest.SeqRead < 300)
                    Add(AdviceLevel.Tip, string.Format(Say("It read {0} MB/s; a SATA SSD normally reads 500 MB/s or more. Check its port and cable, and test it again when the PC is quiet."), read));
                else if (d.Ssd == false && !d.IsUsb && latest.SeqRead < 60)
                    Add(AdviceLevel.Tip, string.Format(Say("It read {0} MB/s; a hard disk normally reads 100 MB/s or more. A drive this slow may be struggling, so keep its backup current."), read));
                else if (d.IsUsb && latest.SeqRead < 45)
                    Add(AdviceLevel.Tip, string.Format(Say("It read {0} MB/s, about as fast as USB 2.0 goes. In a USB 3 port (often blue, or marked SS) it could be many times faster."), read));
                if (slower)
                    Add(AdviceLevel.Tip, string.Format(Say("It read {0} slower than when tested on {1}. A drive slows down when " +
                                                           "it is hotter, fuller, or busy: if it stays slower, look at its temperature and free space."),
                        Format.Percent(1 - latest.SeqRead / before.SeqRead), Format.Day(before.When)));
            }
            return list.OrderByDescending(a => a.Level).ToList();
        }

        /// <summary>What there is to say of a drive that is <see cref="DriveHealth.Hot"/>.</summary>
        public static string Heat(DriveHealth d, Func<string, string> say)
        {
            if (d.TempC >= d.WarnAt) return string.Format(say("The drive is at {0} °C and may slow down near {1} °C."), d.TempC, d.WarnAt);
            string critical = DriveHealth.HeatDuration(d.MinutesOverCritical.Value, say);
            return d.MinutesOverWarning > 0
                ? string.Format(say("The drive recorded {0} above its warning temperature and {1} above its critical temperature."), DriveHealth.HeatDuration(d.MinutesOverWarning.Value, say), critical)
                : string.Format(say("The drive recorded {0} above its critical temperature."), critical);
        }
    }
}
