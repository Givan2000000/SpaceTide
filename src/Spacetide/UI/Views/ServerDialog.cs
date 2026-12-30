using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Spacetide.Core;

namespace Spacetide.UI.Views
{
    /// <summary>Signs in to an SFTP or FTP server.  It closes once the server has let one in.</summary>
    internal static class ServerDialog
    {
        static bool _ftp;       // the kind that was chosen last

        /// <param name="to">What was typed, such as ftp://me@server/folder, or a folder of a server one is to sign in to again.</param>
        /// <param name="then">Told the folder to open.</param>
        internal static void Ask(Window owner, string to, Action<string> then)
        {
            var window = Dialogs.NewWindow(owner, Words.Get("Connect to a server"));
            var (server, user, password) = (new TextBox(), new TextBox(), new PasswordBox { BorderThickness = default, Background = null });
            password.SetResourceReference(Control.ForegroundProperty, "Text");
            password.SetResourceReference(PasswordBox.CaretBrushProperty, "Text");
            var secure = new CheckBox { Content = Words.Get("Secure connection"), IsChecked = true, Margin = V.Space(top: 12), ToolTip = Words.Get("Encrypts the password and the files. Turn it off only for a server that cannot do this, such as one at home.") };
            var key = new TextBox { Tag = Words.Get("Only if you sign in with a key") };
            RadioButton[] kinds = null;
            string folder = "";
            if (ServerFolder.Is(to))
            {
                string root = ServerFolder.RootOf(to);
                (folder, user.Text, server.Text, _ftp) = (to.Substring(root.Length), FileTree.NameIn(root), ServerFolder.Address(root), !ServerFolder.IsSftp(root));
            }
            else if (to != null)
            {
                server.Text = to;
                if (Uri.TryCreate(to, UriKind.Absolute, out var meant)) user.Text = Uri.UnescapeDataString(meant.UserInfo.Split(':')[0]);
            }
            var limits = V.Text(Words.Get(ServerFolder.FileManagerOnly), "Caption");
            limits.TextWrapping = TextWrapping.Wrap;
            limits.Margin = V.Space(top: 8);
            var says = V.Text("", "Caption");
            says.TextWrapping = TextWrapping.Wrap;
            says.Margin = V.Space(top: 6);
            AutomationProperties.SetLiveSetting(says, AutomationLiveSetting.Polite);
            Button connect = null;
            connect = V.Button(Words.Get("Connect"), async (s, e) =>
            {
                string root;
                try { (root, folder) = Meant(server.Text, user.Text, folder, _ftp); }
                catch (UriFormatException)
                {
                    says.Text = Words.Get("Enter a server, such as ftp.example.com.");
                    server.Focus();
                    return;
                }
                if (root.EndsWith("\\", StringComparison.Ordinal))
                {
                    says.Text = Words.Get("Enter your user name on this server.");
                    user.Focus();
                    return;
                }
                says.Text = Words.Get("Connecting…");
                connect.IsEnabled = false;
                bool sftp = ServerFolder.IsSftp(root);
                var with = new SignIn { Password = password.Password, Secure = secure.IsChecked == true, Key = sftp ? key.Text.Trim().Trim('"') : "" };
                string open = null;
                IOException why;
                do
                {
                    // (beside the way in that is in use there, which stays until this one works)
                    why = await Task.Run(() =>
                    {
                        try
                        {
                            open = folder.Length > 0 ? root + folder : ServerFolder.Of(root, default, with).Home();
                            ServerFolder.Of(open, default, with).Contents(open, new System.Collections.Generic.List<long>());
                            return null;
                        }
                        catch (IOException ex) { return ex; }
                    });
                } while (why is NewServerException one && window.IsLoaded && Trusted(window, ServerFolder.Address(root), one) && (with.Trusted = one.Mark) != null);
                if (why == null && window.IsLoaded) ServerFolder.Login(root, with);
                else SftpLine.Leave(with);
                connect.IsEnabled = true;
                if (!window.IsLoaded) return;
                if (why == null)
                {
                    window.Close();
                    then(open);
                    return;
                }
                says.Text = why is NewServerException ? "" : CopyStatus.Sentence(why.Message);
                password.Focus();
                password.SelectAll();
            }, "Primary");
            connect.IsDefault = true;
            var cancel = V.Button(Words.Get("Cancel"), (s, e) => window.Close());
            cancel.IsCancel = true;
            UIElement Label(string text, Control of, bool first = false)
            {
                var label = V.Text(text);
                label.Margin = V.Space(top: first ? 0 : 12, bottom: 5);
                AutomationProperties.SetLabeledBy(of, label);
                return label;
            }
            // (Windows' own box in the frame of the others, with a hint like theirs)
            var hint = V.Text("", "InputHint");
            (hint.Padding, hint.VerticalAlignment) = (V.Space(left: 2), VerticalAlignment.Center);
            hint.SetResourceReference(FrameworkElement.MarginProperty, "InputPadding");
            password.PasswordChanged += (s, e) => hint.Visibility = password.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var frame = new Controls.Plate { Child = new Grid { Children = { hint, password } }, BorderThickness = new Thickness(1) };
            password.VerticalContentAlignment = VerticalAlignment.Center;
            foreach (var (of, what, named) in new (FrameworkElement, DependencyProperty, string)[]
            {
                (frame, Border.BackgroundProperty, "FieldBackground"), (frame, Border.BorderBrushProperty, "FieldRest"), (frame, Border.CornerRadiusProperty, "Radius8"), (frame, FrameworkElement.MinHeightProperty, "FieldHeight"),
                (password, Control.PaddingProperty, "InputPadding")
            }) of.SetResourceReference(what, named);
            password.IsKeyboardFocusedChanged += (s, e) => frame.SetResourceReference(Border.BorderBrushProperty, password.IsKeyboardFocused ? "FocusOutline" : "FieldRest");
            var browse = V.Button(Words.Get("Browse…"), (s, e) =>
            {
                string mine = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");
                var pick = new Microsoft.Win32.OpenFileDialog { Title = Words.Get("Key file"), InitialDirectory = Directory.Exists(mine) ? mine : "" };
                if (pick.ShowDialog(window) == true) key.Text = pick.FileName;
            });
            browse.Margin = V.Space(left: 8);
            DockPanel.SetDock(browse, Dock.Right);
            var keyLabel = Label(Words.Get("Key file"), key);
            var keyRow = new DockPanel { Children = { browse, key } };
            void Kind()
            {
                server.Tag = _ftp ? "ftp.example.com" : "example.com";
                user.Tag = Words.Get(_ftp ? "User name, or empty for a public server" : "User name");
                keyLabel.Visibility = keyRow.Visibility = _ftp ? Visibility.Collapsed : Visibility.Visible;
                secure.Visibility = _ftp ? Visibility.Visible : Visibility.Collapsed;
                hint.Text = Words.Get(_ftp || key.Text.Length == 0 ? "SpaceTide never saves it" : "Only if the key has one");
                says.Text = "";
            }
            key.TextChanged += (s, e) => Kind();
            // (an address that says what it is chooses for itself)
            void Typed()
            {
                bool ftp = server.Text.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase);
                if (ftp || server.Text.StartsWith("sftp://", StringComparison.OrdinalIgnoreCase)) kinds[ftp ? 1 : 0].IsChecked = true;
            }
            var kind = V.Segments("server-kind", _ftp, ftp => { _ftp = ftp; Kind(); }, ("SFTP", false), ("FTP", true));
            kinds = ((Panel)kind.Child).Children.OfType<RadioButton>().ToArray();
            Kind();
            Typed();
            server.TextChanged += (s, e) => Typed();
            Dialogs.Fill(window, 380, new[]
            {
                kind, limits, Label(Words.Get("Server"), server), server, Label(Words.Get("Name"), user), user, Label(Words.Get("Password"), password), frame, keyLabel, keyRow, secure, says
            }, new[] { cancel, connect });
            window.Loaded += (s, e) => (server.Text.Length == 0 ? server : user.Text.Length == 0 ? user : (Control)password).Focus();
            Dialogs.ShowModal(window);
        }

