using System;

namespace SqlBeaver.Editing
{
    internal static class EditorSnapshot
    {
        internal static bool CanApply(object originalDocument, string originalText, object currentDocument, string currentText)
            => originalDocument != null && ReferenceEquals(originalDocument, currentDocument) &&
                string.Equals(originalText, currentText, StringComparison.Ordinal);
    }
}
