using System;
using System.Runtime.CompilerServices;

namespace Spacetide
{
    // The entry point names no WPF type: the File Explorer paste listener waits from sign-in on without WPF, which it
    // loads for a question only (UI.ExplorerPaste). The x64 launcher enters through Hosted.Run instead.
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            if (Core.SftpLine.Asks(args) is int asked) Environment.ExitCode = asked;
            else if (UI.ExplorerPaste.Listens(args)) Environment.ExitCode = UI.ExplorerPaste.Listen(fromShell: args[0] == UI.ExplorerPaste.Wake);
            else if (args.Length == 1 && args[0] == Core.ShellIntegration.EnableSwitch) Environment.ExitCode = Core.ShellIntegration.EnableFromSetup();
            else Desktop();
        }

        internal static int Desktop()
        {
#if !HOSTED_DESKTOP   // (there Hosted.Run has it)
            var args = Environment.GetCommandLineArgs();
            if (args.Length == 3 && args[1] == UI.SetupLanguage.Switch)
            {
                UI.SetupLanguage.Take(args[2]);
                return 0;
            }
#endif
#if TESTS
            if (Array.Exists(Environment.GetCommandLineArgs(), a => string.Equals(a, "--tray-test", StringComparison.OrdinalIgnoreCase)))
                return Cli.TestDesktop.RunTrayTest(StartDesktop);
            return StartDesktop();
        }

        static int StartDesktop()
        {
#endif
            // A search or a scan is at work on every processor: a letter typed meanwhile must not wait for a turn on one of them.
            System.Threading.Thread.CurrentThread.Priority = System.Threading.ThreadPriority.AboveNormal;
            UI.WarmUp.PrepareAtOnce(Environment.GetCommandLineArgs());   // (at work while .NET loads WPF for Open)
            return Open();
        }

        // Apart from the others, whose compiling would load WPF if they named the app.
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Open()
        {
            // The packed pages name what reads them (Build\Trim.cs) by the name of this program, which .NET looks for as a file: a copy
            // of the program may be called something else.
            var program = typeof(Program).Assembly;
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) => new System.Reflection.AssemblyName(e.Name).Name == program.GetName().Name ? program : null;
            int code = App.Create().Run();
#if TESTS
            Cli.Walk.GiveBack();
#endif
            return code;
        }
    }
}
