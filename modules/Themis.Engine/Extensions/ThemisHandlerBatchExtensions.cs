using Themis.Engine.Interfaces;

namespace Themis.Engine.Extensions;

/// <summary>Provides bounded batch processing for independent Engine inputs.</summary>
public static class ThemisHandlerBatchExtensions
{
    /// <summary>Processes independent inputs concurrently with a separate scope and answer history per input.</summary>
    /// <typeparam name="TInput">Input object type.</typeparam>
    /// <param name="handler">Handler used to process each input.</param>
    /// <param name="requests">Independent input objects to process in input order.</param>
    /// <param name="key">Optional mapping scenario key.</param>
    /// <param name="maxConcurrency">Maximum number of inputs processed at once; defaults to one.</param>
    /// <param name="cancellationToken">Token used to cancel the batch.</param>
    /// <returns>One ordered outcome for each input, including item-specific processing errors.</returns>
    public static async Task<IReadOnlyList<ThemisHandlerBatchItemResult<TInput>>> HandleIndependentBatchAsync<TInput>(
        this IThemisHandler handler,
        IEnumerable<TInput> requests,
        string? key = null,
        int maxConcurrency = 1,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(requests);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxConcurrency, nameof(maxConcurrency));
        cancellationToken.ThrowIfCancellationRequested();

        var inputs = requests.ToArray();
        foreach (var input in inputs)
            ArgumentNullException.ThrowIfNull(input);

        using var concurrencyGate = new SemaphoreSlim(maxConcurrency, maxConcurrency);
        var tasks = Enumerable.Range(0, inputs.Length)
            .Select(index => ProcessIndependentInputAsync(
                handler,
                inputs[index],
                index,
                key,
                concurrencyGate,
                cancellationToken))
            .ToArray();
        return await Task.WhenAll(tasks).ConfigureAwait(false);
    }

    private static async Task<ThemisHandlerBatchItemResult<TInput>> ProcessIndependentInputAsync<TInput>(
        IThemisHandler handler,
        TInput input,
        int index,
        string? key,
        SemaphoreSlim concurrencyGate,
        CancellationToken cancellationToken)
    {
        await concurrencyGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            try
            {
                var result = await handler.HandleOneDetailedAsync(input, key, cancellationToken).ConfigureAwait(false);
                return new ThemisHandlerBatchItemResult<TInput>(index, input, result, null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (!IsFatal(exception))
            {
                return new ThemisHandlerBatchItemResult<TInput>(index, input, null, exception);
            }
        }
        finally
        {
            concurrencyGate.Release();
        }
    }

    private static bool IsFatal(Exception exception) =>
        exception is OutOfMemoryException or StackOverflowException or AccessViolationException or AppDomainUnloadedException;
}
