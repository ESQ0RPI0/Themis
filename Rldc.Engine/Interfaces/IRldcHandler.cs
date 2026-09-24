using Rldc.Common;

namespace Rldc.Engine.Interfaces
{
    public interface IRldcHandler
    {
        Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(TInput request, CancellationToken cancellationToken = default);
        Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(IEnumerable<TInput> request, CancellationToken cancellationToken = default);
        Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(TInput request, string command, CancellationToken cancellationToken = default);
        Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(IEnumerable<TInput> request, string command, CancellationToken cancellationToken = default);
    }
}
