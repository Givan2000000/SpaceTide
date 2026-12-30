using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Spacetide.UI.Views
{
    // The icons of the apps, read one after the other while the list is already there.
    public partial class AppsView
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);

        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);

        // the page's own: let go of with it when the window goes to the notification area
        readonly Dictionary<string, ImageSource> _icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        async void LoadIcons(List<AppRow> rows)
        {
            if (!AppRow.Icons) return;
            using var loading = Loading.Begin(this, Words.Get("Loading app icons"));
            var work = rows.Where(r => r.Icon == null && !string.IsNullOrEmpty(r.App.DisplayIcon)).ToList();
            foreach (var r in work)
            {
                string spec = r.App.DisplayIcon;
                if (_icons.TryGetValue(spec, out var cached))
                {
                    r.Icon = cached;
                    continue;
                }
                var img = await Task.Run(() => LoadIcon(spec));
                _icons[spec] = img;
                r.Icon = img;
                if (rows != _all || !AppRow.Icons) return;   // another list by now, or they are no longer wanted
            }
        }

        static ImageSource LoadIcon(string spec)
        {
            try
            {
                string s = Environment.ExpandEnvironmentVariables(spec.Trim());
                int index = 0;
                string path = s.Trim('"');
                int comma = s.LastIndexOf(',');
                if (comma > 2 && int.TryParse(s.Substring(comma + 1).Trim(), out int idx))
                {
                    index = idx;
                    path = s.Substring(0, comma).Trim().Trim('"');
                }
                var file = new FileInfo(path);
                if (!file.Exists || ((uint)file.Attributes & Core.CloudFiles.OnlineOnly) != 0) return null;     // (an icon is not worth a download)
                var large = new IntPtr[1];
                if (ExtractIconEx(path, index, large, null, 1) == 0 || large[0] == IntPtr.Zero) return null;
                try
                {
                    var src = Imaging.CreateBitmapSourceFromHIcon(large[0], Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                    src.Freeze();
                    return src;
                }
                finally { DestroyIcon(large[0]); }
            }
            catch { return null; }
        }
    }
}
