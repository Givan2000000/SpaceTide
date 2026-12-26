using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace Spacetide.UI.Controls
{
    /// <summary>What is chosen on a page, at the left of the strip under it: where it is in quiet letters, its name in strong ones,
    /// then the figures that go with it, as many as there is room for.  With nothing chosen it can say how to choose.</summary>
    public sealed class ChosenLine : Decorator
    {
        const double Least = 40;   // with less room than this not even the first letters say anything

        readonly TextBlock _line = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        string _folder = "", _name = "";
        string[] _facts = Array.Empty<string>();

        public ChosenLine()
        {
            VerticalAlignment = VerticalAlignment.Center;
            _line.SetResourceReference(TextBlock.ForegroundProperty, "Text2");
            Child = _line;
        }

#if TESTS
        /// <summary>What the line says in the room it has.</summary>
        internal string Text
        {
            get
            {
                UpdateLayout();
                return new TextRange(_line.ContentStart, _line.ContentEnd).Text;
            }
        }
#endif

        /// <summary>A path, the last name in it in strong letters.</summary>
        internal void ShowPath(string path, params string[] facts)
        {
            int name = path.TrimEnd('\\').LastIndexOf('\\') + 1;
            Show(path.Substring(0, name), path.Substring(name), facts);
        }

        internal void Show(string folder, string name, params string[] facts)
        {
            (_folder, _name, _facts) = (folder ?? "", name ?? "", facts.Where(fact => !string.IsNullOrEmpty(fact)).ToArray());
            string item = _folder + _name;
            ToolTip = item.Length == 0 && _facts.Length == 0 ? null : string.Join("    ", item.Length == 0 ? _facts : _facts.Prepend(item));
            InvalidateMeasure();
        }

        // Where the room is short, figures are left out from the last, then folders after the drive, and the first figure at the end:
        // the drive, the name and its size say most, and the tip has everything.  This is worked out from the room the line is given,
        // never from the size it had: a line as wide as its text would change its own room and be fitted over and over.
        protected override Size MeasureOverride(Size room)
        {
            int facts = _facts.Length, drive = _folder.IndexOf('\\') + 1;
            string folder = _folder;
            while (room.Width >= Least && Width() > room.Width)
            {
                int next = facts > 1 || drive == 0 ? -1 : folder.IndexOf('\\', drive + (folder.Length > drive && folder[drive] == '…' ? 2 : 0));
                if (facts > 1) facts--;
                else if (next >= 0) folder = folder.Substring(0, drive) + "…" + folder.Substring(next);
                else if (facts > 0) facts--;
                else break;
            }
            if (room.Width < Least) _line.Inlines.Clear();
            _line.Measure(room);
            return _line.DesiredSize;

            double Width()
            {
                Write(folder, facts);
                _line.Measure(new Size(double.PositiveInfinity, room.Height));
                return _line.DesiredSize.Width;
            }
        }

        void Write(string folder, int facts)
        {
            var line = _line.Inlines;
            line.Clear();
            var name = new Span { FontWeight = FontWeights.SemiBold, Foreground = Theme.Live("Text") };
            if (folder.Length > 0)
            {
                name.Inlines.Add(new Run(_name));   // one path, whichever way the page is read
                line.Add(new Span { FlowDirection = FlowDirection.LeftToRight, Inlines = { new Run(folder) { Foreground = Theme.Live("Muted") }, name } });
            }
            else if (_name.Length > 0)
            {
                Reading.Set(name, _name);
                line.Add(name);
            }
            for (int i = 0; i < facts; i++)
            {
                if (line.Count > 0) line.Add(new Run("    "));
                line.AddRange(Reading.Runs(_facts[i]));
            }
        }
    }
}
