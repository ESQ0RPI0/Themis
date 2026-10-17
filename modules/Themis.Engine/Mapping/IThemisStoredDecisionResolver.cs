using System.Reflection;
using Themis.Common;
using Themis.Common.Requests;

namespace Themis.Engine.Mapping;

/// <summary>Creates a per-request model request for a stored decision using application services.</summary>
public interface IThemisStoredDecisionResolver<TInput>
{
    /// <summary>Gets the key used to select this resolver from a stored definition.</summary>
    string Key { get; }

    /// <summary>Resolves the stored definition into a request for the current input.</summary>
    /// <param name="definition">Stored decision definition.</param>
    /// <param name="input">Current input object.</param>
    /// <param name="member">Mapped input property or field.</param>
    /// <param name="currentResults">Answers already produced in the current handler call.</param>
    /// <param name="serviceProvider">Services from the active processing scope.</param>
    /// <param name="cancellationToken">Token used to cancel resolution.</param>
    /// <returns>The request to send to the configured decision provider.</returns>
    ValueTask<DecisionRequest> ResolveAsync(
        ThemisDecisionDefinition definition,
        TInput input,
        MemberInfo member,
        IReadOnlyList<DecisionAnswer> currentResults,
        IServiceProvider serviceProvider,
        CancellationToken cancellationToken = default);
}
