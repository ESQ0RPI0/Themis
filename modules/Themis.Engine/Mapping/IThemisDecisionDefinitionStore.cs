namespace Themis.Engine.Mapping;

/// <summary>Stores decision definitions that can be added to Engine mapping scenarios.</summary>
public interface IThemisDecisionDefinitionStore
{
    /// <summary>Gets definitions for an input type and scenario.</summary>
    /// <param name="inputType">Full name of the mapped input type.</param>
    /// <param name="mappingKey">Scenario key.</param>
    /// <param name="cancellationToken">Token used to cancel retrieval.</param>
    /// <returns>The matching decision definitions.</returns>
    ValueTask<IReadOnlyList<ThemisDecisionDefinition>> GetAsync(
        string inputType,
        string mappingKey,
        CancellationToken cancellationToken = default);

    /// <summary>Adds a decision definition.</summary>
    /// <param name="definition">Definition to add.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>A task that completes when the definition has been added.</returns>
    ValueTask AddAsync(
        ThemisDecisionDefinition definition,
        CancellationToken cancellationToken = default);

    /// <summary>Replaces an existing definition with the same type, scenario, and decision keys.</summary>
    /// <param name="definition">Replacement definition.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>A task that completes when the definition has been updated.</returns>
    ValueTask UpdateAsync(
        ThemisDecisionDefinition definition,
        CancellationToken cancellationToken = default);

    /// <summary>Removes a decision definition.</summary>
    /// <param name="inputType">Full name of the mapped input type.</param>
    /// <param name="mappingKey">Scenario key.</param>
    /// <param name="decisionKey">Decision identifier.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns><see langword="true"/> when a definition was removed.</returns>
    ValueTask<bool> DeleteAsync(
        string inputType,
        string mappingKey,
        string decisionKey,
        CancellationToken cancellationToken = default);
}
