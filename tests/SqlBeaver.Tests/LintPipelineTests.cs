using System.IO;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using SqlBeaver.Linting;
using Xunit;

namespace SqlBeaver.Tests
{
    public class LintPipelineTests
    {
        [Fact]
        public void SavedSettings_DisableOnlyTheMatchingRule()
        {
            // Disabling the wildcard rule should leave the unqualified table warning.
            // Counting from one, "Items" starts at column 15 and occupies five characters.
            var fragment = Parse("-- synthetic fixture\nSELECT * FROM Items;");
            var settings = LintSettings.Load("{\"disabledRules\":[\"SELECT-STAR\"],\"extra\":\"a\\\" ,]} b\"}");

            var diagnostic = Assert.Single(LintRuleSet.CreateDefault().Inspect(fragment, settings.DisabledRules));
            Assert.Equal(("missing-schema", 2, 15, 5),
                (diagnostic.RuleId, diagnostic.Line, diagnostic.Column, diagnostic.Length));
        }

        // RFC 8259 sections 4–5 require balanced delimiters and commas between entries.
        // https://www.rfc-editor.org/rfc/rfc8259.html#section-4
        [Theory]
        [InlineData(null)]
        [InlineData("{\"disabledRules\":[\"select-star\"]")]
        [InlineData("{\"disabledRules\":[\"select-star\",]}")]
        [InlineData("{\"disabledRules\":[\"select-star\"], \n}")]
        public void MissingOrMalformedSettings_LeaveDefaultRulesEnabled(string json)
        {
            // README lists both rules as enabled by default. This SELECT uses a wildcard
            // projection and a bare table name, so each rule should produce one diagnostic.
            var fragment = Parse("SELECT * FROM Items;");
            var settings = LintSettings.Load(json);

            Assert.Collection(LintRuleSet.CreateDefault().Inspect(fragment, settings.DisabledRules),
                star => Assert.Equal("select-star", star.RuleId),
                schema => Assert.Equal("missing-schema", schema.RuleId));
        }

        [Fact]
        public void QualifiedProjection_ProducesNoWarnings()
        {
            var fragment = Parse("SELECT ItemId FROM dbo.Items;");

            Assert.Empty(LintRuleSet.CreateDefault().Inspect(fragment, LintSettings.CreateDefault().DisabledRules));
        }

        // RFC 8259 §§4–5 distinguish object member values and array elements. The
        // documented contract reads the top-level array and only its string elements.
        // https://www.rfc-editor.org/rfc/rfc8259.html#section-4
        [Theory]
        [InlineData("{\"disabledRules\":[\"select-star\"],\"future\":{\"disabledRules\":[\"missing-schema\"]}}")]
        [InlineData("{\"disabledRules\":[[\"missing-schema\"],\"select-star\"]}")]
        public void NestedValuesCannotDisableOtherRules(string json)
        {
            var settings = LintSettings.Load(json);
            var fragment = Parse("SELECT * FROM Items;");

            var diagnostic = Assert.Single(LintRuleSet.CreateDefault().Inspect(fragment, settings.DisabledRules));
            Assert.Equal("missing-schema", diagnostic.RuleId);
        }

        private static TSqlFragment Parse(string sql)
        {
            using (var reader = new StringReader(sql))
            {
                var fragment = new TSql170Parser(initialQuotedIdentifiers: true).Parse(reader, out var errors);
                Assert.Empty(errors);
                return fragment;
            }
        }
    }
}
