namespace Themis.Engine.Mapping;

/// <summary>Produces decision definitions from application-supplied context.</summary>
public interface IThemisDecisionDefinitionProvider
{
    /// <summary>Creates definitions for the requested input type and scenario.</summary>
    /// <param name="request">Context and target scenario for definition generation.</param>
    /// <param name="cancellationToken">Token used to cancel generation.</param>
    /// <returns>Generated definitions ready for validation and persistence.</returns>
    ValueTask<IReadOnlyList<ThemisDecisionDefinition>> CreateAsync(
        ThemisDecisionPopulationRequest request,
        CancellationToken cancellationToken = default);
}
