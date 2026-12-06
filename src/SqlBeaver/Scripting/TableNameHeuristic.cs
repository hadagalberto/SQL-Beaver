using System.IO;
using System.Linq;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace SqlBeaver.Scripting
{
    /// <summary>Tenta extrair a primeira referência de tabela após FROM.</summary>
    public static class TableNameHeuristic
    {
        public static string TryExtract(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
                return null;

            var parser = new TSql170Parser(initialQuotedIdentifiers: true);
            using (var reader = new StringReader(query))
            {
                var script = parser.Parse(reader, out var errors);
                if (errors.Count != 0)
                    return null;

                var visitor = new FirstFromTableVisitor();
                script.Accept(visitor);
                SchemaObjectName target = visitor.Target;
                if (target == null || target.Identifiers.Any(part => part.FragmentLength == 0))
                    return null;
                return string.Join(".", target.Identifiers.Select(part => query.Substring(part.StartOffset, part.FragmentLength)));
            }
        }

        internal static SchemaObjectName ParseLocalTarget(string tableRef)
        {
            if (string.IsNullOrWhiteSpace(tableRef))
                return null;

            using (var reader = new StringReader(tableRef))
            {
                var parser = new TSql170Parser(initialQuotedIdentifiers: true);
                SchemaObjectName name = parser.ParseSchemaObjectName(reader, out var errors);
                return errors.Count == 0 && name?.Identifiers.Count <= 2 ? name : null;
            }
        }

        private sealed class FirstFromTableVisitor : TSqlFragmentVisitor
        {
            internal SchemaObjectName Target { get; private set; }

            public override void ExplicitVisit(FromClause node)
            {
                TableReference reference = node.TableReferences.FirstOrDefault();
                while (reference is JoinTableReference join)
                    reference = join.FirstTableReference;

                if (reference is NamedTableReference named &&
                    (Target == null || named.SchemaObject.StartOffset < Target.StartOffset))
                    Target = named.SchemaObject;

                base.ExplicitVisit(node);
            }
        }
    }
}
