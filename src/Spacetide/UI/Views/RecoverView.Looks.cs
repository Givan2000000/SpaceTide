using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // What came back, to look at: on the card while the rest is restored, and on the saved files afterwards.
    public partial class RecoverView
    {
        /// <summary>A file that was saved and can be shown as a picture: complete, or rebuilt from what is left of it.</summary>
        static bool IsSavedPicture(RecoverRow row) => row.Bytes <= Recovery.InMemory && SavedOutcome(row) is { } o &&
            (o.Proof == Proof.Partly ? o.Left != null && o.Kind is "jpeg" or "png" : Recovery.NamedPicture(row.Name));

        static bool CanShow(RecoverRow row) => IsSavedPicture(row) || SavedOutcome(row) is { Kind: "zip" } o && Recovery.HasPreview(o, row.Name, row.Bytes);

        static Recovery.Outcome SavedOutcome(RecoverRow row) => row.Source.Outcomes.TryGetValue(row.Key, out var o) && RecoverStates.Saved(row.State) ? o : null;

        static double TopOf(Recovery.Outcome o) => o.Proof == Proof.Partly && o.Left != null ? o.Left.Top : 1;

        static void Says(CameBackTile tile, RecoverRow row) => tile.Says(row.Name, row.Sign, row.StateInk,
            row.State == RecoverState.SavedInPart && row.Share >= 0 ? Format.Percent(row.Share / 100.0, 0) : row.State == RecoverState.SavedInPart ? "" : Words.Get("Restored"));

        /// <summary>The picture as it was saved (on any thread); null: Windows cannot show it, or it is no longer there.</summary>
        static (BitmapSource, int)? ReadSaved(string path, int widest)
        {
            try
            {
                using var from = new FileStream(Core.Organize.Organizer.Long(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16);
                return PartPhoto.Read(from, widest);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is OutOfMemoryException) { return null; }
        }

        /// <summary>What a saved file looks like: a picture from the file itself, the entries of an archive once more from the drive.</summary>
        async Task<FrameworkElement> LookOf(RecoverRow row, CancellationToken token)
        {
#if TESTS
            if (_madeUpPreview?.Invoke(row) is { } made)
                return made.Picture != null ? new PartPhoto(PartPhoto.Read(made.Picture).Value, made.Top, small: true) : MapOf(made);
#endif
            if (token.IsCancellationRequested || !(SavedOutcome(row) is { } o)) return null;
            if (IsSavedPicture(row))
            {
                var picture = await Task.Run(() => ReadSaved(o.Path, 1000));
                return picture is { } read ? new PartPhoto(read, TopOf(o), small: true) : null;
            }
            var (found, free) = (row.Source.Search, row.Source.Free);
            if (found == null) return null;
            var reading = Task.Run(() =>
            {
                try { return Recovery.PreviewOf(found, row.File, free, row.Found, row.Name, o, token); }
                catch (OperationCanceledException) { return null; }
                catch (Exception ex) when (ex is IOException || ex is InvalidOperationException || ex is InvalidDataException || ex is UnauthorizedAccessException ||
                                           ex is ArgumentException || ex is OverflowException || ex is OutOfMemoryException) { return null; }
            });
            _listReaders = Task.WhenAll(_listReaders, reading);    // (the search is not let go of while it is read)
            var part = await reading;
            return part?.Entries == null || token.IsCancellationRequested ? null : MapOf(part);
        }

        CancellationTokenSource _looking;       // the reads for the card of saved files

        void DropSaved()
        {
            _looking?.Cancel();
            _looking?.Dispose();
            _looking = null;
            _saved = null;
        }

        /// <summary>The pictures that came back last, side by side on the card. One is read at a time, beside the restore, which
        /// never waits for it; what comes back meanwhile is passed over.</summary>
        sealed class CameBack : Grid
        {
            const int Places = 3, Stays = 600;  // (a picture is there at least this long, in milliseconds)

            readonly CameBackTile[] _tiles;
            RecoverRow _latest;
            int _next;
            bool _reading;

            CameBack(int places, double height)
            {
                _tiles = new CameBackTile[places];
                for (int i = 0; i < places; i++)
                {
                    if (i > 0) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                    ColumnDefinitions.Add(new ColumnDefinition());
                    SetColumn(_tiles[i] = new CameBackTile(height), i * 2);
                    Children.Add(_tiles[i]);
                }
            }

            /// <summary>Null where no picture is among the files.</summary>
            internal static CameBack For(List<RecoverRow> rows, double height)
            {
                int pictures = rows.Where(row => row.Bytes <= Recovery.InMemory && Recovery.NamedPicture(row.Name)).Take(Places).Count();
                return pictures == 0 ? null : new CameBack(pictures, height);
            }

            internal int Shown => _tiles.Count(tile => tile.Filled);

            internal async void Add(RecoverRow row)
            {
                if (!IsVisible || !IsSavedPicture(row)) return;
                _latest = row;
                if (_reading) return;
                _reading = true;
                while (_latest != null && IsVisible)
                {
                    var (now, o) = (_latest, SavedOutcome(_latest));
                    _latest = null;
                    if (!(await Task.Run(() => ReadSaved(o.Path, 480)) is { } picture)) continue;
                    var tile = _tiles[_next];
                    _next = (_next + 1) % _tiles.Length;
                    Says(tile, now);
                    tile.Shows(new PartPhoto(picture, TopOf(o), small: true));
                    if (Shown == _tiles.Length) await Task.Delay(Stays);
                }
                _reading = false;
            }
        }
    }
}
