using System;

namespace SqlBeaver.Environments
{
    /// <summary>Glob simples (* e ?) case-insensitive. Puro.</summary>
    public static class WildcardMatcher
    {
        /// <summary>
        /// Retorna true se <paramref name="value"/> casa com o glob <paramref name="pattern"/>.
        /// Suporta * (zero ou mais chars) e ? (exatamente um char), case-insensitive.
        /// Null em qualquer argumento retorna false; pattern "*" casa inclusive string vazia.
        /// </summary>
        public static bool IsMatch(string value, string pattern)
        {
            if (value == null || pattern == null)
                return false;

            int input = 0, glob = 0;
            int lastStar = -1, retryInput = 0;
            while (input < value.Length)
            {
                if (glob < pattern.Length && pattern[glob] == '*')
                {
                    lastStar = glob++;
                    retryInput = input;
                }
                else if (glob < pattern.Length && (pattern[glob] == '?' ||
                    char.ToUpperInvariant(pattern[glob]) == char.ToUpperInvariant(value[input])))
                {
                    glob++;
                    input++;
                }
                else if (lastStar >= 0)
                {
                    // Let the most recent star consume one more character and retry the suffix.
                    glob = lastStar + 1;
                    input = ++retryInput;
                }
                else
                {
                    return false;
                }
            }

            while (glob < pattern.Length && pattern[glob] == '*')
                glob++;
            return glob == pattern.Length;
        }
    }
}
