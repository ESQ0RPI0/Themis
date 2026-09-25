namespace Rldc.Engine.Interfaces
{

    public interface IRldcCommandQueue<TInput>
    {
        Task EnqueueAsync(TInput command, CancellationToken cancellationToken = default);
        Task EnqueueAsync(IEnumerable<TInput> requests, CancellationToken cancellationToken = default);
        Task EnqueueAsync(TInput request, string? key, CancellationToken cancellationToken = default);
        Task EnqueueAsync(IEnumerable<TInput> requests, string? key, CancellationToken cancellationToken = default);
    }
}
