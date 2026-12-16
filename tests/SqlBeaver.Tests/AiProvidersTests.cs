using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SqlBeaver.Ai;
using Xunit;

namespace SqlBeaver.Tests
{
    public class AiProvidersTests
    {
        // RFC 9110 §§15.5.1, 15.5.5 and 15.6.4 distinguish bad requests, missing
        // resources and temporary outages. Configuration checks only help the first two.
        // https://www.rfc-editor.org/rfc/rfc9110.html#section-15
        [Theory]
        [InlineData(400, "Confira o modelo nas configurações de IA")]
        [InlineData(404, "modelo está disponível no provedor escolhido")]
        [InlineData(503, "Tente novamente mais tarde")]
        public void ProviderFailureMessagesIncludeTheStatusAndAnAction(int code, string action)
        {
            string message = AiHttp.MapStatus(code);
            Assert.Contains($"HTTP {code}", message);
            Assert.Contains(action, message);
        }

        private static AiRequest Req() => new AiRequest
        {
            System = "Você é um especialista em T-SQL.",
            // Contém aspas e quebra de linha — força o escape JSON correto.
            User = "SELECT [Nome]\nFROM Pessoas\nWHERE Nome = 'O''Brien'",
            MaxTokens = 1024,
        };

        // ── Anthropic ─────────────────────────────────────────────────────────

        [Fact]
        public void Anthropic_BuildRequestBody_ContainsModelAndUserText()
        {
            string json = AnthropicProvider.BuildRequestBody(Req(), "claude-opus-4-8");
            Assert.Contains("claude-opus-4-8", json);
            Assert.Contains("'O''Brien'", json);          // SQL preservado verbatim
            Assert.Contains("\\n", json);                  // quebra de linha escapada
            Assert.DoesNotContain("\n", json);             // sem quebra de linha literal
            Assert.Contains("\"max_tokens\"", json);
            Assert.DoesNotContain("temperature", json); // modelos atuais 400 em temperature
        }

        [Fact]
        public void Anthropic_ExtractText_ReturnsFirstTextBlock()
        {
            string sample =
                "{\"id\":\"msg_1\",\"type\":\"message\",\"role\":\"assistant\"," +
                "\"content\":[{\"type\":\"text\",\"text\":\"SELECT 1\"}]," +
                "\"model\":\"claude-opus-4-8\",\"stop_reason\":\"end_turn\"}";
            Assert.Equal("SELECT 1", AnthropicProvider.ExtractText(sample));
        }

        [Fact]
        public void Anthropic_ExtractText_EmptyShape_Throws()
        {
            Assert.Throws<InvalidOperationException>(() =>
                AnthropicProvider.ExtractText("{\"content\":[]}"));
        }

        // ── OpenAI ────────────────────────────────────────────────────────────

        [Fact]
        public void OpenAi_BuildRequestBody_ContainsModelAndMessages()
        {
            string json = OpenAiProvider.BuildRequestBody(Req(), "gpt-4o");
            Assert.Contains("gpt-4o", json);
            Assert.Contains("'O''Brien'", json);
            Assert.Contains("\\n", json);
            Assert.Contains("\"system\"", json);
            Assert.Contains("\"user\"", json);
        }

        [Fact]
        public void OpenAi_ExtractText_ReturnsChoiceContent()
        {
            string sample =
                "{\"id\":\"chatcmpl-1\",\"object\":\"chat.completion\"," +
                "\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":\"SELECT 2\"}," +
                "\"finish_reason\":\"stop\"}]}";
            Assert.Equal("SELECT 2", OpenAiProvider.ExtractText(sample));
        }

        [Fact]
        public void OpenAi_ExtractText_NoChoices_Throws()
        {
            Assert.Throws<InvalidOperationException>(() =>
                OpenAiProvider.ExtractText("{\"choices\":[]}"));
        }

        // ── Gemini ────────────────────────────────────────────────────────────

        [Fact]
        public void Gemini_BuildRequestBody_ContainsUserTextAndConfig()
        {
            string json = GeminiProvider.BuildRequestBody(Req(), "gemini-1.5-pro");
            Assert.Contains("'O''Brien'", json);
            Assert.Contains("\\n", json);
            Assert.Contains("systemInstruction", json);
            Assert.Contains("maxOutputTokens", json);
        }

        [Fact]
        public void Gemini_ExtractText_ReturnsFirstPart()
        {
            string sample =
                "{\"candidates\":[{\"content\":{\"role\":\"model\"," +
                "\"parts\":[{\"text\":\"SELECT 3\"}]},\"finishReason\":\"STOP\"}]}";
            Assert.Equal("SELECT 3", GeminiProvider.ExtractText(sample));
        }

        [Fact]
        public void Gemini_ExtractText_NoCandidates_Throws()
        {
            Assert.Throws<InvalidOperationException>(() =>
                GeminiProvider.ExtractText("{\"candidates\":[]}"));
        }

        [Fact]
        public void Gemini_ExtractText_SkipsThoughtParts()
        {
            // Modelo "thinking": a 1ª parte é raciocínio (thought=true) e deve ser ignorada.
            string sample =
                "{\"candidates\":[{\"content\":{\"role\":\"model\",\"parts\":[" +
                "{\"text\":\"Vou pensar... talvez a tabela X\",\"thought\":true}," +
                "{\"text\":\"SELECT 9\"}]}}]}";
            Assert.Equal("SELECT 9", GeminiProvider.ExtractText(sample));
        }

