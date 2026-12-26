using System.Windows;
using System.Windows.Controls;
using Spacetide.Core.Copy;

namespace Spacetide.UI.Controls
{
    // Only this transfer changes: Auto verify (Settings.PasteVerify) says how each one starts.
    internal sealed class VerifyAfterBox : CheckBox
    {
        CopyProgress _progress;

        internal void Begin(CopyProgress progress, bool move, bool verify)
        {
            _progress = progress;
            Content = CopyStatus.VerificationLabel(move);
            IsChecked = verify;
            IsEnabled = !move;
            if (verify && !move) progress.SetVerifyAfter(true);
            Visibility = Visibility.Visible;
        }

        // A retained report must not keep the whole transfer plan alive.
        internal void End() => _progress = null;

        internal void Refresh()
        {
            if (IsEnabled && _progress?.CanChooseVerification != true) IsEnabled = false;
        }

#if TESTS
        internal void ClickForTest() => OnClick();
#endif

        protected override void OnToggle()
        {
            if (_progress?.SetVerifyAfter(IsChecked != true) == true) base.OnToggle();
            else IsEnabled = false;
        }
    }
}
