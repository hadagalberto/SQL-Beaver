using System;
using System.IO;
using SqlBeaver.Session;
using Xunit;

namespace SqlBeaver.Tests
{
    public class SessionFileTests
    {
        [Fact]
        public void DraftReplacementDoesNotDamageExistingContentWhenPublishFails()
        {
            string root = Path.Combine(AppContext.BaseDirectory, "session-audit-" + Guid.NewGuid().ToString("N"));
            string path = Path.Combine(root, "tab-01.sql");
            Directory.CreateDirectory(root);
            try
            {
                SessionFile.WriteAtomically(path, "SELECT 1;");
                using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
                    Assert.ThrowsAny<IOException>(() => SessionFile.WriteAtomically(path, "SELECT 2;"));
                Assert.Equal("SELECT 1;", SessionFile.Read(root, "tab-01.sql", allowLegacyAbsolutePath: true));
                Assert.Single(Directory.GetFiles(root));

                SessionFile.WriteAtomically(path, "SELECT 3;");
                Assert.Equal("SELECT 3;", SessionFile.Read(root, "tab-01.sql", allowLegacyAbsolutePath: true));
            }
            finally
            {
                File.Delete(path);
                Directory.Delete(root);
            }
        }

        [Fact]
        public void IndexReferencesCannotReadOutsideTheirSessionDirectory()
        {
            string root = Path.Combine(AppContext.BaseDirectory, "session-audit-" + Guid.NewGuid().ToString("N"));
            string snapshots = Path.Combine(root, "snapshots");
            string drafts = Path.Combine(root, "drafts");
            string snapshotFile = Path.Combine(snapshots, "snap-ab.sql");
            string draftFile = Path.Combine(drafts, "tab-01.sql");
            string unrelatedFile = Path.Combine(root, "tab-01.sql");
            try
            {
                Directory.CreateDirectory(snapshots);
                Directory.CreateDirectory(drafts);
                File.WriteAllText(snapshotFile, "SELECT N'rascunho';");
                File.WriteAllText(draftFile, "SELECT 7;");
                File.WriteAllText(unrelatedFile, "SELECT 8;");

                // The snapshot index stores a leaf name. Older restore indexes use absolute tab paths.
                Assert.Equal("SELECT N'rascunho';", SessionFile.Read(snapshots, "snap-ab.sql"));
                Assert.Equal("SELECT 7;", SessionFile.Read(drafts, draftFile, allowLegacyAbsolutePath: true));
                Assert.Equal("SELECT 7;", SessionFile.Read(drafts, "tab-01.sql", allowLegacyAbsolutePath: true));
                Assert.Null(SessionFile.Read(snapshots, snapshotFile));
                Assert.Null(SessionFile.Read(snapshots, @"..\snapshots\snap-ab.sql"));
                Assert.Null(SessionFile.Read(drafts, unrelatedFile, allowLegacyAbsolutePath: true));
                Assert.Null(SessionFile.Read(drafts, @"..\tab-01.sql", allowLegacyAbsolutePath: true));
                Assert.Null(SessionFile.Read(drafts, "tab-01.sql:stream", allowLegacyAbsolutePath: true));
            }
            finally
            {
                File.Delete(snapshotFile);
                File.Delete(draftFile);
                File.Delete(unrelatedFile);
                if (Directory.Exists(drafts)) Directory.Delete(drafts);
                if (Directory.Exists(snapshots)) Directory.Delete(snapshots);
                if (Directory.Exists(root)) Directory.Delete(root);
            }
        }
    }
}
