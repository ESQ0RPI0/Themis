using System.Reflection;

namespace Rldc.Engine.Mapping;

/// <summary>Maps one input model into a typed decision contract.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
internal sealed class RldcMemberMapping<TInput>(
    MemberInfo member,
    Func<TInput, RldcMappingContext, IServiceProvider, RldcMappedDecision<TInput>> map)
{
    public MemberInfo Member { get; } = member;

    public Func<TInput, RldcMappingContext, IServiceProvider, RldcMappedDecision<TInput>> Map { get; } = map;
}
