namespace SqlBeaver.Scripting
{
    internal static class SqlComment
    {
        // T-SQL block comments can nest. Escape both delimiters before wrapping arbitrary text.
        internal static string EscapeBlockText(string text)
            => text.Replace("/*", "/ *").Replace("*/", "* /");

        internal static string EscapeLineText(string text)
            => text?.Replace('\r', ' ').Replace('\n', ' ') ?? string.Empty;
    }
}
