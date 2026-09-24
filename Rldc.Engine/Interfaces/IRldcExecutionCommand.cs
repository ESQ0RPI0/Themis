using Rldc.Common;

namespace Rldc.Engine.Interfaces
{
    public interface IRldcExecitonCommand
    {
        Task<IEnumerable<DecisionAnswer>> ProvideAsync(CancellationToken cancellationToken = default);
    }
}
