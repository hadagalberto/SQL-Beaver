using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using SqlBeaver.Installer;
using Xunit;

namespace SqlBeaver.Tests
{
    public class InstallerCommandTests
    {
        [Theory]
        [InlineData("--keep", false)]
        [InlineData("/KEEP", false)]
        [InlineData("--purge", true)]
        [InlineData("/purge", true)]
        [InlineData("-p", true)]
        public void ExplicitConfigurationModeDoesNotPauseAndPreservesFailureCode(string flag, bool purge)
        {
            // An explicit mode selects the documented data policy even on an interactive console.
            var modes = new List<bool?>();
            var errors = new List<string>();
            int pauses = 0;
            int result = Program.Run(new[] { flag }, true, mode => { modes.Add(mode); return 4; },
                errors.Add, () => pauses++);

            Assert.Equal(purge, Assert.Single(modes));
            Assert.Equal(4, result);
            Assert.Empty(errors);
            Assert.Equal(0, pauses);
        }

        [Theory]
        [InlineData(true, null, 1)]
        [InlineData(false, false, 0)]
        public void ImplicitConfigurationModePreservesDataWhenInputIsRedirected(bool interactive, bool? expected, int pauses)
        {
            // No interactive console means that consent to purge cannot be obtained.
            var modes = new List<bool?>();
            int pauseCount = 0;
            int result = Program.Run(Array.Empty<string>(), interactive, mode => { modes.Add(mode); return 0; },
                error => throw new InvalidOperationException(error), () => pauseCount++);

            Assert.Equal(expected, Assert.Single(modes));
            Assert.Equal(0, result);
            Assert.Equal(pauses, pauseCount);
        }

        [Theory]
        [InlineData("--purge", "--keep", "Use apenas uma opção")]
        [InlineData("--keep", "--pugre", "Argumento desconhecido")]
        public void InvalidArgumentsStopBeforeInstallation(string first, string second, string message)
        {
            // Conflicting flags or a typo cannot be treated as permission to modify user data.
            var errors = new List<string>();
            int exit = Program.Run(new[] { first, second }, true,
                _ => throw new InvalidOperationException("Installation must not start"), errors.Add,
                () => throw new InvalidOperationException("Argument errors must not pause"));

            Assert.Equal(5, exit);
            Assert.StartsWith(message, Assert.Single(errors));
        }

        [Fact]
        public void ExpectedInstallationFailureReportsOneMessageAndReturnsNonzero()
        {
            // A failed local write is an ordinary user error. Report the reason and
            // return control to automation without exposing exception types or frames.
            var errors = new List<string>();
            int exit = Program.Run(new[] { "--keep" }, true,
                _ => throw new IOException("Disco sem espaço."), errors.Add,
                () => throw new InvalidOperationException("Automation must not pause"));

            Assert.Equal(99, exit);
            Assert.Equal("Falha na instalação: Disco sem espaço.", Assert.Single(errors));
        }

        [Theory]
        [InlineData(false, -2, 1, -2)]
        [InlineData(true, -2, 2, 0)]
        [InlineData(true, 1001, 1, 1001)]
        public void OnlyInteractiveFailuresRetryWithTheVisibleInstaller(bool interactive, int firstExit, int count, int exit)
        {
            // 1001 is the already-installed success case used by both project installers.
            var calls = new List<string>();
            var warnings = new List<string>();
            int result = Program.InstallPackage(@"synthetic folder\release.vsix", interactive, arguments =>
            {
                calls.Add(arguments);
                return calls.Count == 1 ? firstExit : 0;
            }, warnings.Add);

            Assert.Equal(exit, result);
            Assert.Equal(count, calls.Count);
            Assert.Equal("/quiet \"synthetic folder\\release.vsix\"", calls[0]);
            if (count == 2)
            {
                Assert.Equal("\"synthetic folder\\release.vsix\"", calls[1]);
                Assert.Contains("tempo limite de 10 minutos", Assert.Single(warnings));
            }
            else Assert.Empty(warnings);
        }

        private const string Asset = "https://github.com/hadagalberto/SQL-Beaver/releases/download/v1/SqlBeaver-1.vsix";
        private const string ReleaseJson = "{\"assets\":[{\"browser_download_url\":\"" + Asset + "\"}]}";

        [Fact]
        public async Task DownloadsTheReleaseAssetToTheRequestedFile()
        {
            // GitHub embeds the asset URL in the release document, then serves the asset separately.
            // https://docs.github.com/rest/releases/releases#get-the-latest-release
            using (var file = new TemporaryVsix(AppContext.BaseDirectory))
            using (var handler = new ReleaseResponses(Reply(HttpStatusCode.OK, ReleaseJson), Reply(HttpStatusCode.OK, "synthetic VSIX payload")))
            using (var client = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(5) })
            {
                await Program.DownloadLatestVsix(client, file.FilePath);

                Assert.Equal(new[] { "https://api.github.com/repos/hadagalberto/SQL-Beaver/releases/latest", Asset }, handler.Requests);
                Assert.Equal("synthetic VSIX payload", File.ReadAllText(file.FilePath));
            }
        }

