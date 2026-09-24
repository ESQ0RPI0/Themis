using Rldc.Common;

namespace Rldc.Engine.Interfaces
{
    public interface IRldcProcessor<T> where T : IRldcExecitonCommand
    {
        Task<IEnumerable<DecisionAnswer>> ProcessAsync(CancellationToken cancellationToken = default);
    }
}
