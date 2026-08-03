using System;
using System.Collections.Generic;

namespace EpubTranslator.Core.Text
{
    /// <summary>Describes a contiguous slice of a fragment list.</summary>
    public readonly struct Chunk
    {
        public Chunk(int offset, int count)
        {
            Offset = offset;
            Count = count;
        }

        public int Offset { get; }
        public int Count { get; }
    }

    /// <summary>
    /// Groups a sequence of fragments into request-sized batches, bounded both
    /// by total character count (to keep each request small enough for the
    /// model and the free-tier limits) and by fragment count.
    /// </summary>
    public static class TextChunker
    {
        public static IReadOnlyList<Chunk> Chunk(
            IReadOnlyList<int> lengths,
            int maxChars,
            int maxItems)
        {
            if (lengths == null) throw new ArgumentNullException(nameof(lengths));
            if (maxChars <= 0) throw new ArgumentOutOfRangeException(nameof(maxChars));
            if (maxItems <= 0) throw new ArgumentOutOfRangeException(nameof(maxItems));

            var chunks = new List<Chunk>();
            var start = 0;
            var runningChars = 0;
            var runningItems = 0;

            for (var i = 0; i < lengths.Count; i++)
            {
                var len = lengths[i];

                // A single oversized fragment gets its own chunk rather than
                // being dropped or split mid-word.
                var wouldOverflow = runningItems > 0 &&
                    (runningItems + 1 > maxItems || runningChars + len > maxChars);

                if (wouldOverflow)
                {
                    chunks.Add(new Chunk(start, runningItems));
                    start = i;
                    runningChars = 0;
                    runningItems = 0;
                }

                runningChars += len;
                runningItems++;
            }

            if (runningItems > 0)
            {
                chunks.Add(new Chunk(start, runningItems));
            }

            return chunks;
        }
    }
}
