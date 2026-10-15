using System.Reflection;

namespace Themis.Engine.Mapping;

/// <summary>Maps one input model into a typed decision contract.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
internal sealed class ThemisMemberMapping<TInput>(
    MemberInfo member,
    Func<TInput, ThemisMappingContext, IServiceProvider, ThemisMappedDecision<TInput>> map)
{
    public MemberInfo Member { get; } = member;

    public Func<TInput, ThemisMappingContext, IServiceProvider, ThemisMappedDecision<TInput>> Map { get; } = map;
}
