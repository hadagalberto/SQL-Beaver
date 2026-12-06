using System.Runtime.Serialization;

namespace SqlBeaver.Ai
{
    /// <summary>
    /// Configuração de IA persistida em %LOCALAPPDATA%\SqlBeaver\ai.json.
    /// A chave é guardada em <see cref="KeyProtected"/> (base64 do blob DPAPI) — nunca em texto puro.
    /// </summary>
    [DataContract(Namespace = "")]
    public sealed class AiConfig
    {
        [DataMember(Name = "provider")]
        public string Provider { get; set; }

        [DataMember(Name = "model")]
        public string Model { get; set; }

        /// <summary>"scope" | "none" | "all".</summary>
        [DataMember(Name = "schemaScope")]
        public string SchemaScope { get; set; }

        /// <summary>Base64 do blob DPAPI da chave de API (ou null).</summary>
        [DataMember(Name = "keyProtected")]
        public string KeyProtected { get; set; }

        /// <summary>"true" | "false" | null. String (não bool) para distinguir ausente de false
        /// em ai.json antigos: ausente/null → tratado como ligado por <see cref="AiConfigResolver.AutoGenerateOnEnter"/>.</summary>
        [DataMember(Name = "autoGenerateOnEnter")]
        public string AutoGenerateOnEnter { get; set; }

        public static AiConfig CreateDefault() => new AiConfig
        {
            Provider = "anthropic",
            Model = "",
            SchemaScope = "scope",
            KeyProtected = null,
            AutoGenerateOnEnter = "true",
        };

        /// <summary>Serializa no mesmo formato do arquivo ai.json. Não inclui o plaintext da chave.</summary>
        public string Serialize() => Serialize(KeyProtected);

        internal string Serialize(string protectedKey)
        {
            return
                "{\r\n" +
                $"  \"provider\": {AiJson.Serialize(Provider ?? "anthropic")},\r\n" +
                $"  \"model\": {AiJson.Serialize(Model ?? "")},\r\n" +
                $"  \"schemaScope\": {AiJson.Serialize(SchemaScope ?? "scope")},\r\n" +
                $"  \"keyProtected\": {AiJson.Serialize(protectedKey)},\r\n" +
                $"  \"autoGenerateOnEnter\": {AiJson.Serialize(AutoGenerateOnEnter ?? "true")}\r\n" +
                "}\r\n";
        }

        /// <summary>
        /// Desserializa o JSON com defaults garantidos para membros ausentes.
        /// JSON nulo/vazio/inválido retorna defaults — nunca lança.
        /// </summary>
        public static AiConfig Load(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return CreateDefault();

            try
            {
                AiConfig cfg = AiJson.Deserialize<AiConfig>(json) ?? CreateDefault();
                cfg.Provider = cfg.Provider ?? "anthropic";
                cfg.Model = cfg.Model ?? "";
                cfg.SchemaScope = cfg.SchemaScope ?? "scope";
                cfg.AutoGenerateOnEnter = cfg.AutoGenerateOnEnter ?? "true";
                return cfg;
            }
            catch
            {
                return CreateDefault();
            }
        }
    }
}
