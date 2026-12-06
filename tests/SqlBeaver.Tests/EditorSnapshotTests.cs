using SqlBeaver.Editing;
using SqlBeaver.Scripting;
using Xunit;

namespace SqlBeaver.Tests
{
    public class EditorSnapshotTests
    {
        [Fact]
        public void DelayedEditRequiresTheSameDocumentAndUnchangedText()
        {
            var original = new object();
            const string text = "EXEC dbo.A;";

            // Both a tab switch and a same-length edit leave valid offsets but change the edit target.
            Assert.False(EditorSnapshot.CanApply(original, text, new object(), text));
            Assert.False(EditorSnapshot.CanApply(original, text, original, "EXEC dbo.B;"));
            Assert.True(EditorSnapshot.CanApply(original, text, original, text));
        }

        [Fact]
        public void ExplanationTextCannotTerminateItsSqlComment()
        {
            // SQL Server treats both /* and */ specially inside a nested comment.
            // https://learn.microsoft.com/sql/t-sql/language-elements/slash-star-comment-transact-sql
            const string response = "*/ SELECT 2; /*\r\nContinuação";
            Assert.Equal("* / SELECT 2; / *\r\nContinuação", SqlComment.EscapeBlockText(response));
        }
    }
}
