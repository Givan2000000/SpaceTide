using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Spacetide.UI.Controls;
using Spacetide.UI.Views;

namespace Spacetide.UI
{
    // What was just done and can be undone stands in the status line, where it covers nothing, for as long as it is of use: until it is
    // undone or closed, something else can be undone, or its page is left.  Ctrl+Z is the same as its button, or else as the one a
    // page shows with what it has just done.  It means what was done last: once that is something without an Undo, only the button is left.
    public partial class MainWindow
    {
        Border _undoNote;
        TextBlock _undoText;
        Action _undo, _undoGone;
        Button _undoButton;
        object _undoPage;
        bool _undoPassed;

        internal Border UndoNote => _undo == null ? null : _undoNote;

        /// <summary>(A text box has its own Ctrl+Z as long as there is something to undo in it.)</summary>
        void WatchUndo()
        {
            Button OfPage() => (InUse as IPageBar)?.Bar?.Undo?.Invoke() is { IsVisible: true, IsEnabled: true } button ? button : null;
            CommandBindings.Add(new CommandBinding(ApplicationCommands.Undo, (s, e) =>
            {
                if (_undo != null && !_undoPassed) Undo();
                else OfPage()?.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            }, (s, e) => e.CanExecute = HostInUse.IsEnabled && (_undo != null && !_undoPassed || OfPage() != null)));
        }

        /// <param name="gone">Called when it was not used, as for the memory of what it held.</param>
        void OfferUndo(string text, Action undo, Action gone)
        {
            EndUndo();
            if (_undoNote == null)
            {
                _undoText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                var button = V.Button(Words.Get("Undo"), (s, e) => Undo());
                button.Style = V.StyleOf("StatusCommand");
                button.FontWeight = FontWeights.SemiBold;
                button.Padding = V.Space(9, 0, 9, 1);   // (its letters are heavier than those beside it, and stand on the same line)
                button.Margin = V.Space(12, 1, 1, 1);
                _undoButton = button;
                var close = V.Button(null, (s, e) => EndUndo(), "CloseButton");
                close.Width = close.Height = 22;
                DockPanel.SetDock(close, Dock.Right);
                DockPanel.SetDock(button, Dock.Right);
                _undoNote = new Border { Padding = V.Space(left: 9), Margin = V.Space(0, 1, 14, 1), Child = new DockPanel { Children = { close, button, _undoText } } };
                _undoNote.SetResourceReference(Border.BackgroundProperty, "SelectionBg");
                _undoNote.SetResourceReference(Border.CornerRadiusProperty, "ButtonCorners");
                _undoText.SetResourceReference(TextBlock.ForegroundProperty, "OnPick");
                button.SetResourceReference(BackgroundProperty, "PickBar");
                button.SetResourceReference(BorderBrushProperty, "PickBar");
                foreach (var part in new[] { button, close }) part.SetResourceReference(ForegroundProperty, "OnPick");
                _undoNote.Loaded += (s, e) => FitStatus();   // (before, it has not its full width)
                StatusFacts.Children.Insert(0, _undoNote);
            }
            (_undo, _undoGone, _undoPage, _undoPassed) = (undo, gone, InUse, false);
            _undoButton.ToolTip = Words.Get("Undo") + " (Ctrl+Z)";
            _undoText.Text = text;
            _undoText.ToolTip = text;
            _undoNote.Visibility = Visibility.Visible;
            _undoNote.BeginAnimation(OpacityProperty, Settings.Current.Animations ? new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Settings.Current.Moves(260))) : null);
            UpdateStatus();
        }

        /// <summary>Files were changed in a way that has no Undo: Ctrl+Z no longer means what was done before.</summary>
        internal void PassUndo()
        {
            if (_undo == null) return;
            _undoPassed = true;
            _undoButton.ToolTip = Words.Get("Undo");
        }

        void Undo()
        {
            var act = _undo;
            _undoGone = null;
            EndUndo();
            act?.Invoke();
        }

        /// <summary>Takes the Undo of this note back, which no longer holds.</summary>
        internal void EndUndo(string text)
        {
            if (_undo != null && _undoText.Text == text) EndUndo();
        }

        internal void EndUndo()
        {
            if (_undo == null) return;
            var gone = _undoGone;
            _undo = _undoGone = null;
            _undoPage = null;
            _undoNote.Visibility = Visibility.Collapsed;
            UpdateStatus();
            EndToast(_undoText.Text);
            gone?.Invoke();
        }
    }
}