        /// <summary>Whether this is the server that is meant, which was never met before or has another key than it had.</summary>
        internal static bool Trusted(Window owner, string server, NewServerException one) => one.Changed
            ? Dialogs.Confirm(owner, Words.Get("Is this still the same server?"), string.Format(Words.Get("The host key of {0} has changed. Either the server was reinstalled, or a different server is answering in its place. The new key is:"), server) + "\n\n" + one.Mark, Words.Get("Connect anyway"), danger: true)
            : Dialogs.Confirm(owner, Words.Get("Is this the right server?"), string.Format(Words.Get("This is your first connection to {0}. If you were given the fingerprint of its key, compare it with this one:"), server) + "\n\n" + one.Mark, Words.Get("Connect"));

        /// <summary>The place on the server that is meant: sftp://me@server:2222/folder, or only a part of that.</summary>
        internal static (string Root, string Folder) Meant(string server, string user, string folder, bool ftp)
        {
            var at = new Uri(server.Contains("://") ? server.Trim() : (ftp ? "ftp://" : "sftp://") + server.Trim());
            ftp = at.Scheme == "ftp";
            if (!ftp && at.Scheme != "sftp" || at.Host.Length == 0) throw new UriFormatException();
            string name = user.Trim().Length > 0 ? user.Trim() : at.UserInfo.Length > 0 ? Uri.UnescapeDataString(at.UserInfo.Split(':')[0]) : ftp ? "anonymous" : "";
            string inside = Uri.UnescapeDataString(at.AbsolutePath).Trim('/').Replace('/', '\\');
            return (ServerFolder.RootFor(!ftp, at.Host, at.Port > 0 ? at.Port : ftp ? 21 : 22, name.Replace('\\', '_')), inside.Length > 0 ? "\\" + inside : folder);
        }
    }
}
