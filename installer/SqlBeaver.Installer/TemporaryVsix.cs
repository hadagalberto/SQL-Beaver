using System;
using System.IO;

namespace SqlBeaver.Installer
{
    internal sealed class TemporaryVsix : IDisposable
    {
        internal string FilePath { get; }

        internal TemporaryVsix(string directory)
        {
            FilePath = Path.Combine(directory, "SqlBeaver-" + Path.GetRandomFileName() + ".vsix");
            using (File.Open(FilePath, FileMode.CreateNew)) { }
        }

        public void Dispose() => File.Delete(FilePath);
    }
}
