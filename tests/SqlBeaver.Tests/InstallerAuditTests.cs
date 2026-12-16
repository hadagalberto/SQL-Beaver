using System;
using System.IO;
using SqlBeaver.Installer;
using Xunit;

namespace SqlBeaver.Tests
{
    public class InstallerAuditTests
    {
        private const string Repository = "hadagalberto/SQL-Beaver";

        // The GitHub Releases API lists downloadable files in assets[].browser_download_url.
        // https://docs.github.com/rest/releases/releases#get-the-latest-release
        [Theory]
        [InlineData("https://github.com/hadagalberto/SQL-Beaver/releases/download/v1/SqlBeaver-1.vsix", true)]
        [InlineData("https://github.com/other/project/releases/download/v1/SqlBeaver-1.vsix", false)]
        [InlineData("https://example.invalid/hadagalberto/SQL-Beaver/releases/download/v1/SqlBeaver-1.vsix", false)]
        [InlineData("http://github.com/hadagalberto/SQL-Beaver/releases/download/v1/SqlBeaver-1.vsix", false)]
        public void InstallerOnlyAcceptsAReleaseAssetFromItsOwnRepository(string url, bool accepted)
        {
            string json = "{\"assets\":[null,{\"browser_download_url\":\"" + url + "\"}]}";
            Assert.Equal(accepted ? new Uri(url) : null, ReleaseAsset.FindVsix(json, Repository));
        }

        [Fact]
        public void TemporaryDownloadIsRemovedEvenAfterFailure()
        {
            // A failed downloader can leave a partially written file. Disposing must remove it.
            string path = null;
            try
            {
                Assert.Throws<IOException>((Action)(() =>
                {
                    using (var file = new TemporaryVsix(AppContext.BaseDirectory))
                    {
                        path = file.FilePath;
                        File.WriteAllText(path, "synthetic partial download");
                        throw new IOException("synthetic network failure");
                    }
                }));
                Assert.NotNull(path);
                Assert.False(File.Exists(path));
            }
            finally
            {
                if (path != null) File.Delete(path);
            }
        }
    }
}
