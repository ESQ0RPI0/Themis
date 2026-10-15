using Themis.Common;
using Themis.Common.Attributes;

namespace Themis.Engine.Mapping;

/// <summary>Provides prior answers and mapping attributes to a mapping callback.</summary>
/// <param name="currentResults">Answers already produced in the current handler call.</param>
/// <param name="attributes">Permissive attributes discovered for the current mapping.</param>
public sealed class ThemisMappingContext(
    IReadOnlyList<DecisionAnswer> currentResults,
    IReadOnlyList<PermissiveAttribute> attributes)
{
    /// <summary>Gets the answers already produced in the current handler call.</summary>
    public IReadOnlyList<DecisionAnswer> CurrentResults { get; } =
        currentResults?.ToArray() ?? throw new ArgumentNullException(nameof(currentResults));

    /// <summary>Gets permissive attributes discovered for the input type and mapped member.</summary>
    public IReadOnlyList<PermissiveAttribute> Attributes { get; } =
        attributes?.ToArray() ?? throw new ArgumentNullException(nameof(attributes));
}
