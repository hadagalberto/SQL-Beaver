using System;
using System.Collections.Generic;

namespace SqlBeaver.Scripting
{
    public sealed class GridColumn
    {
        public string Name { get; }
        /// <summary>Tipo CLR da coluna; null quando o schema não pôde ser lido.</summary>
        public Type ClrType { get; }

        public GridColumn(string name, Type clrType)
        {
            Name = name;
            ClrType = clrType;
        }
    }

    /// <summary>Snapshot puro da grid de resultados: células como strings de exibição ("NULL" = SQL NULL).</summary>
    public sealed class GridData
    {
        public IReadOnlyList<GridColumn> Columns { get; }
        public IReadOnlyList<string[]> Rows { get; }

        public GridData(IReadOnlyList<GridColumn> columns, IReadOnlyList<string[]> rows)
        {
            Columns = columns;
            Rows = rows;
        }

        internal IReadOnlyList<int> ResolvePrimaryKey(IReadOnlyList<string> keyColumns)
        {
            if (keyColumns == null || keyColumns.Count == 0)
                return Array.Empty<int>();

            var names = new HashSet<string>(keyColumns, StringComparer.OrdinalIgnoreCase);
            var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var indexes = new List<int>();
            for (int i = 0; i < Columns.Count; i++)
            {
                string name = Columns[i].Name;
                if (!names.Contains(name))
                    continue;
                if (!matched.Add(name))
                    return Array.Empty<int>(); // A duplicate key column in the projection is ambiguous.
                indexes.Add(i);
            }

            return indexes.Count == keyColumns.Count
                ? indexes
                : (IReadOnlyList<int>)Array.Empty<int>();
        }

    }
}
