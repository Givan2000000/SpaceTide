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
            if (UI.ExplorerPaste.Listens(args)) Environment.ExitCode = UI.ExplorerPaste.Listen(fromShell: args[0] == UI.ExplorerPaste.Wake);
            else Desktop();
        }

        // Apart from Main and Hosted.Run, whose compiling would load WPF if they named the app.
        [MethodImpl(MethodImplOptions.NoInlining)]
        internal static int Desktop()
        {
            // A search or a scan is at work on every processor: a letter typed meanwhile must not wait for a turn on one of them.
            System.Threading.Thread.CurrentThread.Priority = System.Threading.ThreadPriority.AboveNormal;
            // The packed pages name what reads them (Build\Trim.cs) by the name of this program, which .NET looks for as a file: a copy
            // of the program may be called something else.
            var program = typeof(Program).Assembly;
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) => new System.Reflection.AssemblyName(e.Name).Name == program.GetName().Name ? program : null;
            return App.Create().Run();
        }
    }
}
