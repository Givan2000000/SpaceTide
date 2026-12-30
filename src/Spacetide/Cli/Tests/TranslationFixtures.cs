using System;
using System.IO;
using System.Linq;
using System.Threading;
using Spacetide.Core;
using Spacetide.UI;

namespace Spacetide.Cli
{
    /// <summary>The text of a language that is kept beside the settings: used while it is the right one, made again whatever became of it.</summary>
    static class TranslationFixtures
    {
        internal static void Run(Action<bool, string> check, string scratch)
        {
            string before = Environment.GetEnvironmentVariable("SPACETIDE_DATA"), file = Path.Combine(scratch, "language.txt");
            Environment.SetEnvironmentVariable("SPACETIDE_DATA", scratch);
            try
            {
                string[] Read() => Translation.Rows("de", null, Words.English);
                Translation.Prepare("de", null, Words.English);
                byte[] kept = File.ReadAllBytes(file);
                var german = Read();
                check(german.Length == Words.English().Length && german.All(text => text.Length > 0) && german.Contains("Einstellungen"), "a language is read whole");

                bool Kept() => SpinWait.SpinUntil(() =>
                {
                    try { return File.ReadAllBytes(file).SequenceEqual(kept); }
                    catch (IOException) { return false; }
                }, 3000);
                void Again(string what, byte[] damaged)
                {
                    if (damaged == null) File.Delete(file);
                    else File.WriteAllBytes(file, damaged);
                    check(Read().SequenceEqual(german) && Kept(), "a kept language is made again: " + what);
                }
                var changed = (byte[])kept.Clone();
                changed[kept.Length / 2] ^= 1;
                Again("it is gone", null);
                Again("one letter is different", changed);
                Again("a part is missing", kept.Take(kept.Length / 2).ToArray());
                Again("it is empty", new byte[0]);
                Again("it is far too large", new byte[6 << 20]);
                Translation.Prepare("fr-CA", "fr", Words.English);
                Again("it is another language", File.ReadAllBytes(file));

                using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    check(Read().SequenceEqual(german), "a language is read while another program holds what is kept");
                File.Delete(file);
                Environment.SetEnvironmentVariable("SPACETIDE_DATA", Path.Combine(scratch, "no folder"));
                File.WriteAllText(Path.Combine(scratch, "no folder"), "");
                check(Read().SequenceEqual(german), "a language is read where nothing can be kept");
            }
            finally { Environment.SetEnvironmentVariable("SPACETIDE_DATA", before); }
        }
    }
}
