using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Spacetide.Core;
using Com = System.Runtime.InteropServices.ComTypes;

namespace Spacetide.UI
{
    /// <summary>
    /// Files dragged from File Explorer to SpaceTide as administrator.  Windows lets a program with fewer rights reach a window
    /// with more by an older message only (WM_DROPFILES), and sends that only to a window that has no drop target.  So WPF's
    /// is taken off the window, kept, and given what the message brings: the pages see a drop like any other.
    /// </summary>
    static unsafe class AdminDrop
    {
        const int DropFiles = 0x233, CopyData = 0x4A, CopyGlobalData = 0x49;
        static readonly Dictionary<IntPtr, IntPtr> Taken = new Dictionary<IntPtr, IntPtr>();   // window, its drop target

        /// <summary>To be called once the window has its handle.</summary>
        internal static void Allow(Window window)
        {
            if (Elevation.IsAdministrator && ExplorerPaste.StandardDesktop()) Take(PresentationSource.FromVisual(window) as HwndSource);
        }

        /// <summary>WPF's own drop target of a window.</summary>
        internal static IntPtr TargetOf(IntPtr window) => GetProp(window, "OleDropTargetInterface");

        internal static bool Take(HwndSource source)
        {
            IntPtr window = source?.Handle ?? IntPtr.Zero, target = window == IntPtr.Zero ? IntPtr.Zero : TargetOf(window);
            if (target == IntPtr.Zero || Taken.ContainsKey(window)) return false;
            Marshal.AddRef(target);
            if (RevokeDragDrop(window) != 0)
            {
                Marshal.Release(target);
                return false;
            }
            Taken.Add(window, target);
            Listen(window);
            source.AddHook(Read);
            source.Disposed += (s, e) =>
            {
                Taken.Remove(window);
                Marshal.Release(target);
            };
            return true;
        }

        static void Listen(IntPtr window)
        {
            foreach (int message in new[] { DropFiles, CopyData, CopyGlobalData }) ChangeWindowMessageFilterEx(window, message, 1, IntPtr.Zero);   // (MSGFLT_ALLOW)
            DragAcceptFiles(window, true);
        }

        static IntPtr Read(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message != DropFiles || !Taken.TryGetValue(window, out var target)) return IntPtr.Zero;
            handled = true;
            try
            {
                DragQueryPoint(w, out var at);
                ClientToScreen(window, ref at);
                var paths = FileDrop.ReadHandle(w);
                if (paths.Length > 0) Drop(target, paths, at.X, at.Y, (GetAsyncKeyState(0x11) < 0 ? 8 : 0) | (GetAsyncKeyState(0x10) < 0 ? 4 : 0));
            }
            finally { DragFinish(w); }
            return IntPtr.Zero;
        }

        /// <summary>Drops files on a window as Windows does: they come in, are over the place, and are let go there.  With the effect
        /// the page chose while they were over it.</summary>
        /// <param name="keys">Ctrl 8, Shift 4.</param>
        internal static DragDropEffects Drop(IntPtr target, string[] paths, int x, int y, int keys, bool letGo = true)
        {
            using var files = new FilesData(() => paths);
            return Drop(target, files, x, y, keys, letGo);
        }

        internal static DragDropEffects Drop(IntPtr target, Com.IDataObject files, int x, int y, int keys, bool letGo = true)
        {
            IntPtr data = Marshal.GetComInterfaceForObject(files, typeof(Com.IDataObject));
            try
            {
                var table = *(IntPtr**)target;   // (after the three of IUnknown: DragEnter, DragOver, DragLeave, Drop)
                long at = (uint)x | (long)y << 32;
                const int all = (int)(DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link), button = 1;
                int effect = all;
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, long, int*, int>)table[3])(target, data, keys | button, at, &effect);
                effect = all;
                ((delegate* unmanaged[Stdcall]<IntPtr, int, long, int*, int>)table[4])(target, keys | button, at, &effect);
                var chosen = (DragDropEffects)effect;
                if (!letGo || effect == 0) ((delegate* unmanaged[Stdcall]<IntPtr, int>)table[5])(target);
                else
                {
                    effect = all;
                    ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int, long, int*, int>)table[6])(target, data, keys, at, &effect);
                }
                return chosen;
            }
            finally { Marshal.Release(data); }
        }

        /// <summary>While something is dragged from this window itself, it takes drops the usual way.</summary>
        internal static IDisposable Within(DependencyObject from)
        {
            if (Taken.Count == 0 || PresentationSource.FromDependencyObject(from) is not HwndSource { Handle: var window } || !Taken.TryGetValue(window, out var target)) return null;
            DragAcceptFiles(window, false);
            RegisterDragDrop(window, target);
            return new Usual(window);
        }

        sealed class Usual : IDisposable
        {
            readonly IntPtr _window;
            internal Usual(IntPtr window) => _window = window;
            public void Dispose()
            {
                RevokeDragDrop(_window);
                Listen(_window);
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct Spot { public int X, Y; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetProp(IntPtr window, string name);
        [DllImport("ole32.dll")] static extern int RevokeDragDrop(IntPtr window);
        [DllImport("ole32.dll")] static extern int RegisterDragDrop(IntPtr window, IntPtr target);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr window, int message, int action, IntPtr status);
        [DllImport("shell32.dll")] static extern void DragAcceptFiles(IntPtr window, bool accept);
        [DllImport("shell32.dll")] static extern bool DragQueryPoint(IntPtr drop, out Spot at);
        [DllImport("shell32.dll")] static extern void DragFinish(IntPtr drop);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Spot at);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    }
}
