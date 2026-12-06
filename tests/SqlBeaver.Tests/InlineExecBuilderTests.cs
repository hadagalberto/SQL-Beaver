using System.Collections.Generic;
using SqlBeaver.Refactoring;
using Xunit;

namespace SqlBeaver.Tests
{
    public class InlineExecBuilderTests
    {
        private static ProcBody Proc(string body, bool ret, params ProcParameter[] ps)
            => new ProcBody(new List<ProcParameter>(ps), body, ret);

        [Fact]
        public void NamedArgs_MappedByName()
        {
            var call = new ExecCall(null, "P", new[]
            {
                new ExecArg("@id", "5"),
                new ExecArg("@nome", "'abc'"),
            }, 0, 0);
            var proc = Proc("SELECT @id, @nome;", false,
                new ProcParameter("@id", "int", null, false),
                new ProcParameter("@nome", "varchar(50)", null, false));

            string result = InlineExecBuilder.Build(call, proc);
            Assert.Contains("-- inline de P", result);
            Assert.Contains("DECLARE @id int = 5;", result);
            Assert.Contains("DECLARE @nome varchar(50) = 'abc';", result);
            Assert.Contains("SELECT @id, @nome;", result);
        }

        [Fact]
        public void PositionalArgs_MappedByOrder()
        {
            var call = new ExecCall("dbo", "P", new[]
            {
                new ExecArg(null, "1"),
                new ExecArg(null, "2"),
            }, 0, 0);
            var proc = Proc("SELECT 1;", false,
                new ProcParameter("@a", "int", null, false),
                new ProcParameter("@b", "int", null, false));

            string result = InlineExecBuilder.Build(call, proc);
            Assert.Contains("-- inline de dbo.P", result);
            Assert.Contains("DECLARE @a int = 1;", result);
            Assert.Contains("DECLARE @b int = 2;", result);
        }

        [Fact]
        public void DefaultFallback_WhenNoArg()
        {
            var call = new ExecCall(null, "P", new ExecArg[0], 0, 0);
            var proc = Proc("SELECT 1;", false,
                new ProcParameter("@x", "int", "42", false));

            string result = InlineExecBuilder.Build(call, proc);
            Assert.Contains("DECLARE @x int = 42;", result);
        }

        // EXEC supports positional parameters before named arguments and DEFAULT uses the
        // declaration's default value. https://learn.microsoft.com/sql/t-sql/language-elements/execute-transact-sql
        [Fact]
        public void PositionalAndNamedArgumentsAndExplicitDefaultPreserveTheirValues()
        {
            var call = ExecCallParser.Parse("EXEC dbo.P 7, @c = 9, @b = DEFAULT;", 0);
            var proc = Proc("SELECT @a, @b, @c;", false,
                new ProcParameter("@a", "int", null, false),
                new ProcParameter("@b", "int", "42", false),
                new ProcParameter("@c", "int", null, false));

            string result = InlineExecBuilder.Build(call, proc);
            Assert.Contains("DECLARE @a int = 7;", result);
            Assert.Contains("DECLARE @b int = 42;", result);
            Assert.Contains("DECLARE @c int = 9;", result);
        }

        [Fact]
        public void DelimitedProcedureNameCannotStartANewLineInTheHeader()
        {
            // Delimited SQL identifiers may contain a newline. The generated header is one comment line.
            var call = new ExecCall("dbo", "name\r\nmarker", new ExecArg[0], 0, 0);
            Assert.Equal("-- inline de dbo.name  marker\r\nSELECT 1;",
                InlineExecBuilder.Build(call, Proc("SELECT 1;", false)));
        }

        [Fact]
        public void ReturnWarning_Prepended()
        {
            var call = new ExecCall(null, "P", new ExecArg[0], 0, 0);
            var proc = Proc("RETURN 1;", true);
            string result = InlineExecBuilder.Build(call, proc);
            Assert.Contains("-- aviso: a proc tinha RETURN", result);
        }

        [Fact]
        public void NoParams_OnlyHeaderAndBody()
        {
            var call = new ExecCall(null, "P", new ExecArg[0], 0, 0);
            var proc = Proc("SELECT 1;", false);
            string result = InlineExecBuilder.Build(call, proc);
            Assert.Contains("-- inline de P", result);
            Assert.Contains("SELECT 1;", result);
            Assert.DoesNotContain("DECLARE", result);
        }
    }
}
