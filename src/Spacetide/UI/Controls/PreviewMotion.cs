using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Spacetide.UI.Controls
{
    /// <summary>In Settings the samples come and go with the page. Starting and stopping WPF's presentation clock for
    /// each visit can hold up the next click. Advance the same template parts together, only while they are on show.</summary>
    public static class PreviewMotion
    {
        public static readonly DependencyProperty SampleProperty = DependencyProperty.RegisterAttached(
            "Sample", typeof(bool), typeof(PreviewMotion), new PropertyMetadata(false, Changed));
        public static bool GetSample(DependencyObject part) => (bool)part.GetValue(SampleProperty);
        public static void SetSample(DependencyObject part, bool sample) => part.SetValue(SampleProperty, sample);

        internal static T Show<T>(T part) where T : Control
        {
            SetSample(part, true);
            return part;
        }

        static readonly List<Control> Seen = new List<Control>();
        static readonly Stopwatch Since = new Stopwatch();
        static DispatcherTimer _clock;

        static void Changed(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var part = (Control)d;
            if ((bool)e.NewValue) part.IsVisibleChanged += Visible;
            else part.IsVisibleChanged -= Visible;
            Watch(part, (bool)e.NewValue && part.IsVisible);
        }

        static void Visible(object sender, DependencyPropertyChangedEventArgs e) => Watch((Control)sender, (bool)e.NewValue);

        internal static void ChoiceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is Control part && part.IsVisible && GetSample(part)) Watch(part, true);
        }

        // The hand-drawn choices already share Moving's clock. Static samples need neither.
        static bool NeedsClock(Control part) => part is ProgressBar
            ? Loading.GetMotion(part) is BarMotion.Automatic or BarMotion.Sweep or BarMotion.Blocks or BarMotion.Chomper
            : Loading.GetAnimation(part) is TaskAnimation.Spinner or TaskAnimation.Chomper or TaskAnimation.Pulse;

        static void Watch(Control part, bool visible)
        {
            if (!visible || !NeedsClock(part))
            {
                if (Seen.Remove(part) && Seen.Count == 0) _clock.Stop();
                return;
            }
            if (Seen.Contains(part)) return;
            Seen.Add(part);
            if (Seen.Count > 1) return;
            if (_clock == null)
            {
                _clock = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(15) };
                _clock.Tick += (s, e) =>
                {
                    double time = Since.Elapsed.TotalSeconds;
                    foreach (var control in Seen)
                        if (Window.GetWindow(control)?.WindowState != WindowState.Minimized) Frame(control, time);
                };
            }
            Since.Restart();
            _clock.Start();
        }

        static double ThereAndBack(double step) => 1 - Math.Abs(1 - step % 2);

        static void Frame(Control part, double time)
        {
            if (part.Template == null || VisualTreeHelper.GetChildrenCount(part) == 0) return;
            object Find(string name) => part.Template.FindName(name, part);
            if (part is ProgressBar bar)
            {
                if (Find("Runner") is ProgressRunner runner) runner.Preview(time);
                else if (Find("SweepOffset") is TranslateTransform slide)
                {
                    double step = ThereAndBack(time / 0.9);
                    if (bar.IsIndeterminate) slide.X = 70 * step;
                    else if (Find("PART_Indicator") is Border fill) fill.Opacity = 1 - 0.28 * step;
                }
            }
            else if (Find("Ring") is RingGauge ring && ring.RenderTransform is RotateTransform spin)
            {
                // The template can share a frozen transform. Only this instance should turn.
                if (spin.IsFrozen) ring.RenderTransform = spin = spin.Clone();
                spin.Angle = 360 * (time % 1.1) / 1.1;
            }
            else if (Find("First") is UIElement first)
            {
                double Dot(double delay) => 1 - 0.72 * ThereAndBack(Math.Min(0.7, Math.Max(0, time % 1 - delay)) / 0.35);
                first.Opacity = Dot(0);
                ((UIElement)Find("Second")).Opacity = Dot(0.15);
                ((UIElement)Find("Third")).Opacity = Dot(0.3);
            }
            else if (Find("Bite") is UIElement bite)
            {
                double at = time % 0.6;
                double angle = 16.5 + 15.5 * Math.Cos(at * (Math.PI / 0.3));
                ((RotateTransform)Find("UpperJaw")).Angle = -angle;
                ((RotateTransform)Find("LowerJaw")).Angle = angle;
                ((TranslateTransform)Find("BiteTravel")).X = at >= 0.42 ? 0 : -9 * Math.Min(1, at / 0.28);
                bite.Opacity = at < 0.28 ? Math.Min(1, (0.28 - at) / 0.08) : Math.Min(1, Math.Max(0, (at - 0.44) / 0.14));
            }
        }
    }
}
