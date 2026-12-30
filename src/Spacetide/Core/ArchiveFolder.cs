using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Spacetide.Core.Organize;

namespace Spacetide.Core
{
    /// <summary>
    /// The inside of a 7z, RAR, TAR, CAB or LZH file as folders.  The library File Explorer has for them reads it, which is a part of Windows 10 and 11:
    /// one core unpacks, and others write meanwhile.
    /// </summary>
    [System.Security.SuppressUnmanagedCodeSecurity]   // calls into Windows without a per-call permission check: see Native
    internal sealed unsafe class ArchiveFolder : PackedFolder
    {
        internal ArchiveFolder(FileInfo about, string file, CancellationToken token) : base(about, file)
        {
            var entries = new List<Entry>();
            using var from = new Source(file);
            while (from.Next(token))
            {
                var entry = new Entry { Name = from.Name(), Size = Math.Max(0, archive_entry_size(from.Entry)), Locked = archive_entry_is_encrypted(from.Entry) != 0, Packed = -1 };
                long seconds = archive_entry_mtime(from.Entry);
                if (seconds is > 0 and < 100_000_000_000) entry.Modified = 116444736000000000 + seconds * 10_000_000 + archive_entry_mtime_nsec(from.Entry) / 100;
                archive_entry_fflags(from.Entry, out uint flags, out _);
                entry.Attributes = flags & Native.FILE_ATTRIBUTE_HIDDEN;
                int kind = archive_entry_filetype(from.Entry) & 0xF000;
                if (kind == 0x4000) entry.Attributes |= Native.FILE_ATTRIBUTE_DIRECTORY;
                // (a link has the name of another file and nothing in it)
                else if (kind != 0x8000 && kind != 0 || archive_entry_hardlink_w(from.Entry) != IntPtr.Zero) entry.Method = Link;
                // (all are kept, as they are counted when it is read again)
                entries.Add(entry);
            }
            _all = entries.ToArray();
            for (int i = 0; i < _all.Length; i++) _all[i].At = i;
            _entries = Array.FindAll(_all, entry => entry.Name != null);
        }

        const ushort Link = 1;
        readonly Entry[] _all;

        // ------------------------------------------------------------------ out of it

        const int Room = 1 << 20;       // (of the small files that are written together)

        sealed class Batch
        {
            internal readonly IntPtr Bytes = Marshal.AllocHGlobal(Room);
            internal int Used;
            internal readonly List<(string Name, int At, int Count, long Modified, uint Attributes)> Files = new List<(string, int, int, long, uint)>();
        }

