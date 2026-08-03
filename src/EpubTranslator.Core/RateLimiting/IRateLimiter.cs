using System.Threading;
using System.Threading.Tasks;

namespace EpubTranslator.Core.RateLimiting
{
    /// <summary>
    /// Paces outbound requests. Callers await <see cref="AcquireAsync"/>
    /// immediately before issuing a request; the limiter delays the returned
    /// task until issuing the request would stay within the configured rate.
    /// </summary>
    public interface IRateLimiter
    {
        Task AcquireAsync(CancellationToken cancellationToken);
    }
}
