using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EpubTranslator.Core.Translation;

namespace EpubTranslator.Tests.Support
{
    /// <summary>
    /// Deterministic in-memory translator for tests: prefixes each fragment so
    /// assertions can confirm text was replaced, while counting calls to prove
    /// caching skips the backend on re-runs.
    /// </summary>
    internal sealed class FakeTranslator : ITranslator
    {
        private readonly string _prefix;

        public FakeTranslator(string prefix = "»")
        {
            _prefix = prefix;
        }

        public string Name => "fake";

        public int CallCount { get; private set; }

        public int FragmentCount { get; private set; }

        public Task<IReadOnlyList<string>> TranslateBatchAsync(
            IReadOnlyList<string> texts,
            string targetLanguage,
            string? sourceLanguage,
            CancellationToken cancellationToken)
        {
            CallCount++;
            FragmentCount += texts.Count;

            var result = new List<string>(texts.Count);
            foreach (var t in texts)
            {
                result.Add(_prefix + t);
            }

            return Task.FromResult<IReadOnlyList<string>>(result);
        }
    }
}