        internal override List<(string Name, string Why)> Unpack(string[] paths, string to, Action<long> wrote, CancellationToken token)
        {
            var entries = Of(paths, out int above);
            var failed = MakeFolders(entries, above, to);
            void Fail(string name, string why) { lock (failed) failed.Add((FileTree.NameIn(name), why)); }
            var wanted = new Dictionary<long, Entry>();
            foreach (var entry in entries)
                if (entry.Method == Link) Fail(entry.Name, "a link to another file is not unpacked");
                else if (entry.Locked) Fail(entry.Name, Password);
                else if ((entry.Attributes & Native.FILE_ATTRIBUTE_DIRECTORY) == 0) wanted.Add(entry.At, entry);
            if (wanted.Count == 0) return failed;

            var mark = ZipFolder.Mark(File, null);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
            using BlockingCollection<Batch> full = new BlockingCollection<Batch>(), empty = new BlockingCollection<Batch>();
            var all = new List<Batch>();
            Exception ended = null;
            void Write(OutFiles place, Batch batch)
            {
                foreach (var (name, at, count, modified, attributes) in batch.Files)
                {
                    try { place.Put(name, (byte*)batch.Bytes + at, count, modified, attributes); }
                    catch (Exception ex) when (ex is IOException && !ZipFolder.Full(ex) || ex is UnauthorizedAccessException) { Fail(name, ex.Message); }
                    wrote(count);
                }
                batch.Files.Clear();
                batch.Used = 0;
            }
            void Writer()
            {
                using var place = new OutFiles(to, mark);
                try
                {
                    foreach (var batch in full.GetConsumingEnumerable(stop.Token))
                    {
                        Write(place, batch);
                        empty.Add(batch);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    ended = ex;
                    stop.Cancel();
                }
            }
            // (Windows makes files one after the other: more than a few only get in each other's way)
            var writers = new Task[wanted.Count > 64 ? Math.Max(1, Math.Min(5, Environment.ProcessorCount - 1)) : 0];
            Batch now = null;
            Batch Free()
            {
                if (all.Count > writers.Length + 1 || empty.Count > 0) return empty.Take(stop.Token);
                all.Add(new Batch());
                return all[all.Count - 1];
            }
            using var own = new OutFiles(to, mark);
            using var pieces = new Pieces { Behind = Environment.ProcessorCount > 1 };
            using var from = new Source(File);
            void Send()
            {
                if (now == null || now.Files.Count == 0) return;
                if (writers.Length == 0) { Write(own, now); return; }
                if (writers[0] == null) for (int i = 0; i < writers.Length; i++) writers[i] = Task.Run(Writer);
                full.Add(now);
                now = null;
            }
            try
            {
                for (long at = 0; wanted.Count > 0; at++)
                {
                    WorkPause.Point(stop.Token);
                    bool next;
                    try { next = from.Next(stop.Token); }
                    catch (IOException ex)
                    {
                        // (nothing behind it can be read)
                        foreach (var one in wanted.Values) Fail(one.Name, ex.Message);
                        break;
                    }
                    if (!next) throw Broken();
                    if (!wanted.TryGetValue(at, out var entry)) continue;
                    wanted.Remove(at);
                    string name = entry.Name.Substring(above);
                    try
                    {
                        if (entry.Size > Room)
                        {
                            var file = own.Create(name, entry.Size, entry.Attributes);
                            try
                            {
                                long size = 0;
                                int used = 0;
                                void Put() { pieces.Write(file, used, (bytes, count) => wrote(count)); used = 0; }
                                from.Data((bytes, count, offset) =>
                                {
                                    if (offset != size || (size += count) > entry.Size) throw new InvalidDataException();
                                    for (int took; count > 0; count -= took, bytes += took)
                                    {
                                        took = (int)Math.Min(count, Pieces.Size - used);
                                        Buffer.MemoryCopy(bytes, pieces.Here + used, took, took);
                                        if ((used += took) == Pieces.Size) Put();
                                    }
                                }, stop.Token);
                                if (used > 0) Put();
                                pieces.Wait();
                                if (size != entry.Size) throw new InvalidDataException();
                                own.Finish(ref file, name, entry.Modified);
                            }
                            finally
                            {
                                pieces.Rest();
                                OutFiles.Drop(ref file);
                            }
                            continue;
                        }
                        if (now != null && (now.Used + entry.Size > Room || now.Files.Count >= 64)) Send();
                        now ??= Free();
                        int start = now.Used, got = 0;
                        from.Data((bytes, count, offset) =>
                        {
                            if (offset != got || got + count > entry.Size) throw new InvalidDataException();
                            Buffer.MemoryCopy(bytes, (byte*)now.Bytes + start + got, count, count);
                            got += (int)count;
                        }, stop.Token);
                        if (got != entry.Size) throw new InvalidDataException();
                        now.Used += got;
                        now.Files.Add((name, start, got, entry.Modified, entry.Attributes));
                    }
                    catch (InvalidDataException) { Fail(entry.Name, "this file is damaged in the archive"); }
                    catch (Exception ex) when (ex is IOException && !ZipFolder.Full(ex) || ex is UnauthorizedAccessException) { Fail(entry.Name, ex.Message); }
                }
                Send();
            }
            catch (OperationCanceledException) when (ended != null) { }
            finally
            {
                full.CompleteAdding();
                Task.WaitAll(Array.FindAll(writers, one => one != null));
                foreach (var batch in all) Marshal.FreeHGlobal(batch.Bytes);
            }
            token.ThrowIfCancellationRequested();
            if (ended != null) ExceptionDispatchInfo.Capture(ended).Throw();
            return failed;
        }

        const string Password = "this file needs a password: open the archive in the app that created it";
        static IOException Broken() => new IOException("this archive is damaged or not complete");

        // ------------------------------------------------------------------ the library

        delegate void Data(byte* bytes, long count, long offset);

        /// <summary>An archive that is read from its beginning to its end.</summary>
        sealed class Source : IDisposable
        {
            IntPtr _archive;
            internal IntPtr Entry;
            static readonly UTF8Encoding Strict = new UTF8Encoding(false, true);

            internal Source(string file)
            {
                _archive = archive_read_new();
                // (only what is asked for: some of the others start programs, or read files that the archive names)
                archive_read_support_format_tar(_archive);
                archive_read_support_format_7zip(_archive);
                archive_read_support_format_rar(_archive);
                archive_read_support_format_cab(_archive);
                archive_read_support_format_lha(_archive);
                archive_read_support_format_rar5(_archive);
                if (_gzip) archive_read_support_filter_gzip(_archive);
                if (_bzip2) archive_read_support_filter_bzip2(_archive);
                if (_xz) archive_read_support_filter_xz(_archive);
                if (_zstd) archive_read_support_filter_zstd(_archive);
                if (Open(file) >= Warned) return;
                // (the library is not asked why: without an archive it may end the program)
                Dispose();
                throw Broken();
            }

            // One that was cut into volumes (name.part1.rar, or name.rar with name.r00) is read as one.
            int Open(string file)
            {
                var all = new List<string> { Organizer.Long(file) };
                if (Volume.Match(all[0]) is { Success: true } part)
                {
                    string first = all[0].Substring(0, part.Groups[1].Index);
                    int digits = part.Groups[1].Length;
                    for (int i = int.Parse(part.Groups[1].Value) + 1; ; i++)
                        if (first + i.ToString().PadLeft(digits, '0') + ".rar" is var next && System.IO.File.Exists(next)) all.Add(next);
                        else break;
                }
                else if (all[0].EndsWith(".rar", StringComparison.OrdinalIgnoreCase))
                    for (int i = 0; i < 100; i++)
                        if (all[0].Substring(0, all[0].Length - 2) + i.ToString("00") is var next && System.IO.File.Exists(next)) all.Add(next);
                        else break;
                if (all.Count == 1) return archive_read_open_filename_w(_archive, all[0], (IntPtr)(1 << 20));
                all.Add(null);
                return archive_read_open_filenames_w(_archive, all.ToArray(), (IntPtr)(1 << 20));
            }

            static readonly Regex Volume = new Regex(@"\.part([0-9]{1,5})\.rar$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

            const int Over = 1, Again = -10, Warned = -20;

            internal bool Next(CancellationToken token)
            {
                for (; ; )
                {
                    token.ThrowIfCancellationRequested();
                    int said = archive_read_next_header(_archive, out Entry);
                    if (said == Again) continue;
                    if (said >= Warned) return said != Over;
                    throw Why();
                }
            }

            IOException Why() => archive_read_has_encrypted_entries(_archive) > 0 ? new IOException(Password) : Broken();

            /// <summary>What is in the file it is at, piece by piece.</summary>
            internal void Data(Data take, CancellationToken token)
            {
                for (; ; )
                {
                    token.ThrowIfCancellationRequested();
                    int said = archive_read_data_block(_archive, out byte* bytes, out IntPtr count, out long offset);
                    if (said == Over) return;
                    if (said == Again) continue;
                    if (said != 0) throw new InvalidDataException();
                    if (count != IntPtr.Zero) take(bytes, (long)count, offset);
                }
            }

            /// <summary>Its name as it can be on a drive; null where it has none.</summary>
            internal string Name()
            {
                // (most archives made on Linux do not say that their names are UTF-8)
                byte* plain = (byte*)archive_entry_pathname(Entry);
                int length = 0;
                bool odd = false;
                if (plain != null) for (; plain[length] != 0; length++) odd |= plain[length] >= 128;
                if (plain != null && !odd) return Named(new string((sbyte*)plain, 0, length));
                try { if (plain != null) return Named(Strict.GetString(plain, length)); }
                catch (DecoderFallbackException) { }
                return Marshal.PtrToStringUni(archive_entry_pathname_w(Entry)) is { } wide ? Named(wide) : plain == null ? null : Named(new string((sbyte*)plain, 0, length));
            }

            public void Dispose()
            {
                if (_archive != IntPtr.Zero) archive_read_free(_archive);
                _archive = IntPtr.Zero;
            }
        }

        // What this Windows has of it: that of Windows 10 grew over the years.  (Without one of these, it would start a program of that name.)
        static readonly bool _there, _gzip, _bzip2, _xz, _zstd;

        static ArchiveFolder()
        {
            if (!Environment.Is64BitProcess || !System.IO.File.Exists(Path.Combine(Environment.SystemDirectory, Library))) return;
            static bool Has(Func<IntPtr> version)
            {
                try { return version() != IntPtr.Zero; }
                catch (Exception ex) when (ex is EntryPointNotFoundException or DllNotFoundException or BadImageFormatException) { return false; }
            }
            // (File Explorer itself opens archives with 3.7 and later)
            string says = null;
            if (!Has(() => archive_version_string() is var text && text != IntPtr.Zero ? (IntPtr)(says = Marshal.PtrToStringAnsi(text)).Length : IntPtr.Zero)) return;
            if (!Version.TryParse(says.Substring(says.LastIndexOf(' ') + 1), out var version) || version < new Version(3, 7)) return;
            _there = true;
            _gzip = Has(archive_zlib_version);
            _bzip2 = Has(archive_bzlib_version);
            _xz = Has(archive_liblzma_version);
            _zstd = Has(archive_libzstd_version);
        }

        /// <summary>Whether a file with this ending (".7z") can be read: true; false where only ".tar" before it makes it an archive; null if not.</summary>
        internal static bool? Reads(string ending) => ending switch
        {
            ".7z" => _xz ? true : null,
            ".rar" or ".tar" or ".cab" or ".lzh" => _there ? true : null,
            ".tgz" => _gzip ? true : null,
            ".tbz" or ".tbz2" => _bzip2 ? true : null,
            ".txz" => _xz ? true : null,
            ".tzst" => _zstd ? true : null,
            ".gz" => _gzip ? false : null,
            ".bz2" => _bzip2 ? false : null,
            ".xz" => _xz ? false : null,
            ".zst" => _zstd ? false : null,
            _ => null
        };

        const string Library = "archiveint.dll";
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr archive_read_new();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_free(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_format_tar(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_format_7zip(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_format_rar(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_format_rar5(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_format_cab(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_format_lha(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_filter_gzip(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_filter_bzip2(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_filter_xz(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_support_filter_zstd(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr archive_version_string();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_open_filenames_w(IntPtr archive, string[] files, IntPtr block);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr archive_zlib_version();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr archive_bzlib_version();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr archive_liblzma_version();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr archive_libzstd_version();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_open_filename_w(IntPtr archive, string file, IntPtr block);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_next_header(IntPtr archive, out IntPtr entry);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_data_block(IntPtr archive, out byte* bytes, out IntPtr count, out long offset);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_read_has_encrypted_entries(IntPtr archive);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr archive_entry_pathname(IntPtr entry);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr archive_entry_pathname_w(IntPtr entry);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern IntPtr archive_entry_hardlink_w(IntPtr entry);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern long archive_entry_size(IntPtr entry);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern long archive_entry_mtime(IntPtr entry);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_entry_mtime_nsec(IntPtr entry);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern ushort archive_entry_filetype(IntPtr entry);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int archive_entry_is_encrypted(IntPtr entry);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern void archive_entry_fflags(IntPtr entry, out uint set, out uint clear);
    }
}
