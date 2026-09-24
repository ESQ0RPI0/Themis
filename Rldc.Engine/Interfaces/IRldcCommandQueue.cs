namespace Rldc.Engine.Interfaces
{

    public interface IRldcCommandQueue<TInput>
    {
        Task EnqueueAsync(TInput command, CancellationToken cancellationToken = default);
        Task EnqueueAsync(IEnumerable<TInput> requests, string? command, CancellationToken cancellationToken = default);
        Task EnqueueAsync(TInput request, string? command, CancellationToken cancellationToken = default);
    }
}
