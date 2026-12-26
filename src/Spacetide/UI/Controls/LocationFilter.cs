using System;
using System.Windows;
using System.Windows.Controls;
using Spacetide.Core;
using Spacetide.UI.Views;

namespace Spacetide.UI.Controls
{
    // Inventory pages open with the whole PC, including items whose location is unknown.
    public sealed class LocationFilter : WrapPanel
    {
        readonly LocationButton _picker = new LocationButton();
        internal string[] Paths { get; private set; } = Array.Empty<string>();
        internal string Target { get; private set; }
        public event EventHandler Changed;

        public LocationFilter()
        {
            // (the bar of the filters over the list says Show all)
            Children.Add(new PlacePick(_picker));
            _picker.MaxWidth = 240;
            _picker.Click += (s, e) => Choose();
            SetTarget(null);
        }

        internal async void Choose()
        {
            string target = await ScanSetDialog.AskAsync(Window.GetWindow(this), Target, LocationUse.Filter);
            if (target == null) return;
            SetTarget(target);
        }

        internal void SetTarget(string target)
        {
            // The whole-PC inventory includes apps whose installation path is unknown.
            if (ScanSet.IsSet(target) && LocationButton.CoversThisPc(target)) target = null;
            Target = target;
            Paths = ScanSet.Parts(target);
            // The inventory is always this PC. The active filters show any narrower choice.
            _picker.SetSummary(Words.Get("This PC"), Words.Get("Filter by installation location") +
                (Paths.Length == 0 ? "" : "\n" + string.Join("\n", Paths)));
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
