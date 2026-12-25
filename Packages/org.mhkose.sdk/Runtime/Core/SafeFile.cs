using System;
using System.IO;
using System.Text;

namespace MHK.Core
{
    /// <summary>Writes files through a temporary file, so a crash never leaves a half-written one.</summary>
    public static class SafeFile
    {
        public const string TempSuffix = ".tmp";
        public const string CorruptSuffix = ".corrupt";

        static readonly UTF8Encoding Utf8NoBom = new(false);

        public static void Write(string path, Action<Stream> write)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + TempSuffix;
            using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                write(f);
                f.Flush(true);
            }
            Replace(tmp, path);
        }

        /// <summary>Writes UTF-8 without a BOM.</summary>
        public static void WriteAllText(string path, string text) =>
            Write(path, s =>
            {
                var bytes = Utf8NoBom.GetBytes(text);
                s.Write(bytes, 0, bytes.Length);
            });

        public static void Replace(string from, string to)
        {
            if (File.Exists(to)) File.Replace(from, to, null);
            else File.Move(from, to);
        }

        /// <summary>
        /// Renames an unreadable file to .corrupt so that the next save doesn't overwrite it. Returns the new path, or
        /// null when that failed.
        /// </summary>
        public static string Quarantine(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var target = path + CorruptSuffix;
                if (File.Exists(target)) File.Delete(target);
                File.Move(path, target);
                return target;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
