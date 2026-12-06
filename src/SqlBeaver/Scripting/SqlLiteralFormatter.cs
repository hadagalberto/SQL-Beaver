using System;

namespace SqlBeaver.Scripting
{
    /// <summary>
    /// Converte o texto de exibição de uma célula da grid em literal SQL,
    /// guiado pelo tipo CLR da coluna (matriz de tipos do AxialSqlTools, Apache-2.0).
    /// </summary>
    public static class SqlLiteralFormatter
    {
        public static string Format(string displayValue, Type clrType)
        {
            if (displayValue == null || displayValue == "NULL")
                return "NULL";

            if (clrType == typeof(bool))
            {
                if (displayValue == "1" || string.Equals(displayValue, "true", StringComparison.OrdinalIgnoreCase))
                    return "1";
                return "0";
            }

            if (SqlNumberNormalizer.IsNumericClrType(clrType))
            {
                string normalized = SqlNumberNormalizer.TryNormalize(displayValue);
                return normalized ?? QuoteString(displayValue);
            }

            if (clrType == typeof(Guid))
                return "'" + displayValue.Replace("'", "''") + "'";

            if (clrType == typeof(byte[]) &&
                IsBinaryLiteral(displayValue))
                return displayValue;

            return QuoteString(displayValue);
        }

        private static string QuoteString(string value)
            => "N'" + value.Replace("'", "''") + "'";

        private static bool IsBinaryLiteral(string value)
        {
            if (!value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return false;

            for (int i = 2; i < value.Length; i++)
                if (!Uri.IsHexDigit(value[i]))
                    return false;

            return true;
        }
    }
}
