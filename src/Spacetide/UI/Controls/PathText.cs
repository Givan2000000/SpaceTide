using System;
using System.Windows;
using System.Windows.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>
    /// A path on one line: its folder quiet, its name plain.  Where the room is short, folders in the middle of the path leave,
    /// never the name: "C:\Users\…\2023\VID_20231129.mp4".
    /// </summary>
    public sealed class PathText : Panel
    {
        public static readonly DependencyProperty PathProperty = DependencyProperty.Register(nameof(Path), typeof(string), typeof(PathText),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure, (d, e) => ((PathText)d).Read()));
        public string Path { get => (string)GetValue(PathProperty); set => SetValue(PathProperty, value); }

        /// <summary>All of it for the tip, where only a part of the path is shown.</summary>
        public static readonly DependencyProperty FullProperty = DependencyProperty.Register(nameof(Full), typeof(string), typeof(PathText),
            new FrameworkPropertyMetadata(null, (d, e) => ((PathText)d).Read()));
        public string Full { get => (string)GetValue(FullProperty); set => SetValue(FullProperty, value); }

        /// <summary>How far it may go on past its own place, where nothing is written beside it.</summary>
        public static readonly DependencyProperty MoreProperty = DependencyProperty.Register(nameof(More), typeof(double), typeof(PathText),
            new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));
        public double More { get => (double)GetValue(MoreProperty); set => SetValue(MoreProperty, value); }

        readonly TextBlock _folder = new TextBlock(), _name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        string[] _parts = Array.Empty<string>();   // the folders, the drive or share first
        string _whole = "";

        public PathText()
        {
            FlowDirection = FlowDirection.LeftToRight;
            Background = System.Windows.Media.Brushes.Transparent;   // (its tip shows between the letters too)
            _folder.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            _name.SetResourceReference(TextBlock.ForegroundProperty, "Text");
            Children.Add(_folder);
            Children.Add(_name);
        }

        /// <summary>A folder beside or below what lies in it: all in one colour, named by the theme.  Its tip is the row's.</summary>
        public string Ink
        {
            get => _ink;
            set
            {
                _ink = value;
                _folder.SetResourceReference(TextBlock.ForegroundProperty, value);
                _name.SetResourceReference(TextBlock.ForegroundProperty, value);
            }
        }
        string _ink;

        /// <summary>The name in the weight of what it stands for.</summary>
        public FontWeight NameWeight { get => _name.FontWeight; set => _name.FontWeight = value; }

        /// <summary>Not one path but words, or several paths: read from the start, and cut at the end.</summary>
        public bool Plain { get; set; }

        /// <summary>Copies often share the first folders and the file name. Leave more room for the folders nearest the file.</summary>
        public bool PreferParents { get; set; }

        void Read()
        {
            string path = Path ?? "";
            if (Plain)
            {
                (_whole, _root, _parts, _name.Text) = ("", "", Array.Empty<string>(), path);
                return;
            }
            int cut = path.LastIndexOf('\\', Math.Max(0, path.Length - 2)) + 1;
            _whole = path.Substring(0, cut);
            _name.Text = path.Substring(cut);
            int root = RootEnd(_whole);
            _parts = root == 0 ? Array.Empty<string>() : _whole.Substring(root).Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            _root = _whole.Substring(0, root);
            if (_ink == null) ToolTip = Full ?? path;
        }

        string _root = "";

        /// <summary>How much of a folder's path is its drive or share: "C:\", "\\server\share\".  Nothing where it is a server alone,
        /// as the place a Linux distro lies in: "\\wsl.localhost\".</summary>
        internal static int RootEnd(string folder)
        {
            if (!folder.StartsWith(@"\\", StringComparison.Ordinal)) return folder.IndexOf('\\') + 1;
            int server = folder.IndexOf('\\', 2);
            return server < 0 ? 0 : folder.IndexOf('\\', server + 1) + 1;
        }

        // The first folders and the last ones stay as long as they can: they say where it is and what it belongs to.
        string Without(int middle)
        {
            int kept = _parts.Length - middle, first = kept / (PreferParents ? 4 : 2);
            string start = _root + (first == 0 ? "" : string.Join("\\", _parts, 0, first) + "\\");
            int last = kept - first;
            return start + "…\\" + (last == 0 ? "" : string.Join("\\", _parts, _parts.Length - last, last) + "\\");
        }

        protected override Size MeasureOverride(Size available)
        {
            var open = new Size(double.PositiveInfinity, available.Height);
            _name.Measure(open);
            double all = available.Width + More, room = all - _name.DesiredSize.Width;
            double Width(string text)
            {
                if (_folder.Text != text) _folder.Text = text;
                _folder.Measure(open);
                return _folder.DesiredSize.Width;
            }
            // what is surely too long is not laid out: a list scrolls through many of these
            var letters = LetterWidths.Of(_folder);
            int middle = 0;
            string shown = _whole;
            while (middle < _parts.Length && letters[shown] > room * 1.03 + 2) shown = Without(++middle);
            double folder = Width(shown);
            while (folder > room && middle < _parts.Length) folder = Width(Without(++middle));
            if (folder > room) folder = 0;   // not even "C:\…\": the name alone, and the whole path in the tip
            _folder.Visibility = folder > 0 || _whole.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            double name = Math.Min(_name.DesiredSize.Width, Math.Max(0, all - folder));
            if (name < _name.DesiredSize.Width) _name.Measure(new Size(name, available.Height));
            (_shown, _named) = (folder, name);
            return new Size(Math.Min(available.Width, folder + name), Math.Max(_folder.DesiredSize.Height, _name.DesiredSize.Height));
        }

        double _shown, _named;

        protected override Size ArrangeOverride(Size final)
        {
            // where the page is read from the right, the path ends at the right edge and goes on past the left one
            double start = VisualParent is FrameworkElement { FlowDirection: FlowDirection.RightToLeft } ? final.Width - _shown - _named : 0;
            _folder.Arrange(new Rect(start, 0, _shown, final.Height));
            _name.Arrange(new Rect(start + _shown, 0, _named, final.Height));
            return final;
        }
    }
}
