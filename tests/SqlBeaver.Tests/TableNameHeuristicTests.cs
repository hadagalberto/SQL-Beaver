using SqlBeaver.Scripting;
using Xunit;

namespace SqlBeaver.Tests
{
    public class TableNameHeuristicTests
    {
        [Theory]
        [InlineData("SELECT * FROM dbo.Pessoas WHERE Id = 1", "dbo.Pessoas")]
        [InlineData("select id from [Cadastro].[Pessoas] p join X on 1=1", "[Cadastro].[Pessoas]")]
        [InlineData("SELECT * FROM Pessoas", "Pessoas")]
        [InlineData("SELECT 1", null)]
        [InlineData("", null)]
        [InlineData("-- FROM Comentario\r\nSELECT * FROM Real", "Real")]
        public void ExtractsFirstFromTarget(string query, string expected)
        {
            Assert.Equal(expected, TableNameHeuristic.TryExtract(query));
        }

        [Fact]
        public void NullQuery_ReturnsNull()
        {
            Assert.Null(TableNameHeuristic.TryExtract(null));
        }

        [Fact]
        public void LineComment_WithBlockCommentInside_DoesNotEatNextLine()
        {
            // "-- nota /*" must NOT start a block comment that eats "SELECT * FROM Real"
            Assert.Equal("Real", TableNameHeuristic.TryExtract("-- nota /*\r\nSELECT * FROM Real"));
        }

        [Fact]
        public void SubqueryInnerFrom_ReturnsInnerTableName()
        {
            // Characterizes current behavior: the regex finds the first FROM,
            // which is the outer one; the inner table dbo.X is not returned.
            // If behavior changes this test will catch it.
            Assert.Equal("dbo.X", TableNameHeuristic.TryExtract("SELECT * FROM (SELECT a FROM dbo.X) t"));
        }

        // SQL Server treats ]] as part of a bracketed identifier and allows nested comments.
        // https://learn.microsoft.com/sql/relational-databases/databases/database-identifiers
        [Theory]
        [InlineData("SELECT 'FROM dbo.Decoy' FROM dbo.Items", "dbo.Items")]
        [InlineData("SELECT TRIM('x' FROM Name) FROM dbo.Items", "dbo.Items")]
        [InlineData("SELECT 'abc--def' FROM [a . b] . [x]]y]", "[a . b].[x]]y]")]
        [InlineData("/* outer /* inner */ FROM dbo.Decoy */ SELECT * FROM dbo.Items", "dbo.Items")]
        [InlineData("SELECT * FROM [Remote].[App].[dbo].[Items]", "[Remote].[App].[dbo].[Items]")]
        [InlineData("SELECT * FROM dbo.ReportRows()", null)]
        public void ExtractsExecutableTableReferencesWithoutChangingIdentifiers(string query, string expected)
            => Assert.Equal(expected, TableNameHeuristic.TryExtract(query));

        [Fact]
        public void PrimaryKeyLookupDoesNotSplitDelimitedNamesOrResolveRemoteTargetsAsLocal()
        {
            var target = TableNameHeuristic.ParseLocalTarget("[a.b].[x]]y]");
            Assert.Equal("a.b", target.SchemaIdentifier.Value);
            Assert.Equal("x]y", target.BaseIdentifier.Value);
            Assert.Null(TableNameHeuristic.ParseLocalTarget("otherDb.dbo.Items"));
        }
    }
}
