using System.IO;
using System.IO.Compression;
using System.Text;

namespace EpubTranslator.Tests.Support
{
    /// <summary>Builds a minimal but valid ePub on disk for integration tests.</summary>
    internal static class EpubTestFactory
    {
        public static readonly byte[] PngBytes =
        {
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03, 0x04
        };

        public const string CssContent = "body { margin: 1em; }\n.note { color: red; }\n";

        private const string ContainerXml =
            "<?xml version=\"1.0\"?>\n" +
            "<container version=\"1.0\" xmlns=\"urn:oasis:names:tc:opendocument:xmlns:container\">\n" +
            "  <rootfiles>\n" +
            "    <rootfile full-path=\"OEBPS/content.opf\" media-type=\"application/oebps-package+xml\"/>\n" +
            "  </rootfiles>\n" +
            "</container>\n";

        private const string ContentOpf =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<package xmlns=\"http://www.idpf.org/2007/opf\" version=\"3.0\" unique-identifier=\"pub-id\">\n" +
            "  <metadata xmlns:dc=\"http://purl.org/dc/elements/1.1/\">\n" +
            "    <dc:identifier id=\"pub-id\">urn:uuid:test-0001</dc:identifier>\n" +
            "    <dc:title>Sample Book</dc:title>\n" +
            "    <dc:language>en</dc:language>\n" +
            "  </metadata>\n" +
            "  <manifest>\n" +
            "    <item id=\"nav\" href=\"nav.xhtml\" media-type=\"application/xhtml+xml\" properties=\"nav\"/>\n" +
            "    <item id=\"c1\" href=\"chapter1.xhtml\" media-type=\"application/xhtml+xml\"/>\n" +
            "    <item id=\"css\" href=\"style.css\" media-type=\"text/css\"/>\n" +
            "    <item id=\"img\" href=\"img/pic.png\" media-type=\"image/png\"/>\n" +
            "  </manifest>\n" +
            "  <spine>\n" +
            "    <itemref idref=\"c1\"/>\n" +
            "  </spine>\n" +
            "</package>\n";

        private const string Chapter1 =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<!DOCTYPE html>\n" +
            "<html xmlns=\"http://www.w3.org/1999/xhtml\">\n" +
            "<head><title>Chapter 1</title><link rel=\"stylesheet\" href=\"style.css\"/></head>\n" +
            "<body>\n" +
            "  <h1>Chapter One</h1>\n" +
            "  <p>The quick <em>brown</em> fox.</p>\n" +
            "  <img src=\"img/pic.png\" alt=\"pic\"/>\n" +
            "</body>\n" +
            "</html>\n";

        private const string Nav =
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<!DOCTYPE html>\n" +
            "<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\">\n" +
            "<head><title>Contents</title></head>\n" +
            "<body>\n" +
            "  <nav epub:type=\"toc\"><ol><li><a href=\"chapter1.xhtml\">Chapter One</a></li></ol></nav>\n" +
            "</body>\n" +
            "</html>\n";

        public static void CreateSample(string path)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (File.Exists(path))
            {
                File.Delete(path);
            }

            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                var mimetype = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
                using (var writer = new StreamWriter(mimetype.Open(), new UTF8Encoding(false)))
                {
                    writer.Write("application/epub+zip");
                }

                WriteText(archive, "META-INF/container.xml", ContainerXml);
                WriteText(archive, "OEBPS/content.opf", ContentOpf);
                WriteText(archive, "OEBPS/chapter1.xhtml", Chapter1);
                WriteText(archive, "OEBPS/nav.xhtml", Nav);
                WriteText(archive, "OEBPS/style.css", CssContent);
                WriteBytes(archive, "OEBPS/img/pic.png", PngBytes);
            }
        }

        private static void WriteText(ZipArchive archive, string name, string content)
        {
            var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
            {
                writer.Write(content);
            }
        }

        private static void WriteBytes(ZipArchive archive, string name, byte[] content)
        {
            var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            using (var s = entry.Open())
            {
                s.Write(content, 0, content.Length);
            }
        }
    }
}
