using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Com = System.Runtime.InteropServices.ComTypes;

namespace Spacetide.UI
{
    /// <summary>
    /// What stands at the pointer while files are over the window: the picture File Explorer gave them, and what letting go would do
    /// ("Move to Photos"), as over a window of its own.
    /// </summary>
    static class DropPointer
    {
        static IDropTargetHelper _helper;
        static object _over;          // what is dragged, once Windows' helper was told of it
        static string _said, _shown;  // what a page said of this place; what the pointer says
        static bool _open;            // it is still to be asked: neither the sign for a copy nor that for a move
        static int _moves;
        static (object Data, string[] Paths) _read;

        internal static void Attach(Window window)
        {
            window.AddHandler(DragDrop.DragEnterEvent, new DragEventHandler((s, e) => Over(window, e)), handledEventsToo: true);
            window.AddHandler(DragDrop.DragOverEvent, new DragEventHandler((s, e) => Over(window, e)), handledEventsToo: true);
            window.AddHandler(DragDrop.DragLeaveEvent, new DragEventHandler((s, e) =>
            {
                // (told for each element that is left; the window itself was left when nothing comes after it)
                int moves = _moves;
                window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { if (moves == _moves) Leave(); }));
            }), handledEventsToo: true);
            window.AddHandler(DragDrop.DropEvent, new DragEventHandler((s, e) =>
            {
                _read = default;
                if (_over == null) return;
                var at = Spot(window, e);
                Quietly(() => _helper.Drop((Com.IDataObject)e.Data, ref at, (int)e.Effects));
                _over = null;
                _said = _shown = null;
            }), handledEventsToo: true);
        }

        /// <summary>What is dragged: asked for once, as the pointer moves many times.</summary>
        internal static string[] Paths(IDataObject data)
        {
            if (!ReferenceEquals(_read.Data, data)) _read = (data, FileDrag.Own?.Paths ?? FileDrop.Read(data) ?? Array.Empty<string>());
            return _read.Paths;
        }

        /// <summary>What letting go here does.</summary>
        /// <param name="what">"Move to {0}"; without it the pointer alone tells.</param>
        /// <param name="open">What is done is asked when they are dropped.</param>
        internal static void Say(DragEventArgs e, DragDropEffects effect, string what = null, string where = null, bool open = false)
        {
            _open = open;
            e.Effects = effect;
            e.Handled = true;
            _said = what == null ? null : string.Format(what, "%1") + "\n" + where;
        }

        /// <summary>What the pointer says, for the checks.</summary>
        internal static string Shown => _shown == null ? null : _shown.Substring(0, _shown.IndexOf('\n')).Replace("%1", _shown.Substring(_shown.IndexOf('\n') + 1));

        static void Over(Window window, DragEventArgs e)
        {
            _moves++;
            string said = e.Effects == DragDropEffects.None ? null : _said;
            _said = null;
            if (e.Data is not Com.IDataObject data || !e.Data.GetDataPresent(DataFormats.FileDrop) && !GivenFiles.In(e.Data)) return;
            var at = Spot(window, e);
            int effect = (int)e.Effects;
            if (_over == null || said != _shown) Quietly(() => Describe(data, _open && said != null ? 8 : effect, said));
            _shown = said;
            Quietly(() =>
            {
                _helper ??= (IDropTargetHelper)new FileDrag.DragDropHelper();
                if (_over == null) _helper.DragEnter(new WindowInteropHelper(window).Handle, data, ref at, effect);
                else _helper.DragOver(ref at, effect);
            });
            _over = e.Data;
        }

        static void Leave()
        {
            if (_over is Com.IDataObject data)
            {
                Quietly(() => Describe(data, 0, null));
                Quietly(() => _helper.DragLeave());
            }
            _over = null;
            _shown = null;
            _read = default;
        }

        // (the picture is a nicety: a program that gives none, or an odd one, drops its files all the same)
        static void Quietly(Action act)
        {
            try { act(); }
            catch (Exception ex) when (ex is COMException || ex is NotImplementedException || ex is InvalidCastException || ex is ArgumentException) { }
        }

        // DROPDESCRIPTION: which small sign (1 copy, 2 move, 4 link, 8 none; -1 as it is without words), the words, and what %1 stands for.
        static unsafe void Describe(Com.IDataObject data, int effect, string said)
        {
            const int letters = 260;
            int cut = said?.IndexOf('\n') ?? -1;
            var memory = Marshal.AllocHGlobal(4 + 2 * letters * sizeof(char));
            for (int i = 0; i < 4 + 2 * letters * sizeof(char); i++) ((byte*)memory)[i] = 0;
            *(int*)memory = said == null ? -1 : effect;
            void Write(string text, int at)
            {
                for (int i = 0; i < Math.Min(text.Length, letters - 1); i++) ((char*)((byte*)memory + 4))[at + i] = text[i];
            }
            if (said != null)
            {
                Write(said.Substring(0, cut), 0);
                Write(said.Substring(cut + 1), letters);
            }
            var format = new Com.FORMATETC
            {
                cfFormat = (short)DataFormats.GetDataFormat("DropDescription").Id, dwAspect = Com.DVASPECT.DVASPECT_CONTENT, lindex = -1, tymed = Com.TYMED.TYMED_HGLOBAL
            };
            var medium = new Com.STGMEDIUM { tymed = Com.TYMED.TYMED_HGLOBAL, unionmember = memory };
            try { data.SetData(ref format, ref medium, true); }
            catch
            {
                Marshal.FreeHGlobal(memory);   // (not taken)
                throw;
            }
        }

        static Spotted Spot(Window window, DragEventArgs e)
        {
            var at = window.PointToScreen(e.GetPosition(window));
            return new Spotted { X = (int)at.X, Y = (int)at.Y };
        }

        [StructLayout(LayoutKind.Sequential)] struct Spotted { public int X, Y; }

        [ComImport, Guid("4657278B-411B-11D2-839A-00C04FD918D0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDropTargetHelper
        {
            void DragEnter(IntPtr window, Com.IDataObject data, ref Spotted at, int effect);
            void DragLeave();
            void DragOver(ref Spotted at, int effect);
            void Drop(Com.IDataObject data, ref Spotted at, int effect);
            void Show(bool show);
        }
    }
}
