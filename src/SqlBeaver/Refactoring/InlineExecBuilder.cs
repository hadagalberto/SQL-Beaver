using System;
using System.Collections.Generic;
using System.Text;
using SqlBeaver.Scripting;

namespace SqlBeaver.Refactoring
{
    /// <summary>
    /// Builds the replacement text that inlines an EXEC call: a comment header, one
    /// DECLARE per procedure parameter (value taken from the call argument mapped by name
    /// then position, falling back to the parameter default), and the procedure body.
    /// Pure, no VS dependencies.
    /// </summary>
    public static class InlineExecBuilder
    {
        public static string Build(ExecCall call, ProcBody proc)
        {
            if (call == null) throw new ArgumentNullException(nameof(call));
            if (proc == null) throw new ArgumentNullException(nameof(proc));

            string nl = "\r\n";
            var sb = new StringBuilder();

            string qualified = string.IsNullOrEmpty(call.Schema) ? call.Proc : call.Schema + "." + call.Proc;
            sb.Append("-- inline de ").Append(SqlComment.EscapeLineText(qualified)).Append(nl);

            if (proc.ContainsReturnWithValue)
                sb.Append("-- aviso: a proc tinha RETURN com valor; revise o fluxo").Append(nl);

            // Split call args into named and positional.
            var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var positional = new List<string>();
            foreach (ExecArg a in call.Args)
            {
                if (a.Name != null) named[a.Name] = a.ValueText;
                else positional.Add(a.ValueText);
            }

            for (int i = 0; i < proc.Parameters.Count; i++)
            {
                ProcParameter p = proc.Parameters[i];
                string type = string.IsNullOrEmpty(p.Type) ? "sql_variant" : p.Type;
                string value = i < positional.Count ? positional[i] : null;
                if (p.Name != null && named.TryGetValue(p.Name, out string namedValue))
                    value = namedValue;
                if (string.IsNullOrEmpty(value) || string.Equals(value, "DEFAULT", StringComparison.OrdinalIgnoreCase))
                    value = string.IsNullOrEmpty(p.DefaultOrNull) ? "NULL /* sem argumento */" : p.DefaultOrNull;

                sb.Append("DECLARE ").Append(p.Name).Append(' ').Append(type)
                  .Append(" = ").Append(value).Append(';').Append(nl);
            }

            if (!string.IsNullOrEmpty(proc.BodyText))
                sb.Append(proc.BodyText);

            return sb.ToString();
        }
    }
}
