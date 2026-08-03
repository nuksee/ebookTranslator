using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using AngleSharp.Xhtml;
using EpubTranslator.Core.Text;

namespace EpubTranslator.Core.Epub
{
    /// <summary>
    /// Wraps a parsed XHTML content document and exposes only its translatable
    /// text: the meaningful core of each visible text node, in reading order.
    /// Markup, attributes, images, and CSS are never touched — after
    /// <see cref="ApplyTranslations"/> the document is re-serialized with the
    /// same structure and only the text swapped.
    /// </summary>
    public sealed class TranslatableXhtml
    {
        // Elements whose text content is not human-readable prose.
        private static readonly HashSet<string> SkipElements = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SCRIPT", "STYLE", "TEMPLATE"
        };

        private static readonly Regex XmlDeclaration = new Regex(
            @"^\s*<\?xml[^>]*\?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private readonly IDocument _document;
        private readonly List<Node> _nodes;
        private readonly string? _xmlDeclaration;

        private TranslatableXhtml(IDocument document, List<Node> nodes, string? xmlDeclaration)
        {
            _document = document;
            _nodes = nodes;
            _xmlDeclaration = xmlDeclaration;
        }

        /// <summary>The translatable fragments, in document order.</summary>
        public IReadOnlyList<string> Segments
        {
            get
            {
                var list = new List<string>(_nodes.Count);
                foreach (var node in _nodes)
                {
                    list.Add(node.Core);
                }

                return list;
            }
        }

        public static TranslatableXhtml Parse(string html, IHtmlParser parser)
        {
            if (html == null) throw new ArgumentNullException(nameof(html));
            if (parser == null) throw new ArgumentNullException(nameof(parser));

            // The HTML parser would mangle a leading XML declaration into a
            // comment, so lift it out and restore it on serialization.
            string? declaration = null;
            var match = XmlDeclaration.Match(html);
            if (match.Success)
            {
                declaration = match.Value.Trim();
                html = html.Substring(match.Index + match.Length);
            }

            var document = parser.ParseDocument(html);
            var root = (INode?)document.Body ?? document;

            var nodes = new List<Node>();
            Collect(root, nodes);
            return new TranslatableXhtml(document, nodes, declaration);
        }

        private static void Collect(INode node, List<Node> sink)
        {
            foreach (var child in node.ChildNodes)
            {
                if (child.NodeType == NodeType.Element)
                {
                    if (SkipElements.Contains(child.NodeName))
                    {
                        continue;
                    }

                    Collect(child, sink);
                }
                else if (child.NodeType == NodeType.Text)
                {
                    var raw = child.TextContent;
                    var split = Whitespace.Split(raw);
                    if (Whitespace.HasLetter(split.Core))
                    {
                        sink.Add(new Node(child, split.Leading, split.Core, split.Trailing));
                    }
                }
            }
        }

        /// <summary>
        /// Replaces each fragment's core with its translation, re-attaching the
        /// original surrounding whitespace. The list must match
        /// <see cref="Segments"/> in length and order.
        /// </summary>
        public void ApplyTranslations(IReadOnlyList<string> translations)
        {
            if (translations == null) throw new ArgumentNullException(nameof(translations));
            if (translations.Count != _nodes.Count)
            {
                throw new ArgumentException(
                    $"Expected {_nodes.Count} translations but got {translations.Count}.",
                    nameof(translations));
            }

            for (var i = 0; i < _nodes.Count; i++)
            {
                var node = _nodes[i];
                node.Text.TextContent = node.Leading + translations[i] + node.Trailing;
            }
        }

        /// <summary>Serializes back to XHTML, preserving the original XML declaration.</summary>
        public string Serialize()
        {
            var markup = _document.ToHtml(new XhtmlMarkupFormatter());
            if (_xmlDeclaration != null)
            {
                return _xmlDeclaration + "\n" + markup;
            }

            return markup;
        }

        private sealed class Node
        {
            public Node(INode text, string leading, string core, string trailing)
            {
                Text = text;
                Leading = leading;
                Core = core;
                Trailing = trailing;
            }

            public INode Text { get; }
            public string Leading { get; }
            public string Core { get; }
            public string Trailing { get; }
        }
    }
}
