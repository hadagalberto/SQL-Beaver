using SqlBeaver.Ai;
using Xunit;

namespace SqlBeaver.Tests
{
    public class AiConfigTests
    {
        // ── Resolver (puro) ───────────────────────────────────────────────────

        [Fact]
        public void NormalizeScope_KnownAndUnknown()
        {
            Assert.Equal(AiSchemaScope.None, AiConfigResolver.NormalizeScope("none"));
            Assert.Equal(AiSchemaScope.All, AiConfigResolver.NormalizeScope("ALL"));
            Assert.Equal(AiSchemaScope.Scope, AiConfigResolver.NormalizeScope("scope"));
            Assert.Equal(AiSchemaScope.Scope, AiConfigResolver.NormalizeScope("xpto")); // desconhecido → Scope
            Assert.Equal(AiSchemaScope.Scope, AiConfigResolver.NormalizeScope(null));
        }

        [Fact]
        public void NormalizeProvider_KnownAndUnknown()
        {
            Assert.Equal("openai", AiConfigResolver.NormalizeProvider("openai"));
            Assert.Equal("anthropic", AiConfigResolver.NormalizeProvider("desconhecido"));
            Assert.Equal("anthropic", AiConfigResolver.NormalizeProvider(null));
        }

        // ── AutoGenerateOnEnter (default ON; só "false" desliga) ──────────────

        [Fact]
        public void AutoGenerateOnEnter_FalseString_IsOff()
        {
            Assert.False(AiConfigResolver.AutoGenerateOnEnter(new AiConfig { AutoGenerateOnEnter = "false" }));
            Assert.False(AiConfigResolver.AutoGenerateOnEnter(new AiConfig { AutoGenerateOnEnter = "FALSE" }));
        }

        [Fact]
        public void AutoGenerateOnEnter_NullOrAbsent_IsOn()
        {
            Assert.True(AiConfigResolver.AutoGenerateOnEnter(new AiConfig { AutoGenerateOnEnter = null }));
            Assert.True(AiConfigResolver.AutoGenerateOnEnter(new AiConfig()));
            Assert.True(AiConfigResolver.AutoGenerateOnEnter(null));
        }

        [Fact]
        public void AutoGenerateOnEnter_TrueOrOther_IsOn()
        {
            Assert.True(AiConfigResolver.AutoGenerateOnEnter(new AiConfig { AutoGenerateOnEnter = "true" }));
            Assert.True(AiConfigResolver.AutoGenerateOnEnter(new AiConfig { AutoGenerateOnEnter = "xpto" }));
        }

        [Fact]
        public void AutoGenerateOnEnter_RoundtripsThroughJson()
        {
            AiConfig def = AiConfig.CreateDefault();
            Assert.Equal("true", def.AutoGenerateOnEnter);

            var off = new AiConfig { Provider = "anthropic", SchemaScope = "scope", AutoGenerateOnEnter = "false" };
            AiConfig loaded = AiConfig.Load(off.Serialize());
            Assert.Equal("false", loaded.AutoGenerateOnEnter);
            Assert.False(AiConfigResolver.AutoGenerateOnEnter(loaded));
        }

        // ── AiConfig serialize/load roundtrip ─────────────────────────────────

        [Fact]
        public void Config_SerializeLoad_Roundtrip()
        {
            var cfg = new AiConfig
            {
                Provider = "openai",
                Model = "gpt-4o",
                SchemaScope = "all",
                KeyProtected = "AQAAANCMnd8B",
            };

            AiConfig loaded = AiConfig.Load(cfg.Serialize());

            Assert.Equal("openai", loaded.Provider);
            Assert.Equal("gpt-4o", loaded.Model);
            Assert.Equal("all", loaded.SchemaScope);
            Assert.Equal("AQAAANCMnd8B", loaded.KeyProtected);
        }

        [Fact]
        public void Config_NullKeyProtected_LoadsAsNull()
        {
            AiConfig def = AiConfig.CreateDefault();
            AiConfig loaded = AiConfig.Load(def.Serialize());

            Assert.Equal("anthropic", loaded.Provider);
            Assert.Equal("scope", loaded.SchemaScope);
            Assert.Null(loaded.KeyProtected);
        }

        [Fact]
        public void Config_InvalidJson_ReturnsDefault()
        {
            AiConfig loaded = AiConfig.Load("{ not json");
            Assert.Equal("anthropic", loaded.Provider);
            Assert.Equal("scope", loaded.SchemaScope);
        }

        [Fact]
        public void Config_IgnoresNestedKeysFromUnknownObjects()
        {
            // Only the root members participate in this configuration contract.
            var cfg = AiConfig.Load("{\"schemaScope\":\"none\",\"unknown\":{\"schemaScope\":\"all\",\"provider\":\"openai\"}}");
            Assert.Equal("none", cfg.SchemaScope);
            Assert.Equal("anthropic", cfg.Provider);
        }

        [Fact]
        public void Config_UsesValidJsonEscapesForControlCharacters()
        {
            // RFC 8259 §7 requires escaping U+0000 through U+001F in JSON strings.
            var cfg = new AiConfig { Model = "name\tline\r\n" };
            string json = cfg.Serialize();
            Assert.Contains("\"model\": \"name\\tline\\r\\n\"", json);
            Assert.Equal("name\tline\r\n", AiConfig.Load(json).Model);
        }

        [Fact]
        public void SavingAReplacementKeyPublishesItOnlyAfterEncryptionAndStorageSucceed()
        {
            // Failed DPAPI or I/O must preserve the previous encrypted credential and surface a failure.
            var cfg = new AiConfig { KeyProtected = "old-protected" };
            string plaintext = "synthetic-" + new string('0', 24);
            bool wrote = false;
            Assert.Throws<System.InvalidOperationException>(() =>
                AiConfigStore.Persist(cfg, plaintext, _ => null, _ => wrote = true));
            Assert.False(wrote);
            Assert.Equal("old-protected", cfg.KeyProtected);

            Assert.Throws<System.IO.IOException>(() => AiConfigStore.Persist(cfg, plaintext, _ => "new-protected",
                _ => throw new System.IO.IOException("synthetic write failure")));
            Assert.Equal("old-protected", cfg.KeyProtected);

            string saved = null;
            AiConfigStore.Persist(cfg, plaintext, _ => "new-protected", json => saved = json);
            Assert.DoesNotContain(plaintext, saved);
            Assert.Contains("\"keyProtected\": \"new-protected\"", saved);
            Assert.Equal("new-protected", cfg.KeyProtected);
        }
    }
}
