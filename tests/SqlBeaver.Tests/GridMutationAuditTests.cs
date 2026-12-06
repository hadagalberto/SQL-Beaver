using System;
using SqlBeaver.Scripting;
using Xunit;

namespace SqlBeaver.Tests
{
    public class GridMutationAuditTests
    {
        private static GridData PartialKey => new GridData(
            new[] { new GridColumn("Id", typeof(int)), new GridColumn("Name", typeof(string)) },
            new[] { new[] { "9", "synthetic" } });

        [Theory]
        [InlineData("TenantId")]
        [InlineData("ID")]
        public void PartialOrAmbiguousPrimaryKeyDoesNotGenerateWritablePredicate(string secondKey)
        {
            // Id 9 may be present for multiple tenants. No row may match until all PK parts exist.
            var keys = new[] { "Id", secondKey };
            Assert.Contains("UPDATE dbo.Items SET [Id] = 9, [Name] = N'synthetic' WHERE /* defina a chave */ 1 = 0;",
                UpdateScriptBuilder.Build(PartialKey, "dbo.Items", keys));
            Assert.Contains("DELETE FROM dbo.Items WHERE /* defina a chave */ 1 = 0;",
                DeleteScriptBuilder.Build(PartialKey, "dbo.Items", keys));

            // ON false marks every source row as unmatched, so INSERT must have its own false predicate.
            // https://learn.microsoft.com/sql/t-sql/statements/merge-transact-sql
            string merge = MergeScriptBuilder.Build(PartialKey, "dbo.Items", keys);
            Assert.Contains("ON /* defina a chave */ 1 = 0\r\n", merge);
            Assert.Contains("WHEN NOT MATCHED AND /* confirme a chave antes de inserir */ 1 = 0 THEN INSERT", merge);
        }

        [Fact]
        public void CompleteCompositeKeyStillUsesAllItsComponents()
        {
            var data = new GridData(new[] { new GridColumn("TenantId", typeof(int)), new GridColumn("Id", typeof(int)) },
                new[] { new[] { "5", "9" } });
            var keys = new[] { "Id", "TenantId" };

            Assert.Equal("DELETE FROM dbo.Items WHERE [TenantId] = 5 AND [Id] = 9;\r\n",
                DeleteScriptBuilder.Build(data, "dbo.Items", keys));
            Assert.Contains("ON alvo.[TenantId] = origem.[TenantId] AND alvo.[Id] = origem.[Id]",
                MergeScriptBuilder.Build(data, "dbo.Items", keys));
            // An UPDATE requires at least one SET assignment. Every available column is a key.
            Assert.Empty(UpdateScriptBuilder.Build(data, "dbo.Items", keys));
        }

        [Fact]
        public void EmptyGridDoesNotProduceInvalidMergeValues()
        {
            // A VALUES table constructor needs at least one row.
            var data = new GridData(PartialKey.Columns, Array.Empty<string[]>());
            Assert.Empty(MergeScriptBuilder.Build(data, "dbo.Items", new[] { "Id" }));
        }
    }
}
