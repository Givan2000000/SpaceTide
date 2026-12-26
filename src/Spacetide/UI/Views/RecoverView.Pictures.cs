#if TESTS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Spacetide.Core;
using Spacetide.Core.Recover;
using Spacetide.Core.Scanning;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    // What --render shows of this page: made-up drives with deleted files in every state.  No drive is read.
    public partial class RecoverView : IRenderPrep
    {
        const long Hour = 36_000_000_000L;

        /// <summary>
        /// Poses, joined with "+": "ssd" (an SSD that erased most, with restore points), "drives" (three drives, one of which
        /// fails), "bin", "first" (the bin before any search), "first+outside" (ready to search), "photo", "zip", "damage" (the archive with the map of its bytes),
        /// "loading" (what is left of the photo is still being read), "whole", "slides" (a presentation that is there in part), "row:name", "item" (one of the bin), "unmarked", "partial" (only partial files marked), "saved", "hidden" (the notice closed),
        /// "restoring", "restoring-footer", "searching" (with "paused" or "stopping"), "find:words", "menus", "empty".
        /// "lab|folder" is the page's own check.
        /// </summary>
        public void PrepareForRender(string action)
        {
            _madeUp = true;
            Shield.Visibility = Visibility.Collapsed;   // (as an administrator, which is what the status line of the pictures says)
            if (action == "empty") return;
            if (action != null && action.StartsWith("lab|"))
            {
                LabForRender = RunLab(action.Substring(4));
                return;
            }
            _demo = true;
            var poses = new HashSet<string>((action ?? "").Split('+'));
            bool ssd = poses.Contains("ssd"), several = poses.Contains("drives"), first = poses.Contains("first");
            var volumes = several ? new[] { Drive('C', "System", false, 512), Drive('D', "Data", true, 1000), Drive('E', "Backup", true, 2000) }
                : ssd ? new[] { Drive('C', "System", false, 512) } : new[] { Drive('D', "Data", true, 1000) };
            _sources = volumes.Select(volume => new RecoverySource(volume, new[] { volume.Root })).ToArray();
            _locations = _sources;
            _target = string.Join("|", volumes.Select(volume => volume.Root));
            ShowSearchTarget();
            var main = _sources[several ? 1 : 0];
            AddItems(main);
            _binTook = TimeSpan.FromMilliseconds(21);
            if (first)
            {
                if (poses.Contains("outside")) ShowDeleted.IsChecked = true;
                ShowDriveRows();
                Rebuild();
            }
            else
            {
                AddFiles(main, ssd, several, poses.Contains("slides"));
                if (several) AddFiles(_sources[0], true, true);
                _madeUpPreview = Look;
                _searchedTarget = _target;
                _searchTook = TimeSpan.FromSeconds(several ? 14.2 : 6.8);
                _automaticChecks = true;
                _runs = _sources.Select(source => new DriveSearch(source)).ToArray();
                foreach (var run in _runs)
                {
                    run.Progress.Read.Files = run.Source.Search == null ? 0 : run.Source == main ? 184_220 : 96_304;
                    run.Progress.LatestName = run.Source.Search == null ? null : "Kitchen plans v3.pdf";
                    run.Done = true;
                    if (run.Source.Search == null) run.Error = "The device is not ready";
                }
                // (the check of a file that never ends)
                var never = new TaskCompletionSource<bool>().Task;
                if (!poses.Overlaps(new[] { "saved", "searching", "restoring", "restoring-footer" }))
                {
                    main.CheckTask = never;
                    _checkTask = never;
                    _checkPause = new WorkPause();
                }
                ShowDriveRows();
                if (poses.Contains("bin")) ShowBin.IsChecked = true; else ShowDeleted.IsChecked = true;
                Rebuild();
                RefreshScan();
            }
            Pose(poses, main);
        }

        void Pose(HashSet<string> poses, RecoverySource main)
        {
            RecoverRow Row(string name) => Enumerable.Range(0, _shown.Count).Select(i => _shown[i]).First(row => row.Name == name);
            void Choose(string name)
            {
                List.SelectedItem = Row(name);
                List.ScrollIntoView(List.SelectedItem);
            }
            foreach (string pose in poses)
                if (pose.StartsWith("find:"))
                {
                    Search.Text = pose.Substring(5);
                    _searchDelay.Stop();
                    Rebuild();
                }
            if (poses.Contains("partial"))
                foreach (string name in new[] { Photo, Archive }) Row(name).Marked = true;
            else if (!poses.Contains("bin") && !poses.Contains("first") && !poses.Contains("unmarked") && !poses.Contains("saved")) MarkListed(RecoverStates.Complete);
            if (poses.Contains("picture")) Choose("Lisbon - harbor at dusk.png");
            else if (poses.Contains("pending")) Choose("scan0012.png");
            else if (poses.Contains("photo")) Choose(Photo);
            else if (poses.Contains("zip") || poses.Contains("damage"))
            {
                if (poses.Contains("damage")) _madeUpPreview = row => null;
                Choose(Archive);
            }
            else if (poses.Contains("whole")) Choose("Budget 2025.xlsx");
            else if (poses.Contains("slides")) Choose(Slides);
            else if (poses.FirstOrDefault(pose => pose.StartsWith("row:")) is string chosen) Choose(chosen.Substring(4));
            else if (poses.Contains("item")) Choose("Old invoices");
            if (poses.Contains("loading"))
            {
                CancelPreview();
                _awaited = true;
                Hint(Words.Get("Loading"));
                PlaceDamage();
            }
            if (poses.Contains("enlarged")) ShowLarge();
            if (poses.Contains("hidden")) Notice.Hide();
            if (poses.Contains("saved")) ShowSaved();
            if (poses.Contains("restoring") || poses.Contains("restoring-footer")) ShowRestoring(poses.Contains("restoring-footer"));
            if (poses.Contains("restored")) ShowRestoredInFilm();
            if (poses.Contains("searching")) ShowSearching(main);
            if (poses.Contains("paused")) Work.PauseForRender();
            if (poses.Contains("stopping")) Work.Stopping();
            if (poses.Contains("menus")) Cli.MenuText.Write(this, List);
        }

        /// <summary>The question where to restore to (--dialog restore-to, with --dialog-target a folder typed into it).</summary>
        internal FrameworkElement WhereForRender(System.Collections.Generic.List<VolumeInfo> drives, string typed) => RestoreToDialog.ForRender(OrderOf(RowsToRestore()), drives, typed);

        static VolumeInfo Drive(char letter, string label, bool disk, long gigabytes) => new VolumeInfo
        {
            Root = letter + ":\\", Letter = letter, FileSystem = "NTFS", Label = Words.Get(label), SeekPenalty = disk, Trim = !disk, IsReady = true, TotalBytes = gigabytes << 30, FreeBytes = (gigabytes * 64 / 100) << 30,
        };

        const string Photo = "IMG_20241106_184305.jpg", Archive = "old-project-backup.zip";

        static void AddItems(RecoverySource source)
        {
            long now = DateTime.UtcNow.ToFileTimeUtc();
            void Add(string name, long bytes, double hoursAgo, string folder) => source.Bin.Items.Add(new RecycleBinList.Item
            {
                Original = source.Volume.Root + folder + "\\" + name, Size = bytes, RecycledAt = now - (long)(hoursAgo * Hour), Present = true, IsFolder = name.IndexOf('.') < 0, Note = source.Volume.Root + name,
            });
            Add("Thesis", 1_997_159_792, 0.04, @"Documents\University");
            Add("Lisbon 2024", 912_261_120, 26, @"Pictures\2024");
            Add("invoice-0412.pdf", 184_320, 75, @"Documents\Household");
            Add("Old invoices", 48_113_902, 140, @"Documents\Work");
            Add("setup-old.exe", 88_604_672, 220, "Downloads");
        }

        static void AddFiles(RecoverySource source, bool erased, bool several, bool slides = false)
        {
            const int Cluster = 4096;
            long now = DateTime.UtcNow.ToFileTimeUtc();
            var files = new DeletedFiles(64) { Root = source.Volume.Root, Folders = new List<string>(), FolderDeleted = new List<bool>() };
            var outcomes = new List<(int File, Recovery.Outcome Outcome)>();
            string pointDay = Format.MonthDay(DateTime.Now.AddDays(-2));
            int Add(string name, long bytes, double hoursAgo, string folder, bool deletedKnown, Recovery.Outcome outcome)
            {
                string at = source.Volume.Root + folder;
                int parent = files.Folders.IndexOf(at);
                if (parent < 0)
                {
                    parent = files.Folders.Count;
                    files.Folders.Add(at);
                    files.FolderDeleted.Add(false);
                }
                long when = now - (long)(hoursAgo * Hour), changed = deletedKnown ? when - 40 * Hour : when;
                int i = files.Add(files.Count + 100, parent, 0, files.StoreName(name), name.Length, bytes, bytes, changed, changed - Hour, files.Count, 0, DeletedFiles.Clusters);
                files.DeletedAt[i] = deletedKnown ? when : 0;
                files.Written[i] = bytes;
                files.Class[i] = Verdict.AllFree;
                if (outcome != null)
                {
                    outcome.Bytes = outcome.Written = bytes;
                    outcomes.Add((i, outcome));
                }
                return i;
            }
            Recovery.Outcome Of(Proof proof, string what = "") => new Recovery.Outcome { Proof = erased && proof != Proof.InRecord ? Proof.Erased : proof, What = erased && proof != Proof.InRecord ? "only zeros remain of it" : what };
            Recovery.Outcome InPoint(bool asDeleted) => new Recovery.Outcome
            {
                Proof = Proof.RestorePoint, OnDrive = "only zeros remain of it", What = asDeleted ? "a restore point has a copy with the same size and date" : "a restore point has an earlier version",
                Copy = new RestorePoints.Copy { AsDeleted = asDeleted, From = new RestorePoints.Point { Made = DateTime.UtcNow.AddDays(-2).ToFileTimeUtc() } },
            };
            Recovery.Outcome Part(string kind, Salvage.Left left, long[] lost, params long[] zeros)
            {
                var blanks = new FileChecks.Blanks(Cluster);
                foreach (long at in zeros) blanks.Add(at / Cluster * Cluster);
                return new Recovery.Outcome { Proof = Proof.Partly, Kind = kind, Left = left, Share = left.Share, Blanks = blanks, Unavailable = lost, What = "part of it was written over or erased" };
            }
            Add("Budget 2025.xlsx", 84_210, 0.4, @"Documents\Household", true, erased ? InPoint(true) : Of(Proof.EveryByte));
            Add("Thesis - final draft.docx", 2_480_113, 0.4, @"Documents\University", true, erased ? InPoint(false) : Of(Proof.EveryByte));
            Add("IMG_20241106_184212.jpg", 4_812_330, 0.5, @"Pictures\2024\Lisbon", true, Of(Proof.Structure));
            Add("IMG_20241106_184219.jpg", 5_120_872, 0.5, @"Pictures\2024\Lisbon", true, Of(Proof.Structure));
            Add(Photo, 4_655_190, 0.5, @"Pictures\2024\Lisbon", true, erased ? Of(Proof.Erased)
                : Part("jpeg", new Salvage.Left { Kept = 81, Of = 100, Share = 81, What = "JPEG picture: the top 81% of it; the rest is gray" }, new long[] { 3_772_416, 4_018_176 }, 4_505_600));
            if (slides) Add(Slides, 17_204_881, 0.5, @"Documents", true, Part("zip", new Salvage.Left { Kept = 60, Of = 66, Share = 90, What = "ZIP archive: 60 of its 66 entries are whole, each proven by its check sum" },
                new long[] { 4_718_592, 5_242_880, 11_534_336, 12_058_624 }));
            Add("Lisbon - harbor at dusk.png", 9_340_556, 0.5, @"Pictures\2024\Lisbon", true, Of(Proof.EveryByte));
            Add("VID_20241106_190455.mp4", 1_288_490_188, 0.6, @"Pictures\2024\Lisbon", true, Of(Proof.Structure));
            Add("notes.txt", 412, 1.2, "Documents", true, Of(Proof.InRecord));
            if (several && erased) goto Done;
            Add("Tax return 2024.pdf", 1_203_998, 2.5, @"Documents\Household", true, erased ? InPoint(true) : Of(Proof.Structure));
            Add("interview-recording.wav", 188_412_044, 3, "Recordings", true, Of(Proof.Structure));
            Add(Archive, 734_003_201, 26, "Backups", false, Part("zip", new Salvage.Left { Kept = 2411, Of = 2480, Share = 97, What = "ZIP archive: 2,411 of its 2,480 entries are whole, each proven by its check sum" },
                new long[] { 212_017_152, 223_174_656, 387_973_120, 396_361_728, 602_931_200, 609_222_656 }));
            Add("camera-card-copy.avi", 1_844_220_928, 27, "Videos", false, Of(Proof.Broken, "does not begin as a file of its type does"));
            Add("database.bak", 52_428_800, 30, "Backups", false, Of(Proof.NoCheck));
            int checking = Add("Kitchen plans v3.pdf", 3_887_120, 49, @"Documents\House", false, null);
            Add("song-ideas.flac", 41_200_776, 72, @"Music\Drafts", false, null);
            Add("Garden - before.jpg", 3_911_204, 96, @"Pictures\2024\Garden", false, null);
            Add("Garden - after.jpg", 4_207_518, 96, @"Pictures\2024\Garden", false, null);
            Add("Insurance letter.pdf", 288_402, 120, @"Documents\Household", false, null);
            Add("Recipes.docx", 96_118, 170, "Documents", false, null);
            Add("Birthday 2024.mov", 2_644_118_530, 200, @"Videos\Family", false, null);
            Add("scan0012.png", 6_120_044, 260, @"Documents\Scans", false, null);
            Add("scan0013.png", 5_982_310, 260, @"Documents\Scans", false, null);
            Add("Club members.xlsx", 44_870, 300, @"Documents\Club", false, null);
            Add("presentation - final.pptx", 18_340_222, 340, @"Documents\Work", false, null);
            Add("podcast-episode-41.mp3", 62_118_400, 410, "Recordings", false, null);
            Add("Flat - floor plan.pdf", 1_944_730, 480, @"Documents\House", false, null);
            Add("old-phone-backup.7z", 3_388_114_022, 700, "Backups", false, null);
        Done:
            var points = new RestorePoints();
            if (erased) for (int day = 2; day < 30; day += 9) points.Add("made up", DateTime.UtcNow.AddDays(-day));
            source.Search = DeletedSearch.From(new NtfsMftScanner.DeletedScan { Files = files, ClusterSize = Cluster });
            source.Search.Points = points;
            source.Candidates = Enumerable.Range(0, files.Count).OrderByDescending(files.DeletedOrModified).ToList();
            source.CouldBeWhole = files.Count - 1;
            source.LostPart = 1;
            foreach (var (file, outcome) in outcomes) source.RememberCheck(file, outcome);
            if (files.Count > 20) source.SetState(files.IndexOfRecord(113), RecoverState.Checking);
        }

        // ------------------------------------------------------------------ what a partial file looks like

        static RecoveryPreview Look(RecoverRow row) =>
            row.Name == "Lisbon - harbor at dusk.png" ? new RecoveryPreview { Picture = DrawnPhoto() } :
            row.Name == Photo ? new RecoveryPreview { Picture = DrawnPhoto(), Top = 0.81 } : row.Name == Archive ? new RecoveryPreview { Entries = DrawnArchive() } :
            row.Name == "Budget 2025.xlsx" ? DrawnDocument("xl/sharedStrings.xml", 21_000, "xl/worksheets/sheet{0}.xml", 6, 34_000, -1, "xl/media/image{0}.png", 0) :
            row.Name == Slides ? DrawnDocument(null, 0, "ppt/slides/slide{0}.xml", 38, 14_000, 9, "ppt/media/image{0}.jpeg", 24) :
            row.Name == "notes.txt" ? new RecoveryPreview { Text = "Lisbon, to do\n- book the ferry to Cacilhas\n- ask Ana about the harbor walk\n- charge the camera" } : null;

        const string Slides = "Trip to Lisbon.pptx";

        /// <summary>A workbook or a presentation; every so many of its sheets or slides is missing, and as many of its pictures.</summary>
        static RecoveryPreview DrawnDocument(string text, long letters, string page, int pages, int bytes, int gone, string picture, int pictures)
        {
            var chance = new Random(3);
            var entries = new List<(string Name, long Bytes, bool Missing)>();
            if (text != null) entries.Add((text, letters, false));
            for (int i = 1; i <= pages; i++) entries.Add((string.Format(page, i), bytes / 2 + chance.Next(bytes), i % gone == 0 && gone > 0));
            for (int i = 1; i <= pictures; i++) entries.Add((string.Format(picture, i), 200_000 + chance.Next(900_000), i % gone == 0));
            foreach (var (name, size) in new[] { ("theme/theme1.xml", 8_400), ("styles.xml", 11_200), ("docProps/core.xml", 700), ("[Content_Types].xml", 1_900) }) entries.Add((name, size, false));
            return new RecoveryPreview { Document = true, Entries = entries.ToArray(), WordsIn = i => entries[i].Name.Contains("sheet1.") ? "Household · January · February · March\nRent · 950 · 950 · 950\nGroceries · 412 · 388 · 431" : null };
        }

        static (string, long, bool)[] DrawnArchive()
        {
            var chance = new Random(4);
            var entries = new List<(string Name, long Bytes, bool Missing)>();
            void Folder(string name, string type, int count, double megabytes, int missing)
            {
                var sizes = Enumerable.Range(0, count).Select(i => 0.12 + Math.Pow(chance.NextDouble(), 3)).ToArray();
                double sum = sizes.Sum();
                var gone = new HashSet<int>();
                while (gone.Count < missing) gone.Add(chance.Next(count));
                for (int i = 0; i < count; i++) entries.Add(($"project/{name}/{name.TrimEnd('s')}_{i + 1:000}.{type}".Substring(8), (long)(sizes[i] / sum * megabytes * (1 << 20)), gone.Contains(i)));
            }
            Folder("renders", "mov", 40, 268, 3);
            Folder("photos", "jpg", 640, 196, 24);
            Folder("audio", "wav", 60, 92, 0);
            Folder("source", "cs", 1240, 78, 11);
            Folder("docs", "docx", 500, 66, 31);
            return entries.ToArray();
        }

        /// <summary>An evening at the sea, as a photo.</summary>
        static byte[] DrawnPhoto()
        {
            const int W = 1280, H = 860, Sea = 520;
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                Color C(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                foreach (var (at, rgb) in new[] { (0.0, 0x2A2350u), (0.45, 0x8A4A86u), (0.8, 0xE98A62u), (1.0, 0xFFC977u) }) sky.GradientStops.Add(new GradientStop(C(rgb), at));
                dc.DrawRectangle(sky, null, new Rect(0, 0, W, Sea));
                var sun = new RadialGradientBrush(C(0xFFF3C4), Color.FromArgb(0, 0xFF, 0xD0, 0x80));
                dc.DrawEllipse(sun, null, new Point(830, Sea - 40), 190, 150);
                dc.DrawEllipse(new SolidColorBrush(C(0xFFF1C2)), null, new Point(830, Sea - 40), 34, 34);
                var chance = new Random(9);
                for (int i = 0; i < 26; i++)
                    dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(46, 0xFF, 0xB8, 0xA0)), null, new Point(chance.Next(W), 60 + chance.Next(300)), 60 + chance.Next(150), 5 + chance.Next(12));
                var sea = new LinearGradientBrush(C(0xE99A6A), C(0x2B2148), 90);
                dc.DrawRectangle(sea, null, new Rect(0, Sea, W, H - Sea));
                Geometry Shape(string path) => Geometry.Parse(path);
                dc.DrawGeometry(new SolidColorBrush(C(0x4A2B55)), null, Shape("M0,520 L0,440 C120,410 220,470 340,462 C420,456 470,500 560,520 Z"));
                dc.DrawGeometry(new SolidColorBrush(C(0x6B3D66)), null, Shape("M900,520 C1000,470 1100,480 1280,440 L1280,520 Z"));
                for (int i = 0; i < 90; i++)
                {
                    double y = Sea + 8 + Math.Pow(chance.NextDouble(), 1.6) * (H - Sea), wide = 20 + (y - Sea) * 0.35;
                    dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(70, 0xFF, 0xD5, 0x90)), null, new Rect(830 - wide / 2 + (chance.NextDouble() - 0.5) * (y - Sea + 60), y, wide, 2.5));
                }
                var dark = new SolidColorBrush(C(0x1C1530));
                dc.DrawGeometry(dark, null, Shape("M480,600 L600,600 L575,628 L505,628 Z M540,596 L540,400 L612,590 Z M532,596 L532,430 L486,590 Z"));
            }
            var picture = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32);
            picture.Render(drawing);
            var encoder = new JpegBitmapEncoder { QualityLevel = 88 };
            encoder.Frames.Add(BitmapFrame.Create(picture));
            using var bytes = new MemoryStream();
            encoder.Save(bytes);
            return bytes.ToArray();
        }

        // ------------------------------------------------------------------ work that runs, and what came of it

        void ShowSaved()
        {
            var rows = new List<RecoverRow>();
            foreach (string name in new[] { Photo, Archive })
            {
                var row = Enumerable.Range(0, _shown.Count).Select(i => _shown[i]).First(r => r.Name == name);
                row.Source.SetState(row.Key, RecoverState.SavedInPart);
                row.Set(RecoverState.SavedInPart, row.StateTip, row.Share);
                row.Source.Outcomes[row.Key].Path = @"E:\Rescued\" + name;
                rows.Add(row);
            }
            SavedFiles.Note = "These files were only partly recovered.\r\nThe notes below describe what could be saved from each file.\r\n\r\nPictures\\2024\\Lisbon\\" + Photo +
                "\r\n    Rebuilt from the parts that could be read. JPEG picture: the top 81% of it; the rest is gray.\r\n    Unavailable from byte 3,772,416 to 4,018,175 (245,760 bytes)\r\n    Reads as zero from byte 4,505,600 to 4,509,695 (4,096 bytes)\r\n\r\nBackups\\" + Archive +
                "\r\n    Rebuilt from the parts that could be read. ZIP archive: 2,411 of its 2,480 entries are whole, each proven by its check sum.\r\n    Unavailable from byte 212,017,152 to 223,174,655 (11,157,504 bytes)";
            _saved = new SavedFiles(_main, rows, 0, 2, @"E:\Rescued", TimeSpan.FromSeconds(4.1), row => LookOf(row, default), () => { });
            _columns.ContentChanged();
            UpdateBar();
        }

        void ShowRestoring(bool minimized)
        {
            // a film that lies in three pieces, the second being written; a stretch of it is another file's now
            var busy = _main.ShowBusy("recover", string.Format(Words.Get("Restoring {0} files to {1}"), 9, @"E:\Rescued"), () => { }, pause: new WorkPause(),
                about: Words.Get("Each file is read from the drive it was deleted from and written to the folder you chose. Nothing is written to that drive."));
            var items = RowsToRestore().Select((row, i) => new BusyItem(i, row.Name, row.Name, false)).ToArray();
            busy.ShowItems(items, (item, hold) => { }, item => { });
            if (Spacetide.Cli.DemoTree.FilmLines != null) { ShowRestoringInFilm(busy, items); return; }
            foreach (var item in items)
                if (item.Index < 5) item.Show(Words.Get("Restored"), "Done", -1, true);
                else if (item.Index == 5) item.Show(0.62.ToString("P0"), "", 0.62, false, committed: true);
                else if (item.Index == 7) item.Show(Words.Get("Paused"), "Held", -1, false);
                else item.Show(Words.Get("Waiting"), "", -1, false);
            busy.ItemsShown();
            busy.Update(null, 0.41, string.Format(Words.Get("{0} of {1} restored, working on {2}"), 5, 9, "VID_20241106_190455.mp4"));
            var bar = busy.Bar;
            bar.Show(new long[] { 420, 610, 170 }, new long[] { 905, 960 });
            bar.Fill(0.62);
            busy.BarSays(string.Format(Words.Get("{0} of {1} (piece {2} of {3})"), Format.Bytes(744L << 20), Format.Bytes(1_288_490_188), 2, 3) + ". " + Words.Get("Marked bytes were unavailable on the drive."));
            _work = new TaskCompletionSource<bool>().Task;
            busy.Holds(Searches, RestoreHold);
            UpdateBar();
            if (minimized) busy.Minimize();
        }

        /// <summary>For a film: nearly done and nothing was missing. The mouse wheel lets it finish, as a real one does.</summary>
        void ShowRestoringInFilm(BusyCard busy, BusyItem[] items)
        {
            var last = items[items.Length - 1];
            const long all = 1_503_238_553, size = 180L << 20;
            void Reach(double share)
            {
                last.Show(Format.Done(share), "", share, false, committed: true);
                busy.Update(null, (all - size * (1 - share)) / all, string.Format(Words.Get("{0} of {1} restored, working on {2}"), items.Length - 1, items.Length, last.Name));
                busy.Bar.Fill(share);
                busy.BarSays(string.Format(Words.Get("{0} of {1}"), Format.Bytes((long)(size * share)), Format.Bytes(size)));
            }
            foreach (var item in items) if (item != last) item.Show(Words.Get("Restored"), "Done", -1, true);
            busy.Bar.Show(new[] { size }, new long[0]);
            Reach(0.35);
            busy.ItemsShown();
            _work = new TaskCompletionSource<bool>().Task;
            var tick = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
            var clock = new System.Diagnostics.Stopwatch();
            tick.Tick += (_, __) =>
            {
                double share = 0.35 + clock.Elapsed.TotalSeconds / 1.8;
                if (share < 1) { Reach(share); return; }
                tick.Stop();
                last.Show(Words.Get("Restored"), "Done", -1, true);
                busy.ItemsShown();
            };
            _main.PreviewMouseWheel += (_, e) => { e.Handled = true; if (clock.IsRunning) return; clock.Start(); tick.Start(); };
        }

        void ShowRestoredInFilm()
        {
            var rows = RowsToRestore().ToList();
            foreach (var row in rows) { row.Source.SetState(row.Key, RecoverState.Restored); row.Set(RecoverState.Restored, "", 1); }
            _saved = new SavedFiles(_main, rows, rows.Count, 0, @"E:\Rescued", TimeSpan.FromSeconds(3.2), row => LookOf(row, default), () => { });
            _columns.ContentChanged();
            UpdateBar();
        }

        void ShowSearching(RecoverySource source)
        {
            // the drive as far as the search has come, with a mark where each file was found
            string title = string.Format(Words.Get("Searching the free space of {0}"), source.Volume.Root);
            _work = new TaskCompletionSource<bool>().Task;
            Work.Begin(title, () => { }, new WorkPause());
            _space = new SpaceSearch(source.Volume, source.Volume.TotalBytes);
            var chance = new Random(5);
            string[] types = { "jpg", "pdf", "png", "mp3", "docx", "mp4", "zip", "txt" };
            for (int i = 0; i < 37; i++) _space.Found(chance.NextDouble() * 0.46, types[chance.Next(types.Length)], (long)(Math.Pow(chance.NextDouble(), 4) * 90_000_000) + 40_000, chance.Next(4) == 0 ? 2 + chance.Next(3) : 1);
            _space.Reached(0.46, 37);
            Work.Report(ToolList.Count(37, "file found", "files found"), 0.46, string.Format(Words.Get("{0} of {1} of the drive searched"), Format.Bytes(source.Volume.TotalBytes * 46 / 100), Format.Bytes(source.Volume.TotalBytes)),
                Words.Get("Stop keeps everything found so far."));
            var activity = _main.StartActivity("recover", title, () => { });
            activity.Report(title, 0.46, done: ToolList.Count(37, "file found", "files found"), time: string.Format(Words.Get("about {0} left"), "12 min"));
            UpdateBar();
        }
    }
}
#endif
