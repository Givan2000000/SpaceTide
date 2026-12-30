using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    /// <summary>What a person put on an item, beside its name: a dot in the color of its label, a small sheet where it has a note.</summary>
    public sealed class LabelMark : ItemIcon
    {
        public static readonly DependencyProperty OfProperty = DependencyProperty.Register(nameof(Of), typeof(object), typeof(LabelMark),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure, (d, e) => ((LabelMark)d).Take(e.NewValue as Labels.Mark)));
        public object Of { get => GetValue(OfProperty); set => SetValue(OfProperty, value); }

        /// <summary>It stands in the corner of a picture: an edge tells it from any color there.</summary>
        public bool Edged
        {
            get => HorizontalAlignment == HorizontalAlignment.Right;
            set
            {
                HorizontalAlignment = value ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                VerticalAlignment = value ? VerticalAlignment.Bottom : VerticalAlignment.Center;
            }
        }

        static readonly Geometry Sheet = Geometry.Parse("F0 M2,1.5H10V8L7.5,10.5H2ZM3.7,3.7H8.3V4.9H3.7ZM3.7,6.2H8.3V7.4H3.7Z");
        bool _any, _noted;

        void Take(Labels.Mark mark)
        {
            _noted = mark?.Note.Length > 0;
            _any = _noted || mark?.Color > 0;
            Symbol = _any ? ItemSymbol.Label(mark.Color) : null;
            ToolTip = _noted ? mark.Note : _any ? Words.Get(Labels.Colors[mark.Color]) : null;
        }

        protected override Size MeasureOverride(Size available) => _any ? new Size(12, 12) : new Size();

        protected override void OnRender(DrawingContext dc)
        {
            if (!_any) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
            var edge = Edged ? new Pen(V.Res("CardBg"), 2.5) : null;
            if (_noted)
            {
                if (edge != null) dc.DrawGeometry(edge.Brush, edge, Sheet.GetOutlinedPathGeometry());
                dc.DrawGeometry(Fill, null, Sheet);
            }
            else dc.DrawEllipse(Fill, edge, new Point(6, 6), 4.5, 4.5);
        }

        /// <summary>The colors in one line of a menu, and what goes with them.</summary>
        internal static void AddTo(PageMenu menu, MainWindow main, string[] paths, bool folders, PageMenu details = null)
        {
            var marks = Array.ConvertAll(paths, Labels.Of);
            int now = marks.All(mark => (mark?.Color ?? 0) == (marks[0]?.Color ?? 0)) ? marks[0]?.Color ?? 0 : -1;
            var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = Reading.Flow };
            var line = new MenuItem { Header = row, Style = V.StyleOf("MenuLine") };
            AutomationProperties.SetName(line, Words.Get("Color"));
            int at = Math.Max(0, now);
            void Choose(int color)
            {
                if (line.Parent is ContextMenu whole) whole.IsOpen = false;
                Labels.Set(paths, mark => mark.Color = color);
            }
            for (int i = 0; i < Labels.Colors.Length; i++)
            {
                int color = i;
                var swatch = new RadioButton { Style = V.StyleOf("Swatch"), IsChecked = i == now, Focusable = false, GroupName = "label", ToolTip = Words.Get(Labels.Colors[i]) };
                if (i > 0) swatch.SetResourceReference(Control.BackgroundProperty, "Label" + i);
                else
                {
                    swatch.SetResourceReference(Control.BackgroundProperty, "Elevated");
                    swatch.Content = V.Icon("IcClose", 8, V.Res("Text2"));
                }
                AutomationProperties.SetName(swatch, Words.Get(Labels.Colors[i]));
                swatch.Click += (s, e) => Choose(color);
                row.Children.Add(swatch);
            }
            // (the arrows go along the colors and Enter takes one: the line is one entry of the menu)
            line.PreviewKeyDown += (s, e) =>
            {
                int way = e.Key == Key.Right ? 1 : e.Key == Key.Left ? -1 : 0;
                if (way == 0) return;
                at = (at + way * (Reading.Flow == FlowDirection.RightToLeft ? -1 : 1) + row.Children.Count) % row.Children.Count;
                ((RadioButton)row.Children[at]).IsChecked = true;
                e.Handled = true;
            };
            line.Click += (s, e) => Choose(at);
            menu.Items.Insert(0, line);
            menu.Items.Insert(1, new Separator());
            menu = details ?? menu;

            string noted = paths.Length == 1 ? marks[0]?.Note : null;
            menu.Line();
            if (paths.Length == 1) menu.Add(Words.Get("Note…"), () => Note(main, paths[0], noted), "IcText", tip: string.IsNullOrEmpty(noted) ? null : noted);
            if (!folders) return;
            var signs = menu.Sub(Words.Get("Folder icon"), "IcFolder");
            int sign = marks.All(mark => (mark?.Sign ?? 0) == (marks[0]?.Sign ?? 0)) ? marks[0]?.Sign ?? 0 : -1;
            for (int i = 0; i < (int)FileCategory.Folder; i++)
            {
                int kind = i;
                var entry = signs.Add(i == 0 ? Words.Get("None") : Words.Get(FileTypes.Name((FileCategory)i)), () => Labels.Set(paths, mark => mark.Sign = kind));
                if (i == sign) { entry.IsCheckable = true; entry.IsChecked = true; }
                else entry.Icon = new ItemIcon { Symbol = ItemSymbol.Labelled(new Labels.Mark { Color = marks[0]?.Color ?? 0, Sign = i }) };
            }
        }

        static void Note(MainWindow main, string path, string now)
        {
            var window = Dialogs.NewWindow(main, string.Format(Words.Get("Note on {0}"), NameText.Shorter(FilePanel.NameOf(path), 40)));
            var text = new TextBox { Text = now ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 130, MaxLength = 4000, VerticalContentAlignment = VerticalAlignment.Top, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            AutomationProperties.SetName(text, window.Title);
            var cancel = V.Button(Words.Get("Cancel"), (s, e) => window.Close());
            cancel.IsCancel = true;
            var save = V.Button(Words.Get("Save"), (s, e) =>
            {
                Labels.Set(new[] { path }, mark => mark.Note = text.Text.Trim());
                window.Close();
            }, "Primary");
            text.PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.Control) return;
                e.Handled = true;
                save.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            };
            window.Loaded += (s, e) =>
            {
                text.Focus();
                text.CaretIndex = text.Text.Length;
            };
            Dialogs.Fill(window, 380, new UIElement[] { text }, new[] { cancel, save });
            Dialogs.ShowModal(window);
        }
    }
}
