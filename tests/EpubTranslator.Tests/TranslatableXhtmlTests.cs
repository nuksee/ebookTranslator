using System.Collections.Generic;
using AngleSharp.Html.Parser;
using EpubTranslator.Core.Epub;
using Xunit;

namespace EpubTranslator.Tests
{
    public class TranslatableXhtmlTests
    {
        private static readonly HtmlParser Parser = new HtmlParser();

        [Fact]
        public void Parse_ExtractsOnlyLetterBearingBodyText()
        {
            const string html =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<!DOCTYPE html>" +
                "<html xmlns=\"http://www.w3.org/1999/xhtml\">" +
                "<head><title>T</title><style>.x{color:red}</style></head>" +
                "<body><p>Hello <em>world</em>!</p><script>var x=1;</script><p>123</p></body></html>";

            var doc = TranslatableXhtml.Parse(html, Parser);

            // "!" and "123" have no letters; script/style are skipped; head title
            // is outside body and not collected.
            Assert.Equal(new[] { "Hello", "world" }, doc.Segments);
        }

        [Fact]
        public void ApplyTranslations_PreservesMarkupAndSpacing()
        {
            const string html =
                "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body>" +
                "<p>The quick <em>brown</em> fox.</p></body></html>";

            var doc = TranslatableXhtml.Parse(html, Parser);
            var segments = doc.Segments;

            var translations = new List<string>();
            foreach (var s in segments)
            {
                translations.Add("X" + s);
            }

            doc.ApplyTranslations(translations);
            var output = doc.Serialize();

            // Inline <em> element and the surrounding spaces are intact.
            Assert.Contains("<em>Xbrown</em>", output);
            Assert.Contains("XThe quick <em>Xbrown</em> Xfox.", output);
        }

        [Fact]
        public void Serialize_PreservesXmlDeclaration()
        {
            const string html =
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><p>Hi there</p></body></html>";

            var doc = TranslatableXhtml.Parse(html, Parser);
            doc.ApplyTranslations(new List<string> { "Bonjour" });
            var output = doc.Serialize();

            Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", output);
            Assert.Contains("Bonjour", output);
        }

        [Fact]
        public void Parse_ImagesAndAttributesSurvive()
        {
            const string html =
                "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body>" +
                "<p>See <img src=\"img/a.png\" alt=\"cat\"/> here.</p></body></html>";

            var doc = TranslatableXhtml.Parse(html, Parser);
            var translations = new List<string>();
            foreach (var s in doc.Segments)
            {
                translations.Add(s.ToUpperInvariant());
            }

            doc.ApplyTranslations(translations);
            var output = doc.Serialize();

            Assert.Contains("src=\"img/a.png\"", output);
            Assert.Contains("alt=\"cat\"", output);
        }
    }
}
