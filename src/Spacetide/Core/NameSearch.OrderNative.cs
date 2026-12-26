#if !NATIVE_PASTE
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Spacetide.Core
{
    public static unsafe partial class NameSearch
    {
        // Matches Order in NativeHash/Order.cpp.
        [StructLayout(LayoutKind.Sequential)]
        struct NameOrder
        {
            public int* Starts;
            public byte* Lengths;
            public byte* Names;
            public char* Wide;
            public char* Fold;
            public int Descending;
        }

        static class NativeNames
        {
            delegate int SelectNames(NameOrder* order, int* ids, int count, int* best, int used, int limit);
            static readonly SelectNames Select = NativeAcceleration.Export<SelectNames>("SelectNames");

            // Share .NET's exact character folding, including for mixed narrow and wide names.
            static class CaseTable
            {
                public static readonly char[] Upper = Make();

                static char[] Make()
                {
                    var result = new char[char.MaxValue + 1];
                    for (int i = 0; i < result.Length; i++) result[i] = Rename.NameComparer.Fold((char)i);
                    return result;
                }
            }

            /// <summary>The first names of many, in no order, or null when they are to be compared here.</summary>
            internal static List<int> First(FileTree tree, IEnumerable<ArraySegment<int>> chunks, int limit, bool descending, CancellationToken ct)
            {
                // One byte per length. Names longer than that are compared by the managed code.
                if (Select == null || tree.LiveSession != null || tree.NameLen.Overflow?.Count > 0 || limit <= 0 || limit > int.MaxValue / 4) return null;
                var best = new int[4 * limit];
                int count = 0;
                fixed (int* hits = best)
                fixed (char* fold = CaseTable.Upper)
                {
                    var data = new NameOrder
                    {
                        Starts = tree.NameStart.Ptr, Lengths = tree.NameLen.Lo, Names = tree.Names.Ptr,
                        Wide = tree.WideNames.Ptr, Fold = fold, Descending = descending ? 1 : 0
                    };
                    foreach (var chunk in chunks)
                    {
                        ct.ThrowIfCancellationRequested();
                        fixed (int* ids = chunk.Array)
                            count = Select(&data, ids + chunk.Offset, chunk.Count, hits, count, limit);
                        if ((uint)count > (uint)limit) return null;
                    }
                    GC.KeepAlive(tree);
                }
                return new List<int>(new ArraySegment<int>(best, 0, count));
            }
        }
    }
}
#endif
