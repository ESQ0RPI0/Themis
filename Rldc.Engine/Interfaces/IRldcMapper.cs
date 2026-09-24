using Rldc.Common;

namespace Rldc.Engine.Interfaces
{
    public interface IRldcMapper<TInput>
    {
        Task<IEnumerable<DecisionAnswer>> MapAsync(IEnumerable<TInput> request, CancellationToken cancellationToken = default);
    }
}
