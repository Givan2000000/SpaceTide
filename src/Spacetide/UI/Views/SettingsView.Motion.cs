using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Spacetide.UI.Controls;

namespace Spacetide.UI.Views
{
    public sealed partial class SettingsView
    {
        /// <summary>Motion: what moves on screen, and what shows that something works.</summary>
        void AddMotion(Panel page)
        {
            page.Children.Add(Section("Movement",
                Row("Animations", SystemParameters.ClientAreaAnimation ? null
                        : "Animations are off in Windows. Choose Short or Normal to see them here.",
                    Choice("movement", S.Movement, v => S.Movement = v, (Words.Get("Same as Windows"), Movement.Windows), (Words.Get("Off"), Movement.Off),
                        (Words.Get("Short"), Movement.Short), (Words.Get("Normal"), Movement.Normal))),
                Row("Moving charts", "The picture moves while files are being copied.",
                    Toggle(S.MovingCharts, v => S.MovingCharts = v)),
                Row("Cleanup", "Items are washed away as you get their space back.",
                    Toggle(S.WashAway, v => S.WashAway = v))));
            page.Children.Add(Section("While a task is running",
                Wide("Task animation", Tiles("taskanimation", 76, S.Animation, v =>
                {
                    S.Animation = v;
                    _main.ApplyTaskAnimation();
                }, new[]
                {
                    (Words.Get("Spinner"), TaskAnimation.Spinner), (Words.Get("Chomper"), TaskAnimation.Chomper), (Words.Get("Pulse"), TaskAnimation.Pulse), (Words.Get("Tide"), TaskAnimation.Tide),
                    (Words.Get("Orbit"), TaskAnimation.Orbit), (Words.Get("Bars"), TaskAnimation.Bars), (Words.Get("Still"), TaskAnimation.Still),
                }.Select(o => (o.Item1, o.Item2, TaskSample(o.Item2)))), "Shown next to every running task."),
                Wide("Progress bars", Tiles("progress", 112, S.ProgressStyle, v =>
                {
                    S.ProgressStyle = v;
                    _main.ApplyTaskAnimation();
                }, new[]
                {
                    (Words.Get("Automatic"), BarMotion.Automatic), (Words.Get("Sweep"), BarMotion.Sweep), (Words.Get("Tide"), BarMotion.Tide), (Words.Get("Segments"), BarMotion.Segments),
                    (Words.Get("Blocks"), BarMotion.Blocks), (Words.Get("Comet"), BarMotion.Comet), (Words.Get("Thin line"), BarMotion.Line), (Words.Get("Chomper"), BarMotion.Chomper), (Words.Get("Static"), BarMotion.Still),
                }.Select(o => (o.Item1, o.Item2, BarSample(o.Item2)))), null)));
        }

        static FrameworkElement TaskSample(TaskAnimation kind)
        {
            var sample = new Control { Style = V.StyleOf("TaskIndicator"), Width = 20, Height = 20 };
            Loading.SetAnimation(sample, kind);
            return PreviewMotion.Show(sample);
        }

        static FrameworkElement BarSample(BarMotion kind)
        {
            var sample = new ProgressBar { Value = 62, Width = 92, VerticalAlignment = VerticalAlignment.Center };
            Loading.SetMotion(sample, kind != BarMotion.Automatic ? kind : S.Animation == TaskAnimation.Still ? BarMotion.Still : BarMotion.Sweep);
            return PreviewMotion.Show(sample);
        }
    }
}
