using Themis.Common;
using Themis.Engine;

namespace Themis.Engine.Interfaces;

/// <summary>Orchestrates queueing, mapping, and inference for input requests.</summary>
public interface IThemisHandler
{
    /// <summary>Handles one input object using the default mapping.</summary>
    /// <typeparam name="TInput">Input object type.</typeparam>
    /// <param name="request">Input object to process.</param>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>The typed answers produced for the input.</returns>
    Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(TInput request, CancellationToken cancellationToken = default);

    /// <summary>Handles an input sequence using the default mapping.</summary>
    /// <typeparam name="TInput">Input object type.</typeparam>
    /// <param name="request">Input sequence to process.</param>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>The typed answers produced for the sequence.</returns>
    Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(IEnumerable<TInput> request, CancellationToken cancellationToken = default);

    /// <summary>Handles one input object using a mapping key.</summary>
    /// <typeparam name="TInput">Input object type.</typeparam>
    /// <param name="request">Input object to process.</param>
    /// <param name="key">Mapping scenario key.</param>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>The typed answers produced for the input.</returns>
    Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(TInput request, string key, CancellationToken cancellationToken = default);

    /// <summary>Handles an input sequence using a mapping key.</summary>
    /// <typeparam name="TInput">Input object type.</typeparam>
    /// <param name="request">Input sequence to process.</param>
    /// <param name="key">Mapping scenario key.</param>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>The typed answers produced for the sequence.</returns>
    Task<IEnumerable<DecisionAnswer>> HandleAsync<TInput>(IEnumerable<TInput> request, string key, CancellationToken cancellationToken = default);

    /// <summary>Handles one input object using an optional mapping scenario.</summary>
    /// <typeparam name="TInput">Input object type.</typeparam>
    /// <param name="request">Input object to process.</param>
    /// <param name="key">Optional mapping scenario key.</param>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>The typed answers produced for the input.</returns>
    Task<IEnumerable<DecisionAnswer>> HandleOneAsync<TInput>(
        TInput request,
        string? key = null,
        CancellationToken cancellationToken = default);

    /// <summary>Handles an input sequence using an optional mapping scenario.</summary>
    /// <typeparam name="TInput">Input object type.</typeparam>
    /// <param name="request">Input sequence to process.</param>
    /// <param name="key">Optional mapping scenario key.</param>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>The typed answers produced for the sequence.</returns>
    Task<IEnumerable<DecisionAnswer>> HandleManyAsync<TInput>(
        IEnumerable<TInput> request,
        string? key = null,
        CancellationToken cancellationToken = default);

    /// <summary>Handles one input object and returns its typed mapping results.</summary>
    /// <typeparam name="TInput">Input object type.</typeparam>
    /// <param name="request">Input object to process.</param>
    /// <param name="key">Optional mapping scenario key.</param>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>Mapped answers and responses associated with <typeparamref name="TInput"/>.</returns>
    Task<ThemisHandlerResult<TInput>> HandleOneDetailedAsync<TInput>(
        TInput request,
        string? key = null,
        CancellationToken cancellationToken = default);

    /// <summary>Handles an input sequence and returns its typed mapping results.</summary>
    /// <typeparam name="TInput">Input object type.</typeparam>
    /// <param name="request">Input sequence to process.</param>
    /// <param name="key">Optional mapping scenario key.</param>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>Mapped answers and responses associated with <typeparamref name="TInput"/>.</returns>
    Task<ThemisHandlerResult<TInput>> HandleDetailedAsync<TInput>(
        IEnumerable<TInput> request,
        string? key = null,
        CancellationToken cancellationToken = default);
}
