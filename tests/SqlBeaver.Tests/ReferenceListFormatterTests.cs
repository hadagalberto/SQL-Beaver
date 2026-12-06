using System.Collections.Generic;
using SqlBeaver.Navigation;
using Xunit;

namespace SqlBeaver.Tests
{
    public class ReferenceListFormatterTests
    {
        [Fact]
        public void ReportMetadataCannotStartAnExecutableSqlLine()
        {
            // A T-SQL line comment ends at a line break. Names must stay on the comment line.
            // https://learn.microsoft.com/sql/t-sql/language-elements/comment-transact-sql
            var refs = new[] { new ReferenceListFormatter.ReferencedObject("dbo", "child\r\nlabel") };
            string report = ReferenceListFormatter.Format("parent\nlabel", "synthetic", "db", refs);
            Assert.Contains("-- Referências a 'parent label'", report);
            Assert.Contains("-- [dbo].[child  label]", report);

            var rows = new System.Collections.Generic.List<System.Tuple<string, string, string>>
            {
                System.Tuple.Create("dbo", "child\nlabel", "missing\rlabel"),
            };
            string invalidReport = InvalidObjectsService.FormatReport("server*/marker", "db/*marker", rows);
            Assert.Contains("Servidor: server* /marker   Banco: db/ *marker", invalidReport);
            Assert.Contains("-- dbo.child label → referência quebrada 'missing label'", invalidReport);
        }
        [Fact]
        public void Format_WithReferences_ContainsHeaderAndEntries()
        {
            var refs = new List<ReferenceListFormatter.ReferencedObject>
            {
                new ReferenceListFormatter.ReferencedObject("dbo",      "usp_GetCliente"),
                new ReferenceListFormatter.ReferencedObject("Relatorio", "vw_Resumo"),
            };

            string result = ReferenceListFormatter.Format("Clientes", "SRV01", "MyDB", refs);

            Assert.Contains("Referências a 'Clientes'", result);
            Assert.Contains("[SRV01].[MyDB]", result);
            Assert.Contains("2 objeto(s):", result);
            Assert.Contains("[dbo].[usp_GetCliente]", result);
            Assert.Contains("[Relatorio].[vw_Resumo]", result);
        }

        [Fact]
        public void Format_NoReferences_ShowsZeroObjects()
        {
            var refs = new List<ReferenceListFormatter.ReferencedObject>();

            string result = ReferenceListFormatter.Format("Orphan", "SRV", "DB", refs);

            Assert.Contains("0 objeto(s):", result);
            Assert.Contains("'Orphan'", result);
        }
    }
}
