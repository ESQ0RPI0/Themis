using Themis.Engine;

namespace Themis.Engine.Interfaces;

/// <summary>Processes queued commands for one input type.</summary>
/// <typeparam name="TInput">Input object type.</typeparam>
internal interface IThemisProcessor<TInput>
{
    /// <summary>Processes all currently queued commands and returns their answers.</summary>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>The answers produced by the queued commands.</returns>
    Task<IEnumerable<Themis.Common.DecisionAnswer>> ProcessAsync(CancellationToken cancellationToken = default);

    /// <summary>Processes queued commands and preserves their typed mapping results.</summary>
    /// <param name="cancellationToken">Token used to cancel processing.</param>
    /// <returns>Mapped answers and responses associated with <typeparamref name="TInput"/>.</returns>
    Task<ThemisHandlerResult<TInput>> ProcessDetailedAsync(CancellationToken cancellationToken = default);
}
