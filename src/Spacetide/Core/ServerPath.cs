using System;

namespace Spacetide.Core
{
    // The native paste helper also needs to recognize a File manager server address.
    internal abstract partial class ServerFolder
    {
        static bool Read(string path, out bool sftp, out int sign, out int port)
        {
            (sftp, sign, port) = (false, 0, 0);
            if (path == null || !path.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            int end = path.IndexOf('\\', 2);
            if (end < 0) return false;
            sign = path.LastIndexOf('@', end);
            if (sign <= 2) return false;
            sftp = string.Compare(path, sign, "@SFTP", 0, 5, StringComparison.OrdinalIgnoreCase) == 0;
            if (!sftp && string.Compare(path, sign, "@FTP", 0, 4, StringComparison.OrdinalIgnoreCase) != 0) return false;
            for (int i = sign + (sftp ? 5 : 4); i < end; i++)
                if (path[i] < '0' || path[i] > '9' || (port = port * 10 + path[i] - '0') > ushort.MaxValue) return false;
            if (port == 0) port = sftp ? 22 : 21;
            return true;
        }

        internal const string FileManagerOnly = "FTP and SFTP are available only in File manager. Browse and copy files there.";
        internal static bool Is(string path) => Read(path, out _, out _, out _);
        internal static bool IsAddress(string path) => Is(path) || path != null &&
            (path.StartsWith("sftp://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase));
        internal static bool IsSftp(string path) => Read(path, out bool sftp, out _, out _) && sftp;
    }
}
