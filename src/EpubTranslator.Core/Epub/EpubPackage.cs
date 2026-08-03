using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace EpubTranslator.Core.Epub
{
    /// <summary>
    /// An ePub opened onto a working directory. It knows how to find the OPF
    /// package document, enumerate the XHTML content documents in reading
    /// order, and repackage everything back into a valid ePub — preserving all
    /// non-text assets (images, CSS, fonts, navigation) exactly as they were.
    /// </summary>
    public sealed class EpubPackage : IDisposable
    {
        private const string ContainerPath = "META-INF/container.xml";
        private const string XhtmlMediaType = "application/xhtml+xml";
        private const string NcxMediaType = "application/x-dtbncx+xml";

        private static readonly XNamespace Container = "urn:oasis:names:tc:opendocument:xmlns:container";
        private static readonly XNamespace Opf = "http://www.idpf.org/2007/opf";

        private readonly bool _ownsWorkDir;

        private EpubPackage(
            string workDir,
            string opfPath,
            IReadOnlyList<string> xhtmlDocuments,
            string? ncxPath,
            bool ownsWorkDir)
        {
            WorkDirectory = workDir;
            OpfPath = opfPath;
            XhtmlDocuments = xhtmlDocuments;
            NcxPath = ncxPath;
            _ownsWorkDir = ownsWorkDir;
        }

        /// <summary>Directory the ePub was extracted into.</summary>
        public string WorkDirectory { get; }

        /// <summary>Absolute path to the OPF package document.</summary>
        public string OpfPath { get; }

        /// <summary>Absolute paths of XHTML content documents, in reading order.</summary>
        public IReadOnlyList<string> XhtmlDocuments { get; }

        /// <summary>Absolute path to the epub2 NCX table of contents, if any.</summary>
        public string? NcxPath { get; }

        /// <summary>
        /// Extracts <paramref name="epubPath"/> into <paramref name="workDir"/>
        /// (created fresh) and resolves its structure.
        /// </summary>
        public static EpubPackage Open(string epubPath, string workDir)
        {
            if (epubPath == null) throw new ArgumentNullException(nameof(epubPath));
            if (workDir == null) throw new ArgumentNullException(nameof(workDir));
            if (!File.Exists(epubPath))
            {
                throw new FileNotFoundException("Input ePub not found.", epubPath);
            }

            if (Directory.Exists(workDir))
            {
                Directory.Delete(workDir, recursive: true);
            }

            Directory.CreateDirectory(workDir);
            ExtractSafely(epubPath, workDir);

            var opfPath = ResolveOpfPath(workDir);
            var opfDir = Path.GetDirectoryName(opfPath) ?? workDir;
            var (xhtml, ncx) = ParseManifestAndSpine(opfPath, opfDir);

            return new EpubPackage(workDir, opfPath, xhtml, ncx, ownsWorkDir: true);
        }

        private static void ExtractSafely(string epubPath, string workDir)
        {
            var fullWork = Path.GetFullPath(workDir);
            using (var archive = ZipFile.OpenRead(epubPath))
            {
                foreach (var entry in archive.Entries)
                {
                    // Directory entries have empty names.
                    if (string.IsNullOrEmpty(entry.Name) && entry.FullName.EndsWith("/", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    var destination = Path.GetFullPath(Path.Combine(fullWork, entry.FullName));

                    // Guard against zip-slip (entries escaping the work dir).
                    if (!destination.StartsWith(fullWork + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                        && !string.Equals(destination, fullWork, StringComparison.Ordinal))
                    {
                        throw new InvalidDataException($"Malicious zip entry outside target: {entry.FullName}");
                    }

                    var dir = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    entry.ExtractToFile(destination, overwrite: true);
                }
            }
        }

        private static string ResolveOpfPath(string workDir)
        {
            var containerAbs = Path.Combine(workDir, "META-INF", "container.xml");
            if (!File.Exists(containerAbs))
            {
                throw new InvalidDataException($"Not a valid ePub: missing {ContainerPath}.");
            }

            var doc = LoadXml(containerAbs);
            var rootfile = doc.Descendants(Container + "rootfile").FirstOrDefault();
            var fullPath = rootfile?.Attribute("full-path")?.Value;
            if (string.IsNullOrWhiteSpace(fullPath))
            {
                throw new InvalidDataException("ePub container does not declare an OPF rootfile.");
            }

            var opfAbs = Path.Combine(workDir, NormalizeRelative(fullPath));
            if (!File.Exists(opfAbs))
            {
                throw new InvalidDataException($"OPF package document not found at {fullPath}.");
            }

            return opfAbs;
        }

        private static (IReadOnlyList<string> Xhtml, string? Ncx) ParseManifestAndSpine(string opfPath, string opfDir)
        {
            var doc = LoadXml(opfPath);

            // Map manifest id -> (absolute path, media-type).
            var manifest = new Dictionary<string, (string Path, string Media)>(StringComparer.Ordinal);
            foreach (var item in doc.Descendants(Opf + "item"))
            {
                var id = item.Attribute("id")?.Value;
                var href = item.Attribute("href")?.Value;
                var media = item.Attribute("media-type")?.Value ?? string.Empty;
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(href))
                {
                    continue;
                }

                // hrefs are relative to the OPF and may be URL-encoded.
                var decoded = Uri.UnescapeDataString(href);
                var abs = Path.GetFullPath(Path.Combine(opfDir, NormalizeRelative(decoded)));
                manifest[id] = (abs, media);
            }

            var ordered = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            // Spine order first — this is the reading order.
            foreach (var itemref in doc.Descendants(Opf + "itemref"))
            {
                var idref = itemref.Attribute("idref")?.Value;
                if (idref != null
                    && manifest.TryGetValue(idref, out var entry)
                    && entry.Media == XhtmlMediaType
                    && seen.Add(entry.Path))
                {
                    ordered.Add(entry.Path);
                }
            }

            // Then any remaining XHTML documents (e.g. the epub3 nav/TOC), so
            // the table of contents gets translated too.
            foreach (var entry in manifest.Values)
            {
                if (entry.Media == XhtmlMediaType && seen.Add(entry.Path))
                {
                    ordered.Add(entry.Path);
                }
            }

            var ncx = manifest.Values
                .Where(e => e.Media == NcxMediaType)
                .Select(e => e.Path)
                .FirstOrDefault();

            return (ordered, ncx);
        }

        /// <summary>
        /// Repackages the working directory into a spec-compliant ePub at
        /// <paramref name="outputPath"/>: the uncompressed "mimetype" entry
        /// first, then everything else.
        /// </summary>
        public void Save(string outputPath)
        {
            if (outputPath == null) throw new ArgumentNullException(nameof(outputPath));

            var outputDir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }

            var root = Path.GetFullPath(WorkDirectory);
            using (var stream = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                // The mimetype entry must come first and be stored uncompressed.
                var mimetypeEntry = archive.CreateEntry("mimetype", CompressionLevel.NoCompression);
                using (var writer = new StreamWriter(mimetypeEntry.Open(), new System.Text.UTF8Encoding(false)))
                {
                    writer.Write("application/epub+zip");
                }

                foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                    if (string.Equals(relative, "mimetype", StringComparison.Ordinal))
                    {
                        continue; // already added
                    }

                    archive.CreateEntryFromFile(file, relative, CompressionLevel.Optimal);
                }
            }
        }

        private static string NormalizeRelative(string relative)
        {
            return relative.Replace('/', Path.DirectorySeparatorChar);
        }

        private static XDocument LoadXml(string path)
        {
            // Ignore any DTD so undeclared entities cannot abort parsing, and
            // never resolve external resources.
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Ignore,
                XmlResolver = null,
                IgnoreComments = false
            };

            using (var reader = XmlReader.Create(path, settings))
            {
                return XDocument.Load(reader);
            }
        }

        public void Dispose()
        {
            if (_ownsWorkDir && Directory.Exists(WorkDirectory))
            {
                try
                {
                    Directory.Delete(WorkDirectory, recursive: true);
                }
                catch (IOException)
                {
                    // Best-effort cleanup.
                }
            }
        }
    }
}
