namespace Spacetide
{
    public static class Hosted
    {
        // ExecuteInDefaultAppDomain requires this signature.
        public static int Run(string unused)
        {
            // A native entry point has no TargetFrameworkAttribute. Select the same
            // compatibility behavior as the desktop EXE before the first sort or file IO.
            System.AppDomain.CurrentDomain.SetData("TargetFrameworkName", ".NETFramework,Version=v4.8");
            var args = System.Environment.GetCommandLineArgs();
            if (Core.SftpLine.Asks(args, 1) is int asked) return asked;
            if (UI.ExplorerPaste.Listens(args, 1)) return UI.ExplorerPaste.Listen(fromShell: args[1] == UI.ExplorerPaste.Wake);
            if (args.Length is 2 or 3 && args[1] == UI.ExplorerPaste.RepairSwitch) return Installed(args.Length == 3 ? args[2] : "");
            if (args.Length == 2 && args[1] == UI.ExplorerPaste.EnableSwitch) return UI.ExplorerPaste.UpdatePackage(true);
            if (args.Length == 2 && args[1] == Core.ShellIntegration.EnableSwitch)
                return Core.ShellIntegration.EnableFromSetup();
            if (args.Length == 1 || (args.Length == 2 && args[1] == "--no-elevate"))
                UI.ExplorerPaste.UpdatePackage(false);
            return Program.Desktop();
        }

        // Setup, at every install, as the user who started it. The language is read beside Paste, whose helper can take
        // a while to answer.
        static int Installed(string language)
        {
            var ahead = System.Threading.Tasks.Task.Run(() => UI.SetupLanguage.Take(language));
            int code = UI.ExplorerPaste.UpdatePackage(false);
            ahead.Wait();
            return code;
        }
    }
}
