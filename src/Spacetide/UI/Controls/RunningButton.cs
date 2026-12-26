using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Spacetide.UI.Controls
{
    // Keep the start button under the pointer and focused while its job is running or queued.
    // Its ordinary click handler already guards against starting the same job twice.
    internal sealed class RunningButton : IDisposable
    {
        readonly Button _button;
        readonly object _content, _tip, _label;
        readonly double _width;
        readonly HorizontalAlignment _aligned;
        readonly Action _stop;
        readonly CancellationTokenRegistration _registration;
        bool _disposed;

        internal RunningButton(Button button, CancellationTokenSource source, string label, Action stop = null)
        {
            _button = button;
            _content = button.Content;
            _tip = button.ToolTip;
            _width = button.Width;
            _stop = stop ?? source.Cancel;
            _aligned = button.HorizontalContentAlignment;
            if (button.ActualWidth > 0) button.Width = button.ActualWidth;
            // (at the right end of a line, without a plate, the shorter word stays at that end)
            if (button.HorizontalAlignment == HorizontalAlignment.Right) button.HorizontalContentAlignment = HorizontalAlignment.Right;
            button.Content = button.ToolTip = _label = label;
            button.IsEnabled = true;
            button.Click += Click;
            _registration = source.Token.Register(() =>
            {
                if (button.Dispatcher.CheckAccess()) Stopping();
                else button.Dispatcher.BeginInvoke(new Action(Stopping));
            });
        }

        /// <summary>A question before anything runs is asked over the button as it was: there is nothing to stop yet.</summary>
        internal bool Asked(Func<bool> question)
        {
            (_button.Content, _button.ToolTip) = (_content, _tip);
            try { return question(); }
            finally { if (!_disposed) _button.Content = _button.ToolTip = _label; }
        }

        void Click(object sender, RoutedEventArgs e) => _stop();

        void Stopping()
        {
            if (_disposed) return;
            _button.IsEnabled = false;
            _button.Content = Words.Get("Stopping…");
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _registration.Dispose();
            _button.Click -= Click;
            _button.Content = _content;
            _button.ToolTip = _tip;
            _button.Width = _width;
            _button.HorizontalContentAlignment = _aligned;
            // The pane owns eligibility when the job finishes (the location can have changed).
        }
    }
}
