using System;
using System.Text;

namespace DevInstance.DevCoreApp.Server.StorageProcessor.Core
{
    /// <summary>
    /// Builds the provider-neutral storage path of a new file: <c>yyyy/MM/dd/{random}_{safe name}</c>.
    ///
    /// The path is always '/'-separated, whatever the OS, so a path stored on Windows still
    /// resolves on Linux and doubles as an S3 object key. The client's file name is untrusted
    /// (it arrives straight from the multipart upload), so only a safe subset of its characters
    /// survives: no directory separators, no "..", nothing that could step outside the storage root.
    /// </summary>
    public static class StoragePathBuilder
    {
        public const int MaxFileNameLength = 100;

        public static string NewPath(string fileName, DateTime utcNow)
        {
            return $"{utcNow:yyyy}/{utcNow:MM}/{utcNow:dd}/{Guid.NewGuid():N}_{SanitizeFileName(fileName)}";
        }

        /// <summary>
        /// Keeps letters, digits, '.', '-' and '_'; anything else becomes '_'. Leading dots are
        /// dropped (no hidden files, no ".."), and the name is cut to <see cref="MaxFileNameLength"/>
        /// characters, keeping the extension.
        /// </summary>
        public static string SanitizeFileName(string fileName)
        {
            // Keep only the last segment, whichever separator the client used.
            var name = fileName ?? string.Empty;
            var lastSeparator = name.LastIndexOfAny(new[] { '/', '\\' });
            if (lastSeparator >= 0)
            {
                name = name.Substring(lastSeparator + 1);
            }

            var builder = new StringBuilder(name.Length);
            foreach (var c in name)
            {
                builder.Append(char.IsAsciiLetterOrDigit(c) || c == '.' || c == '-' || c == '_' ? c : '_');
            }

            var safe = builder.ToString().TrimStart('.');
            if (safe.Length == 0)
            {
                return "file";
            }

            if (safe.Length > MaxFileNameLength)
            {
                var dot = safe.LastIndexOf('.');
                var extension = dot > 0 && safe.Length - dot <= 16 ? safe.Substring(dot) : string.Empty;
                safe = safe.Substring(0, MaxFileNameLength - extension.Length) + extension;
            }

            return safe;
        }

        /// <summary>
        /// Normalises a stored path to '/' separators (paths written by older versions on Windows
        /// may contain '\').
        /// </summary>
        public static string Normalize(string storagePath) => storagePath.Replace('\\', '/');
    }
}
