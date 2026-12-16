using System;
using System.IO;
using System.Text;

namespace SqlBeaver.Session
{
    internal static class SessionFile
    {
        internal static void WriteAtomically(string path, string content)
        {
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, content, Encoding.UTF8);
                try { File.Replace(temporary, path, null); }
                catch (FileNotFoundException) { File.Move(temporary, path); }
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static string Read(string directory, string storedPath, bool allowLegacyAbsolutePath = false)
        {
            string path = Resolve(directory, storedPath, allowLegacyAbsolutePath);
            if (path == null || !File.Exists(path) ||
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                return null;

            return File.ReadAllText(path, Encoding.UTF8);
        }

        internal static string Resolve(string directory, string storedPath, bool allowLegacyAbsolutePath)
        {
            if (string.IsNullOrEmpty(storedPath) || storedPath.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                return null;

            string name = Path.GetFileName(storedPath);
            string prefix = allowLegacyAbsolutePath ? "tab-" : "snap-";
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !name.EndsWith(".sql", StringComparison.OrdinalIgnoreCase) || name.Length <= prefix.Length + 4)
                return null;

            for (int i = prefix.Length; i < name.Length - 4; i++)
            {
                bool valid = allowLegacyAbsolutePath ? name[i] >= '0' && name[i] <= '9' : Uri.IsHexDigit(name[i]);
                if (!valid)
                    return null;
            }

            string path = Path.Combine(directory, name);
            return string.Equals(storedPath, name, StringComparison.Ordinal) ||
                (allowLegacyAbsolutePath && string.Equals(storedPath, path, StringComparison.OrdinalIgnoreCase))
                ? path
                : null;
        }
    }
}
