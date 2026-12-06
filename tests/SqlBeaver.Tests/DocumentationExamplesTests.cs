using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using SqlBeaver.Ai;
using SqlBeaver.Environments;
using SqlBeaver.Formatting;
using SqlBeaver.Linting;
using SqlBeaver.Snippets;
using Xunit;

namespace SqlBeaver.Tests
{
    public class DocumentationExamplesTests
    {
        [Fact]
        public void EnvironmentExampleMatchesBothPatternsAndRequiresConfirmation()
        {
            var rules = EnvironmentClassifier.Load(Sample("environments"));
            var match = EnvironmentClassifier.Match(rules, "PROD-01", "Sales2");

            // prod-* accepts any suffix and Sales? accepts exactly one trailing character.
            Assert.NotNull(match);
            Assert.Equal("Produção", match.Name);
            Assert.Equal("#C0392B", match.Color);
            Assert.True(match.ConfirmExecute);
            Assert.Null(EnvironmentClassifier.Match(rules, "prod-01", "Sales12"));
            Assert.Null(EnvironmentClassifier.Match(rules, "dev-01", "Sales2"));
        }

        [Fact]
        public void SnippetExampleExpandsToSqlWithAnEditableDefaultAndFinalCaret()
        {
            var snippets = SnippetCatalog.Load(Sample("snippets"));

            // The first field is the one-character numeral after "SELECT ", and $0$
            // follows the terminator. Fast path in comments must leave the shortcut untouched.
            Assert.True(SnippetEngine.TryExpand("ONEVAL", snippets, out var expanded));
            Assert.Equal("SELECT 1;", expanded.ReplacementText);
            Assert.Collection(expanded.Placeholders,
                first => Assert.Equal((1, 7, 1), (first.Order, first.Offset, first.Length)),
                final => Assert.Equal((0, 9, 0), (final.Order, final.Offset, final.Length)));
            Assert.False(SnippetEngine.TryExpand("-- oneval", snippets, out _));
        }

        [Fact]
        public void LintExampleDisablesOnlyTheWildcardDiagnostic()
        {
            using (var reader = new StringReader("SELECT * FROM Items;"))
            {
                var fragment = new Microsoft.SqlServer.TransactSql.ScriptDom.TSql170Parser(true).Parse(reader, out var errors);
                Assert.Empty(errors);

                // The table still has no schema qualifier, independently of the wildcard projection.
                var settings = LintSettings.Load(Sample("lint"));
                var warning = Assert.Single(LintRuleSet.CreateDefault().Inspect(fragment, settings.DisabledRules));
                Assert.Equal("missing-schema", warning.RuleId);
            }
        }

        [Fact]
        public void FormatExampleUsesLowercaseAndKeepsFromOnTheSameLine()
        {
            var options = FormatOptions.Load(Sample("format"));

            // T-SQL keywords can change case without changing the user's identifiers.
            Assert.Equal(2, options.IndentationSize);
            Assert.True(SqlFormatterService.TryFormat("SELECT ItemId FROM dbo.Items;", options, out var sql, out var error, out _), error);
            Assert.Equal("select ItemId from dbo.Items;", sql.Trim());
        }

        [Fact]
        public void AiExampleDisablesOptionalContextAndAutomaticGeneration()
        {
            var config = AiConfig.Load(Sample("ai"));

            // The example deliberately omits credentials and selects the named provider with its default model.
            Assert.Equal("openrouter", AiConfigResolver.NormalizeProvider(config.Provider));
            Assert.Equal("", config.Model);
            Assert.Equal(AiSchemaScope.None, AiConfigResolver.NormalizeScope(config.SchemaScope));
            Assert.False(AiConfigResolver.AutoGenerateOnEnter(config));
            Assert.Null(config.KeyProtected);
        }

        private static string Sample(string name)
        {
            string doc = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Documentation", "CONFIGURATION.md"));
            var matches = Regex.Matches(doc, $"(?m)^<!-- sample: {name} -->\r?\n```json\r?\n([\\s\\S]*?)^```\r?$");
            return Assert.Single(matches.Cast<Match>()).Groups[1].Value;
        }
    }
}
