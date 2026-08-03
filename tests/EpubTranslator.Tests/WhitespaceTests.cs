using EpubTranslator.Core.Text;
using Xunit;

namespace EpubTranslator.Tests
{
    public class WhitespaceTests
    {
        [Fact]
        public void Split_SeparatesLeadingAndTrailing()
        {
            var result = Whitespace.Split("  Hello world  ");
            Assert.Equal("  ", result.Leading);
            Assert.Equal("Hello world", result.Core);
            Assert.Equal("  ", result.Trailing);
        }

        [Fact]
        public void Split_AllWhitespace_GoesToLeading()
        {
            var result = Whitespace.Split("\n\t ");
            Assert.Equal("\n\t ", result.Leading);
            Assert.Equal("", result.Core);
            Assert.Equal("", result.Trailing);
        }

        [Fact]
        public void Split_NoSurroundingWhitespace()
        {
            var result = Whitespace.Split("abc");
            Assert.Equal("", result.Leading);
            Assert.Equal("abc", result.Core);
            Assert.Equal("", result.Trailing);
        }

        [Theory]
        [InlineData("hello", true)]
        [InlineData("123", false)]
        [InlineData("  !?.  ", false)]
        [InlineData("a1", true)]
        [InlineData("", false)]
        public void HasLetter_DetectsLetters(string input, bool expected)
        {
            Assert.Equal(expected, Whitespace.HasLetter(input));
        }
    }
}
