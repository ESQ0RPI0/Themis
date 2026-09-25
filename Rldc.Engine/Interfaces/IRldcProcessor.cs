using Rldc.Common;

namespace Rldc.Engine.Interfaces
{
    public interface IRldcProcessor<TInput>
    {
        Task<IEnumerable<DecisionAnswer>> ProcessAsync(CancellationToken cancellationToken = default);
    }
}
