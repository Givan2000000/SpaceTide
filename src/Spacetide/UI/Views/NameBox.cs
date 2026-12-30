using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Spacetide.UI.Views
{
    /// <summary>The window that asks for the new name of one thing: the box, one line under it and the answers. What a name
    /// is told and what Rename does is up to who asks.</summary>
    internal sealed class NameBox
    {
        internal readonly Window Window;
        internal readonly TextBox Name = new TextBox();
        internal readonly Button Rename;
        readonly TextBlock _label, _says;

        /// <param name="look">Says what there is to say of the name in the box, and whether it can be given.</param>
        /// <param name="answer">What the button says; without it, Rename.</param>
        internal NameBox(Window owner, string title, string label, Action look, RoutedEventHandler rename, string answer = null)
        {
            Window = Dialogs.NewWindow(owner, title);
            _label = V.Text(label);
            _label.Margin = V.Space(bottom: 5);
            AutomationProperties.SetLabeledBy(Name, _label);
            // One line under the box, and only one at a time.
            _says = V.Text("", "Caption");
            _says.TextWrapping = TextWrapping.Wrap;
            _says.Margin = V.Space(top: 6);
            AutomationProperties.SetLiveSetting(_says, AutomationLiveSetting.Polite);
            Rename = V.Button(answer ?? Words.Get("Rename"), rename, "Primary");
            Rename.IsDefault = true;
            Rename.IsEnabled = false;
            Name.TextChanged += (s, e) => look();
        }

        internal void Say(string text, bool wrong = false)
        {
            _says.Text = text;
            _says.SetResourceReference(TextBlock.ForegroundProperty, wrong ? "Text" : "Text2");
        }

        /// <param name="between">An answer that is there only at times, beside Rename.</param>
        internal void Show(Button between = null)
        {
            var cancel = V.Button(Words.Get("Cancel"), (s, e) => Window.Close());
            cancel.IsCancel = true;
            Dialogs.Fill(Window, 380, new UIElement[] { _label, Name, _says }, between == null ? new[] { cancel, Rename } : new[] { cancel, between, Rename });
            Dialogs.ShowModal(Window);
        }
    }
}
