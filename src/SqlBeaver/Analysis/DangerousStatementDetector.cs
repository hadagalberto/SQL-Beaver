using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace SqlBeaver.Analysis
{
    public sealed class DangerousStatement
    {
        public string Keyword { get; }
        /// <summary>Linha 1-based do DELETE/UPDATE.</summary>
        public int Line { get; }

        public DangerousStatement(string keyword, int line)
        {
            Keyword = keyword;
            Line = line;
        }
    }

    /// <summary>Encontra DELETE/UPDATE de nível superior sem WHERE no mesmo statement.
    /// Mesma máquina de estados de comentários/strings dos outros analisadores. Puro.</summary>
    public static class DangerousStatementDetector
    {
        public static IReadOnlyList<DangerousStatement> Find(string sql)
        {
            if (string.IsNullOrEmpty(sql))
                return Array.Empty<DangerousStatement>();

            using (var reader = new StringReader(sql))
            {
                var parser = new TSql170Parser(initialQuotedIdentifiers: true);
                TSqlFragment script = parser.Parse(reader, out var errors);
                if (errors.Count == 0)
                {
                    var visitor = new UnfilteredDmlVisitor();
                    script.Accept(visitor);
                    return visitor.Statements.OrderBy(statement => statement.Line).ToList();
                }
            }

            // Preserve best-effort warnings for input outside ScriptDom's grammar (e.g. SQLCMD).
            return FindLexically(sql);
        }

        private sealed class UnfilteredDmlVisitor : TSqlFragmentVisitor
        {
            internal List<DangerousStatement> Statements { get; } = new List<DangerousStatement>();

            public override void ExplicitVisit(DeleteSpecification node)
            {
                if (node.WhereClause == null)
                    Statements.Add(new DangerousStatement("DELETE", node.StartLine));
                base.ExplicitVisit(node);
            }

            public override void ExplicitVisit(UpdateSpecification node)
            {
                if (node.WhereClause == null)
                    Statements.Add(new DangerousStatement("UPDATE", node.StartLine));
                base.ExplicitVisit(node);
            }
        }

        private static IReadOnlyList<DangerousStatement> FindLexically(string sql)
        {
            var result = new List<DangerousStatement>();

            int line = 1;
            int parenDepth = 0;
            bool inLineComment = false, inString = false, inQuotedIdent = false, inBracket = false;
            int blockCommentDepth = 0;

            string pendingKeyword = null;
            int pendingLine = 0;
            bool hasTopLevelWhere = false;

            void EndStatement()
            {
                if (pendingKeyword != null && !hasTopLevelWhere)
                    result.Add(new DangerousStatement(pendingKeyword, pendingLine));
                pendingKeyword = null;
                hasTopLevelWhere = false;
            }

            string lastWord = null; // última palavra de nível 0 vista antes da atual

            int i = 0;
            while (i < sql.Length)
            {
                char c = sql[i];
                if (c == '\n') line++;

                if (inLineComment) { if (c == '\n') inLineComment = false; i++; continue; }
                if (blockCommentDepth > 0)
                {
                    if (c == '*' && i + 1 < sql.Length && sql[i + 1] == '/') { blockCommentDepth--; i += 2; continue; }
                    if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*') { blockCommentDepth++; i += 2; continue; }
                    i++; continue;
                }
                if (inString) { if (c == '\'') inString = false; i++; continue; }
                if (inQuotedIdent) { if (c == '"') inQuotedIdent = false; i++; continue; }
                if (inBracket)
                {
                    if (c == ']' && i + 1 < sql.Length && sql[i + 1] == ']') { i += 2; continue; }
                    if (c == ']') inBracket = false;
                    i++;
                    continue;
                }

                if (c == '-' && i + 1 < sql.Length && sql[i + 1] == '-') { inLineComment = true; i += 2; continue; }
                if (c == '/' && i + 1 < sql.Length && sql[i + 1] == '*') { blockCommentDepth = 1; i += 2; continue; }
                if (c == '\'') { inString = true; i++; continue; }
                if (c == '"') { inQuotedIdent = true; i++; continue; }
                if (c == '[') { inBracket = true; i++; continue; }
                if (c == '(') { parenDepth++; i++; continue; }
                if (c == ')') { if (parenDepth > 0) parenDepth--; i++; continue; }

                if (c == ';' && parenDepth == 0)
                {
                    EndStatement();
                    lastWord = null;
                    i++;
                    continue;
                }

                if (char.IsLetter(c) || c == '_' || c == '@' || c == '#')
                {
                    int start = i++;
                    while (i < sql.Length && (char.IsLetterOrDigit(sql[i]) ||
                           sql[i] == '_' || sql[i] == '@' || sql[i] == '#' || sql[i] == '$'))
                        i++;
                    string word = sql.Substring(start, i - start);

                    if (parenDepth == 0)
                    {
                        if (string.Equals(word, "GO", StringComparison.OrdinalIgnoreCase))
                        {
                            EndStatement();
                            lastWord = null;
                        }
                        else if (string.Equals(word, "DELETE", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(word, "UPDATE", StringComparison.OrdinalIgnoreCase))
                        {
                            // Ignorar DELETE/UPDATE dentro de definição de trigger (após AFTER/FOR/OF/INSTEAD)
                            bool inTriggerContext = string.Equals(lastWord, "AFTER", StringComparison.OrdinalIgnoreCase) ||
                                                   string.Equals(lastWord, "FOR", StringComparison.OrdinalIgnoreCase) ||
                                                   string.Equals(lastWord, "OF", StringComparison.OrdinalIgnoreCase) ||
                                                   string.Equals(lastWord, "INSTEAD", StringComparison.OrdinalIgnoreCase);
                            if (!inTriggerContext)
                            {
                                EndStatement(); // statement anterior sem ';' explícito
                                pendingKeyword = word.ToUpperInvariant();
                                pendingLine = line;
                            }
                            lastWord = word.ToUpperInvariant();
                        }
                        else if (string.Equals(word, "STATISTICS", StringComparison.OrdinalIgnoreCase) &&
                                 string.Equals(pendingKeyword, "UPDATE", StringComparison.OrdinalIgnoreCase))
                        {
                            // UPDATE STATISTICS não é DML — cancelar o pendente
                            pendingKeyword = null;
                            hasTopLevelWhere = false;
                            lastWord = word.ToUpperInvariant();
                        }
                        else if (string.Equals(word, "WHERE", StringComparison.OrdinalIgnoreCase))
                        {
                            hasTopLevelWhere = true;
                            lastWord = word.ToUpperInvariant();
                        }
                        else if (string.Equals(word, "SELECT", StringComparison.OrdinalIgnoreCase) ||
                                 string.Equals(word, "INSERT", StringComparison.OrdinalIgnoreCase))
                        {
                            // novo statement implícito encerra o pendente
                            EndStatement();
                            lastWord = word.ToUpperInvariant();
                        }
                        else
                        {
                            lastWord = word.ToUpperInvariant();
                        }
                    }
                    continue;
                }

                i++;
            }

            EndStatement();
            return result;
        }
    }
}
