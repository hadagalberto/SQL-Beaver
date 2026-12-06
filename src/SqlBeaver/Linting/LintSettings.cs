using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace SqlBeaver.Linting
{
    /// <summary>
    /// Configuração de lint persistida em %LOCALAPPDATA%\SqlBeaver\lint.json.
    /// </summary>
    [DataContract(Namespace = "")]
    public sealed class LintSettings
    {
        [DataMember(Name = "disabledRules")]
        public string[] DisabledRules { get; set; }

        public static LintSettings CreateDefault() => new LintSettings
        {
            DisabledRules = new string[0],
        };

        /// <summary>
        /// Desserializa o JSON. JSON nulo/vazio/inválido retorna defaults — nunca lança.
        /// </summary>
        public static LintSettings Load(string json)
        {
            if (string.IsNullOrWhiteSpace(json) || !HasCompleteContainers(json))
                return CreateDefault();

            try
            {
                LintSettings settings = CreateDefault();
                byte[] bytes = Encoding.UTF8.GetBytes(json);

                using (XmlDictionaryReader reader = JsonReaderWriterFactory.CreateJsonReader(
                    bytes, XmlDictionaryReaderQuotas.Max))
                {
                    if (!reader.Read() || reader.GetAttribute("type") != "object")
                        return settings;

                    while (reader.Read())
                    {
                        if (reader.NodeType != XmlNodeType.Element) continue;

                        if (reader.Depth == 1 && reader.Name == "disabledRules" && reader.GetAttribute("type") == "array")
                        {
                            // Array element — collect item children
                            var items = new List<string>();
                            // The array is encoded as:
                            //   <disabledRules type="array">
                            //     <item type="string">rule-id</item>
                            //     ...
                            //   </disabledRules>
                            using (XmlReader sub = reader.ReadSubtree())
                            {
                                sub.Read(); // <disabledRules>
                                while (sub.Read())
                                {
                                    if (sub.NodeType == XmlNodeType.Element && sub.Depth == 1 && sub.Name == "item" &&
                                        sub.GetAttribute("type") == "string")
                                    {
                                        if (sub.Read() && sub.NodeType == XmlNodeType.Text)
                                            items.Add(sub.Value);
                                    }
                                }
                            }
                            settings.DisabledRules = items.ToArray();
                        }
                    }
                }

                return settings;
            }
            catch
            {
                return CreateDefault();
            }
        }

        // O reader do .NET Framework aceita fechamento ausente e vírgulas finais.
        // Verifica esses delimitadores antes de delegar a leitura dos valores ao reader.
        private static bool HasCompleteContainers(string json)
        {
            int depth = 0;
            bool inString = false;
            char previous = '\0';

            for (int i = 0; i < json.Length; i++)
            {
                char current = json[i];
                if (inString)
                {
                    if (current == '\\') i++;
                    else if (current == '"') inString = false;
                    continue;
                }
                if (char.IsWhiteSpace(current)) continue;

                switch (current)
                {
                    case '"':
                        inString = true;
                        break;
                    case '{':
                    case '[':
                        depth++;
                        break;
                    case '}':
                    case ']':
                        if (previous == ',' || depth == 0) return false;
                        depth--;
                        break;
                }
                previous = current;
            }

            return !inString && depth == 0;
        }
    }
}
