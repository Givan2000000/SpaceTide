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
            if (args.Length == 2 && args[1] == "--wake-explorer-paste") return UI.ExplorerPaste.Listen(fromShell: true);
            if (UI.ExplorerPaste.Listens(args, 1)) return UI.ExplorerPaste.Listen();
            if (args.Length == 2 && (args[1] == UI.ExplorerPaste.RepairSwitch || args[1] == UI.ExplorerPaste.EnableSwitch))
                return UI.ExplorerPaste.UpdatePackage(args[1] == UI.ExplorerPaste.EnableSwitch);
            if (args.Length == 1 || (args.Length == 2 && args[1] == "--no-elevate"))
                UI.ExplorerPaste.UpdatePackage(false);
            return Program.Desktop();
        }
    }
}
