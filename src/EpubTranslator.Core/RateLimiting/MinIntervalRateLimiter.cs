using System;
using System.Threading;
using System.Threading.Tasks;

namespace EpubTranslator.Core.RateLimiting
{
    /// <summary>
    /// Enforces a minimum spacing between request starts, derived from a
    /// requests-per-minute budget. This is deliberately simple: for the Gemini
    /// free tier (a handful of requests/minute) a strict minimum interval is
    /// more predictable than a token bucket and never bursts over the limit.
    /// </summary>
    public sealed class MinIntervalRateLimiter : IRateLimiter
    {
        private readonly TimeSpan _minInterval;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private DateTimeOffset _nextAllowed = DateTimeOffset.MinValue;

        /// <param name="requestsPerMinute">
        /// Sustained request budget. Values &lt;= 0 disable throttling.
        /// </param>
        public MinIntervalRateLimiter(double requestsPerMinute)
        {
            _minInterval = requestsPerMinute <= 0
                ? TimeSpan.Zero
                : TimeSpan.FromSeconds(60.0 / requestsPerMinute);
        }

        public async Task AcquireAsync(CancellationToken cancellationToken)
        {
            if (_minInterval == TimeSpan.Zero)
            {
                return;
            }

            // Serialize so concurrent callers each reserve a distinct slot.
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var now = DateTimeOffset.UtcNow;
                var wait = _nextAllowed - now;
                if (wait > TimeSpan.Zero)
                {
                    await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
                    now = DateTimeOffset.UtcNow;
                }

                // Reserve the next slot relative to this request's start.
                _nextAllowed = now + _minInterval;
            }
            finally
            {
                _gate.Release();
            }
        }
    }
}
