using Themis.Common;
using Themis.Engine.Mapping;

namespace Themis.Engine;

/// <summary>Contains all mapped decision results produced during a handler call.</summary>
/// <typeparam name="TInput">Input object type.</typeparam>
/// <param name="mappings">Mapped responses produced for the input type.</param>
public sealed class ThemisHandlerResult<TInput>(IReadOnlyList<ThemisMappingResult<TInput>> mappings)
{
    /// <summary>Gets mapped responses produced for the input type.</summary>
    public IReadOnlyList<ThemisMappingResult<TInput>> Mappings { get; } =
        mappings?.ToArray() ?? throw new ArgumentNullException(nameof(mappings));

    /// <summary>Gets the typed answers produced by the mapped requests in execution order.</summary>
    public IReadOnlyList<DecisionAnswer> Answers => Mappings.Select(static mapping => mapping.Answer).ToArray();
}
