using System;
using EpubTranslator.Core;

namespace EpubTranslator.Cli
{
    /// <summary>
    /// Writes one concise line per document as translation proceeds. Kept
    /// synchronous (unlike <see cref="System.Progress{T}"/>) so lines never
    /// interleave.
    /// </summary>
    internal sealed class ConsoleProgress : IProgress<TranslationProgress>
    {
        public void Report(TranslationProgress value)
        {
            var cached = value.FromCache > 0 ? $", {value.FromCache} cached" : string.Empty;
            Console.WriteLine(
                $"[{value.CurrentDocument}/{value.TotalDocuments}] {value.DocumentName}: " +
                $"{value.DocumentSegments} fragments ({value.NewlyTranslated} translated{cached})");
        }
    }
}
