namespace Spacetide.UI
{
    /// <summary>Views that refresh themselves whenever they are shown.</summary>
    public interface IActivatable
    {
        void Activated();
    }

    /// <summary>Views that listen to app-wide events and must stop when they are replaced (after a theme switch).</summary>
    public interface IDetachable
    {
        void Detach();
    }

    /// <summary>Tools that read something else than the scan: the Refresh button and F5 read that again.</summary>
    public interface IRefreshable
    {
        bool CanRefresh { get; }
        string RefreshTip { get; }
        void Refresh();
    }

    /// <summary>Views that can hold what a person put together or waited for: a list, marks, results.  With it they stay as they are
    /// while the window is closed to the notification area.</summary>
    public interface IHoldsWork
    {
        bool HoldsWork { get; }
    }

    /// <summary>
    /// Views that picked colours of their own when they were built (from the chart palette, which differs between the
    /// themes): after a theme switch they pick them again, in place, without losing their state.
    /// </summary>
    public interface IThemeAware
    {
        void ThemeChanged();
    }

    /// <summary>A page with folders of its own open: Back, Forward and Up lead through them, before they lead to other pages.</summary>
    internal interface IBrowses
    {
        bool CanBack { get; }
        bool CanForward { get; }
        bool CanUp { get; }
        void Back();
        void Forward();
        void Up();
    }

    /// <summary>What a page puts into the row over it: after the place, and before the search box.  And the top of its list.</summary>
    public sealed class PageBar
    {
        System.Windows.FrameworkElement _start;
        internal System.Windows.FrameworkElement Start { get => _start; set => _start = Free(value); }

        /// <summary>The top of the page's list, which names the box that filters it.</summary>
        internal Controls.ListTop Top { get; set; }

        /// <summary>The page's button that takes back what it has just done: Ctrl+Z presses it while it is there.</summary>
        internal System.Func<System.Windows.Controls.Button> Undo { get; set; }

        /// <summary>Out of the place it has in the page's own markup.</summary>
        internal static System.Windows.FrameworkElement Free(System.Windows.FrameworkElement part)
        {
            if (part?.Parent is System.Windows.Controls.Panel panel) panel.Children.Remove(part);
            else if (part?.Parent is System.Windows.Controls.ContentControl host) host.Content = null;
            return part;
        }
    }

    /// <summary>What a note is about: something to know, something done, something to look at, and what failed: that is in the error log, too.</summary>
    public enum NoteKind { Info, Done, Problem, Failure }

    public interface IPageBar
    {
        PageBar Bar { get; }
    }

    /// <summary>A page with a menu of its own, Options, in the head of its list: its parts that can be hidden, then what else it can
    /// do.  What changes one chart is at that chart, and what is the same on every page in View.</summary>
    public interface IPageMenu
    {
        void FillMenu(PageMenu menu);
    }

#if TESTS
    /// <summary>Views that can put themselves into an interesting state for screenshots.</summary>
    public interface IRenderPrep
    {
        void PrepareForRender(string action);
    }
#endif
}
