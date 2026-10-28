using Themis.Common;
using Themis.Engine.Mapping;

namespace Themis.Engine.Interfaces;

/// <summary>Creates and executes mappings for one input type.</summary>
/// <typeparam name="TInput">Input object type.</typeparam>
public interface IThemisMapper<TInput>
{
    /// <summary>Creates a mapping builder for a named scenario.</summary>
    /// <param name="key">Required scenario key used to select the completed member mappings.</param>
    /// <returns>A fluent mapping builder.</returns>
    ThemisMapperBuilder<TInput> CreateMap(string key);

    /// <summary>Synchronously maps one input object through its code-defined mappings.</summary>
    /// <param name="input">Input object to map.</param>
    /// <param name="serviceProvider">Provider from the active processing scope, supplied to scoped mapping callbacks.</param>
    /// <param name="key">Optional profile key.</param>
    /// <param name="currentResults">Prior answers from the current handler call.</param>
    /// <param name="cancellationToken">Token used to cancel mapping enumeration.</param>
    /// <returns>Mapped requests for processing.</returns>
    IEnumerable<ThemisMappedDecision<TInput>> MapOne(
        TInput input,
        IServiceProvider serviceProvider,
        string? key = null,
        IReadOnlyList<DecisionAnswer>? currentResults = null,
        CancellationToken cancellationToken = default);

    /// <summary>Maps one input object to code-defined and optionally stored model requests.</summary>
    /// <param name="input">Input object to map.</param>
    /// <param name="serviceProvider">Provider from the active processing scope.</param>
    /// <param name="key">Optional profile key.</param>
    /// <param name="currentResults">Prior answers from the current handler call.</param>
    /// <param name="cancellationToken">Token used to cancel mapping and storage retrieval.</param>
    /// <returns>An asynchronous sequence of mapped requests.</returns>
    IAsyncEnumerable<ThemisMappedDecision<TInput>> MapOneAsync(
        TInput input,
        IServiceProvider serviceProvider,
        string? key = null,
        IReadOnlyList<DecisionAnswer>? currentResults = null,
        CancellationToken cancellationToken = default);
}