        [Theory]
        [InlineData(HttpStatusCode.Forbidden, "ignored", HttpStatusCode.OK, 1, "última release no GitHub (HTTP 403)")]
        [InlineData(HttpStatusCode.OK, "this is not a release document", HttpStatusCode.OK, 1, "resposta de release inválida")]
        [InlineData(HttpStatusCode.OK, "{\"assets\":[]}", HttpStatusCode.OK, 1, "não tem um VSIX válido")]
        [InlineData(HttpStatusCode.OK, ReleaseJson, HttpStatusCode.NotFound, 2, "baixar o VSIX no GitHub (HTTP 404)")]
        public async Task FailuresIdentifyTheDownloadStageWithoutWritingAnAsset(HttpStatusCode releaseStatus, string json,
            HttpStatusCode assetStatus, int requestCount, string message)
        {
            // RFC 9110 §15.5.4–15.5.5: neither a forbidden nor a missing response is an asset.
            using (var file = new TemporaryVsix(AppContext.BaseDirectory))
            using (var handler = new ReleaseResponses(Reply(releaseStatus, json), Reply(assetStatus, "synthetic upstream error")))
            using (var client = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(5) })
            {
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Program.DownloadLatestVsix(client, file.FilePath));
                Assert.Contains(message, error.Message);
                Assert.DoesNotContain("synthetic upstream error", error.Message);
                Assert.Equal(requestCount, handler.Requests.Count);
                Assert.Equal(0, new FileInfo(file.FilePath).Length);
            }
        }

        [Fact]
        public async Task AnEmptyAssetCannotBePassedToTheInstaller()
        {
            // Even an HTTP 200 response cannot supply a VSIX without a response body.
            using (var file = new TemporaryVsix(AppContext.BaseDirectory))
            using (var handler = new ReleaseResponses(Reply(HttpStatusCode.OK, ReleaseJson), Reply(HttpStatusCode.OK, "")))
            using (var client = new HttpClient(handler, disposeHandler: false) { Timeout = TimeSpan.FromSeconds(5) })
            {
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Program.DownloadLatestVsix(client, file.FilePath));
                Assert.Contains("VSIX baixado está vazio", error.Message);
                Assert.Equal(2, handler.Requests.Count);
            }
        }

        [Theory]
        [InlineData(false, "Verifique sua conexão")]
        [InlineData(true, "tempo limite")]
        public async Task TransportFailuresExplainHowToRecover(bool timedOut, string message)
        {
            // Use immediate failures to test translation without clocks or a remote service.
            Exception failure = timedOut ? (Exception)new TaskCanceledException() : new HttpRequestException();
            using (var file = new TemporaryVsix(AppContext.BaseDirectory))
            using (var client = new HttpClient(new FailedDownload(failure)) { Timeout = TimeSpan.FromSeconds(5) })
            {
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Program.DownloadLatestVsix(client, file.FilePath));
                Assert.Contains(message, error.Message);
                Assert.IsAssignableFrom(failure.GetType(), error.InnerException);
                Assert.Equal(0, new FileInfo(file.FilePath).Length);
            }
        }

        [Theory]
        [InlineData(false, false, true)]
        [InlineData(true, false, true)]
        [InlineData(false, true, true)]
        [InlineData(true, true, false)]
        public void PurgeRequiresACompletedBackup(bool purge, bool backupBlocked, bool canProceed)
        {
            string root = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid().ToString("N"));
            string config = Path.Combine(root, "SqlBeaver");
            string original = Path.Combine(config, "synthetic.txt");
            string backup = Path.Combine(root, "backup");
            string backupFile = Path.Combine(backup, "synthetic.txt");
            var errors = new List<string>();
            var warnings = new List<string>();

            try
            {
                Directory.CreateDirectory(config);
                File.WriteAllText(original, "synthetic preferences");
                if (backupBlocked) File.WriteAllText(backup, "block directory creation");

                // A directory cannot be created at an existing file. The source
                // must remain intact when the requested backup cannot be made.
                Assert.Equal(canProceed, Program.ApplyConfigurationPolicy(config, backup, purge, _ => { }, warnings.Add, errors.Add));
                if (purge && !backupBlocked) Assert.False(Directory.Exists(config));
                else Assert.Equal("synthetic preferences", File.ReadAllText(original));

                if (backupBlocked)
                {
                    Assert.Contains("Os dados foram preservados", Assert.Single(purge ? errors : warnings));
                    Assert.Empty(purge ? warnings : errors);
                }
                else
                {
                    Assert.Equal("synthetic preferences", File.ReadAllText(backupFile));
                    Assert.Empty(errors);
                    Assert.Empty(warnings);
                }
            }
            finally
            {
                if (Directory.Exists(config)) { File.Delete(original); Directory.Delete(config); }
                if (Directory.Exists(backup)) { File.Delete(backupFile); Directory.Delete(backup); }
                else File.Delete(backup);
                Directory.Delete(root);
            }
        }

        private static HttpResponseMessage Reply(HttpStatusCode status, string body)
            => new HttpResponseMessage(status) { Content = new StringContent(body) };

        private sealed class ReleaseResponses : HttpMessageHandler
        {
            private readonly Queue<HttpResponseMessage> _responses;
            internal List<string> Requests { get; } = new List<string>();

            internal ReleaseResponses(params HttpResponseMessage[] responses)
                => _responses = new Queue<HttpResponseMessage>(responses);

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Assert.Equal(HttpMethod.Get, request.Method);
                Requests.Add(request.RequestUri.AbsoluteUri);
                return Task.FromResult(_responses.Dequeue());
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                    foreach (var response in _responses) response.Dispose();
                base.Dispose(disposing);
            }
        }

        private sealed class FailedDownload : HttpMessageHandler
        {
            private readonly Exception _failure;
            internal FailedDownload(Exception failure) => _failure = failure;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
                => Task.FromException<HttpResponseMessage>(_failure);
        }
    }
}
