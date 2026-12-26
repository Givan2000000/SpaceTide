using System;
using System.Linq;
using System.Text;

namespace Spacetide.Cli
{
    // Both Paste readers use synthetic blocks. No test opens or changes the clipboard.
    internal static class DropFixtures
    {
        internal static void Run(Func<byte[], string[]> read, Action<bool, string> check)
        {
            static byte[] Block(string list, bool wide = true, int offset = 20)
            {
                var names = (wide ? Encoding.Unicode : Encoding.ASCII).GetBytes(list);
                var block = new byte[offset + names.Length];
                BitConverter.GetBytes(offset).CopyTo(block, 0);
                block[16] = (byte)(wide ? 1 : 0);
                names.CopyTo(block, offset);
                return block;
            }

            string[] paths = { @"C:\Folder with spaces\日本語.txt", @"\\server\share\file.bin",
                @"C:\folder\" + new string('x', 200) + "\\" + new string('y', 150) };
            check(read(Block(string.Join("\0", paths) + "\0\0", offset: 32))?.SequenceEqual(paths) == true,
                "Paste reads long Unicode and network paths in order after an extended header");
            string[] ansi = { @"D:\two files\1.txt", @"C:\one.bin" };
            check(read(Block(string.Join("\0", ansi) + "\0\0", wide: false))?.SequenceEqual(ansi) == true,
                "Paste reads legacy ANSI names with no leftovers from a longer name");
            string[] many = Enumerable.Range(0, 2048).Select(i => @"C:\folder\" + i + ".bin").ToArray();
            check(read(Block(string.Join("\0", many) + "\0\0"))?.SequenceEqual(many) == true,
                "Paste reads every file in a large selection exactly once");
            check(read(Block(string.Join("\0", many) + "\0\0", wide: false))?.SequenceEqual(many) == true,
                "Paste reads a large ANSI selection beyond the limit for a single name");
            foreach (bool wide in new[] { false, true })
            {
                var block = Block("C:\\first\0D:\\second\0\0", wide);
                check(read(Block("C:\\one\0\0D:\\two\0\0", wide)) == null &&
                    read(Block("C:\\one\0\0\0\0", wide))?.SequenceEqual(new[] { @"C:\one" }) == true,
                    "Paste accepts zero padding and rejects names after a premature end, wide=" + wide);
                bool truncated = true;
                for (int n = 0; n < block.Length; n++)
                    truncated &= read(block.Take(n).ToArray()) == null;
                check(truncated && read(Block("\0\0", wide)) == null &&
                    read(Block("C:\\first\0relative\0\0", wide)) == null &&
                    read(Block("C:\\" + new string('x', 32765) + "\0\0", wide)) == null,
                    "Paste rejects incomplete lists, invalid later paths and overlong names, wide=" + wide);
                foreach (uint invalid in new uint[] { 0, 19, (uint)block.Length, uint.MaxValue })
                {
                    BitConverter.GetBytes(invalid).CopyTo(block, 0);
                    check(read(block) == null, "Paste rejects out-of-bounds path offset " + invalid + ", wide=" + wide);
                }
            }
            check(read(Block("C:\\test\0\0", offset: 21)) == null, "Paste rejects unaligned Unicode paths");
        }
    }
}
