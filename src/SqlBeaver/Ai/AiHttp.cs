using System;
using System.Net;
using System.Net.Http;

namespace SqlBeaver.Ai
{
    /// <summary>
    /// Infra HTTP compartilhada pelos providers: um <see cref="HttpClient"/> estático
    /// (TLS 1.2 forçado) e o mapeamento de status/erro para mensagens amigáveis (PT-BR).
    /// </summary>
    internal static class AiHttp
    {
        internal static readonly HttpClient Client;

        static AiHttp()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
            catch { /* alguns hosts já têm TLS 1.2 fixo — ignorar */ }

            Client = new HttpClient(CreateHandler())
            {
                Timeout = TimeSpan.FromSeconds(90),
                MaxResponseContentBufferSize = 8 * 1024 * 1024,
            };
        }

        // Only Authorization is cleared on redirects. Provider-specific key headers and SQL
        // in a redirected POST must stay at the explicitly configured provider endpoint.
        internal static HttpClientHandler CreateHandler() => new HttpClientHandler { AllowAutoRedirect = false };

        /// <summary>Mensagem amigável (PT-BR) para um status HTTP não-2xx.</summary>
        internal static string MapStatus(int code)
        {
            switch (code)
            {
                case 400:
                    return "o provedor rejeitou a solicitação (HTTP 400). Confira o modelo nas configurações de IA.";
                case 401:
                case 403:
                    return "chave de API inválida ou sem permissão";
                case 404:
                    return "recurso de IA não encontrado (HTTP 404). Confira se o modelo está disponível no provedor escolhido.";
                case 429:
                    return "limite de uso atingido — tente mais tarde";
                case 500:
                case 502:
                case 503:
                case 504:
                    return $"o provedor de IA está com problemas (HTTP {code}). Tente novamente mais tarde.";
                default:
                    return $"erro da IA (status {code})";
            }
        }

        internal const string NetworkError = "falha de rede ou tempo esgotado ao consultar a IA";
    }
}
