using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace Spacetide.UI
{
    public partial class MainWindow
    {
        // --render <image> --view explore --action explorer-menu-check
        // Opens the real Windows menu for a scratch file. Run it on a desktop of its own, not the one in use: the menus
        // and the Properties window it opens show there. It checks that the menu opens at the place asked for, that a
        // second menu takes the place of the first, and that Properties opens, stays open and ends its helper when closed.
        async Task<bool> CheckExplorerMenu(string output)
        {
            var report = new List<string>();
            bool ok = true;
            void Check(bool pass, string what)
            {
                ok &= pass;
                report.Add((pass ? "PASS " : "FAIL ") + what);
            }
            string scratch = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output)), "menu-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(scratch);
            string file = Path.Combine(scratch, "sample.txt");
            File.WriteAllText(file, "SpaceTide");
            var helpers = new HashSet<int>();
            uint me = (uint)Process.GetCurrentProcess().Id;

            // The visible menus of other processes on this desktop: (window, process, left, top).
            List<(IntPtr Window, uint Process, int Left, int Top)> Menus()
            {
                var found = new List<(IntPtr, uint, int, int)>();
                var name = new StringBuilder(16);
                MenuWin.EnumWindows((hwnd, _) =>
                {
                    name.Clear();
                    if (MenuWin.IsWindowVisible(hwnd) && MenuWin.GetClassName(hwnd, name, name.Capacity) > 0 && name.ToString() == "#32768" &&
                        MenuWin.GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid != me && MenuWin.GetWindowRect(hwnd, out var r))
                    {
                        found.Add((hwnd, pid, r.Left, r.Top));
                        helpers.Add((int)pid);
                    }
                    return true;
                }, IntPtr.Zero);
                return found;
            }
            async Task<(IntPtr Window, uint Process, int Left, int Top)?> MenuAfter(uint not)
            {
                for (int wait = 0; wait < 200; wait++)
                {
                    foreach (var menu in Menus()) if (menu.Process != not) return menu;
                    await Task.Delay(50);
                }
                return null;
            }
            static bool Running(uint pid)
            {
                try { using var p = Process.GetProcessById((int)pid); return !p.HasExited; }
                catch (ArgumentException) { return false; }
            }
            async Task<bool> Ends(uint pid)
            {
                for (int wait = 0; wait < 200 && Running(pid); wait++) await Task.Delay(50);
                return !Running(pid);
            }
            string Where((IntPtr Window, uint Process, int Left, int Top)? menu) =>
                menu is { } m ? $"at {m.Left},{m.Top}" : "none";

            try
            {
                (int X, int Y) first = (240, 160), second = (520, 240);
                await ExplorerMenu.Start(this, new[] { file }, first);
                var one = await MenuAfter(0);
                Check(one is { } a && Math.Abs(a.Left - first.X) <= 4 && Math.Abs(a.Top - first.Y) <= 4,
                    $"The Windows menu opens where it was asked to, at {first.X},{first.Y} (it opened {Where(one)}).");

                await ExplorerMenu.Start(this, new[] { file }, second);
                var two = await MenuAfter(one?.Process ?? 0);
                bool firstEnded = one is { } closed && await Ends(closed.Process);
                Check(two is { } b && Math.Abs(b.Left - second.X) <= 4 && Math.Abs(b.Top - second.Y) <= 4 && firstEnded && Menus().Count == 1,
                    $"Opening it again closes the menu before: one menu, at {second.X},{second.Y} (it opened {Where(two)}, the first one ended: {firstEnded}).");

                if (two is { } menu)
                {
                    // Choose Properties as the keyboard would: select its row, then Enter.
                    var text = new StringBuilder(256);
                    int PropertiesRow(out int count)
                    {
                        IntPtr items = MenuWin.SendMessage(menu.Window, 0x01E1, IntPtr.Zero, IntPtr.Zero); // MN_GETHMENU
                        count = MenuWin.GetMenuItemCount(items);
                        for (int i = 0; i < count; i++)
                        {
                            text.Clear();
                            if (MenuWin.GetMenuString(items, i, text, text.Capacity, 0x400) > 0 && text.ToString().Replace("&", "") == "Properties") return i;
                        }
                        return -1;
                    }
                    int properties = PropertiesRow(out int count);
                    Check(properties >= 0, $"The menu lists Properties ({count} items).");
                    if (properties >= 0)
                    {
                        IntPtr sheet = IntPtr.Zero;
                        for (int wait = 0; wait < 200 && sheet == IntPtr.Zero; wait++)
                        {
                            // (Windows' handlers may still be adding rows as the menu opens, which moves the one selected:
                            // while the menu is still open, Properties is found and chosen again)
                            if (wait % 20 == 0 && MenuWin.IsWindowVisible(menu.Window) && (properties = PropertiesRow(out _)) >= 0)
                            {
                                MenuWin.SendMessage(menu.Window, 0x01E5, new IntPtr(properties), IntPtr.Zero); // MN_SELECTITEM
                                MenuWin.PostMessage(menu.Window, 0x0100, new IntPtr(0x0D), IntPtr.Zero); // Enter
                            }
                            MenuWin.EnumWindows((hwnd, _) =>
                            {
                                var name = new StringBuilder(16);
                                if (MenuWin.IsWindowVisible(hwnd) && MenuWin.GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == menu.Process &&
                                    MenuWin.GetClassName(hwnd, name, name.Capacity) > 0 && name.ToString() == "#32770")
                                { sheet = hwnd; return false; }
                                return true;
                            }, IntPtr.Zero);
                            if (sheet == IntPtr.Zero) await Task.Delay(50);
                        }
                        await Task.Delay(2000);
                        // (when it fails: what the helper has on screen, if it still runs)
                        var shown = new List<string>();
                        MenuWin.EnumWindows((hwnd, _) =>
                        {
                            var name = new StringBuilder(64);
                            if (MenuWin.IsWindowVisible(hwnd) && MenuWin.GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == menu.Process &&
                                MenuWin.GetClassName(hwnd, name, name.Capacity) > 0) shown.Add(name.ToString());
                            return true;
                        }, IntPtr.Zero);
                        Check(sheet != IntPtr.Zero && MenuWin.IsWindowVisible(sheet) && Running(menu.Process),
                            "Properties opens from the menu and stays open (its helper waits for it)." + (sheet != IntPtr.Zero ? "" :
                                $" The helper {(Running(menu.Process) ? "runs" : "has ended")}, its windows: {(shown.Count == 0 ? "none" : string.Join(", ", shown))}."));
                        if (sheet != IntPtr.Zero) MenuWin.PostMessage(sheet, 0x0010, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                        Check(await Ends(menu.Process), "The helper ends once Properties is closed.");
                    }
                }
            }
            catch (Exception ex) { Check(false, ex.ToString()); }
            finally
            {
                // Only the menu helpers this check opened.
                foreach (int pid in helpers)
                    try { using var p = Process.GetProcessById(pid); if (!p.HasExited) p.Kill(); }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                try { Directory.Delete(scratch, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            report.Add(ok ? "EXPLORER MENU PASSED" : "EXPLORER MENU FAILED");
            File.WriteAllLines(output + ".menu.txt", report);
            return ok;
        }

        // (a class of their own: the window's other parts declare some of the same functions)
        static class MenuWin
        {
            internal delegate bool CheckWindowProc(IntPtr hwnd, IntPtr data);

            [StructLayout(LayoutKind.Sequential)]
            internal struct CheckRect { internal int Left, Top, Right, Bottom; }

            [DllImport("user32.dll")] internal static extern bool EnumWindows(CheckWindowProc each, IntPtr data);
            [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
            [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
            [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out CheckRect rect);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetClassName(IntPtr hwnd, StringBuilder name, int size);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetMenuString(IntPtr menu, int item, StringBuilder text, int size, int flags);
            [DllImport("user32.dll")] internal static extern int GetMenuItemCount(IntPtr menu);
            [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
            [DllImport("user32.dll")] internal static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        }
    }
}