        [Fact]
        public void Gemini_DefaultModel_IsFlash35()
        {
            Assert.Equal("gemini-3.5-flash", new GeminiProvider().DefaultModel);
        }

        // The Gemini REST contract uses one model path segment and the x-goog-api-key header.
        // https://ai.google.dev/api/generate-content
        [Theory]
        [InlineData("gemini-2.5-flash", "gemini-2.5-flash")]
        [InlineData("model?mode=other#fragment", "model%3Fmode%3Dother%23fragment")]
        public void Gemini_RequestKeepsCredentialsOutOfUriAndModelInItsSegment(string model, string encoded)
        {
            string key = "synthetic-" + new string('0', 24);
            using (var request = GeminiProvider.BuildRequest(Req(), model, key))
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/" + encoded + ":generateContent",
                    request.RequestUri.AbsoluteUri);
                Assert.Equal(key, request.Headers.GetValues("x-goog-api-key").Single());
            }
        }

        // AllowAutoRedirect=false returns any 3xx to the caller, preventing redirect replay of
        // custom key headers and the SQL body. https://learn.microsoft.com/dotnet/api/system.net.http.httpclienthandler.allowautoredirect
        [Fact]
        public void ProviderTransportDeclinesRedirectsAndBoundsBufferedResponses()
        {
            using (var handler = AiHttp.CreateHandler())
                Assert.False(handler.AllowAutoRedirect);
            Assert.InRange(AiHttp.Client.MaxResponseContentBufferSize, 1, 8 * 1024 * 1024);
        }

        [Fact]
        public async Task ProviderTransportReturns307InsteadOfReplayingKeyHeader()
        {
            using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
            using (var handler = AiHttp.CreateHandler())
            using (var client = new HttpClient(handler))
            {
                handler.UseProxy = false;
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                try
                {
                    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
                    string key = "synthetic-" + new string('0', 24);
                    var uri = new Uri($"http://127.0.0.1:{port}/provider");
                    using (deadline.Token.Register(listener.Stop))
                    using (var request = new HttpRequestMessage(HttpMethod.Post, uri))
                    {
                        request.Headers.Add("x-goog-api-key", key);
                        Task<string> server = SendRedirectAsync(listener, deadline.Token);
                        using (var response = await client.SendAsync(request, deadline.Token))
                        {
                            // RFC 9110 §15.4.8 preserves the method on a 307 redirect. The provider
                            // transport must return the 307 and leave the destination uncontacted.
                            Assert.Equal(HttpStatusCode.TemporaryRedirect, response.StatusCode);
                            Assert.Equal("/unexpected", response.Headers.Location.OriginalString);
                        }
                        Assert.Contains("x-goog-api-key: " + key, await server, StringComparison.OrdinalIgnoreCase);
                        Assert.False(listener.Pending());
                    }
                }
                finally
                {
                    listener.Stop();
                }
            }
        }

        private static async Task<string> SendRedirectAsync(TcpListener listener, CancellationToken token)
        {
            using (TcpClient incoming = await listener.AcceptTcpClientAsync())
            using (token.Register(incoming.Close))
            using (NetworkStream stream = incoming.GetStream())
            {
                var header = new byte[4096];
                int count = 0;
                string text = "";
                while (count < header.Length && !text.Contains("\r\n\r\n"))
                {
                    int read = await stream.ReadAsync(header, count, header.Length - count, token);
                    if (read == 0) break;
                    count += read;
                    text = Encoding.ASCII.GetString(header, 0, count);
                }
                byte[] redirect = Encoding.ASCII.GetBytes(
                    "HTTP/1.1 307 Temporary Redirect\r\nLocation: /unexpected\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(redirect, 0, redirect.Length, token);
                return text;
            }
        }

        [Fact]
        public void NullElementsInProviderArraysReportMissingText()
        {
            // An array slot carrying JSON null cannot contain a message or a candidate body.
            Assert.Throws<InvalidOperationException>(() => OpenAiProvider.ExtractText("{\"choices\":[null]}"));
            Assert.Throws<InvalidOperationException>(() => GeminiProvider.ExtractText("{\"candidates\":[null]}"));
        }

        // ── Registro ──────────────────────────────────────────────────────────

        [Fact]
        public void AiProviders_ById_KnownAndUnknown()
        {
            Assert.Equal("openai", AiProviders.ById("openai").Id);
            Assert.Equal("gemini", AiProviders.ById("GEMINI").Id);
            Assert.Equal("openrouter", AiProviders.ById("OpenRouter").Id);
            Assert.Equal("anthropic", AiProviders.ById("nope").Id); // default
            Assert.Equal("anthropic", AiProviders.ById(null).Id);
            Assert.Equal(4, AiProviders.All.Count);
        }

        [Fact]
        public void OpenRouter_DefaultModel_IsFreeRouter()
        {
            Assert.Equal("openrouter/free", new OpenRouterProvider().DefaultModel);
        }

        [Fact]
        public void OpenRouter_ReusesOpenAiBody_WithChosenModel()
        {
            // OpenRouter usa o mesmo corpo do OpenAI; garante que o modelo escolhido vai no JSON.
            var req = new AiRequest { System = "s", User = "u", MaxTokens = 128 };
            string json = OpenAiProvider.BuildRequestBody(req, "openrouter/free");
            // DataContractJsonSerializer escapa '/' como '\/' — checa as partes do id do modelo.
            Assert.Contains("openrouter", json);
            Assert.Contains("free", json);
            Assert.Contains("\"messages\"", json);
        }
    }
}
