using System.Reflection;

namespace Rldc.Engine.Mapping;

/// <summary>Stores completed member mappings for one input model and scenario.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
internal sealed record RldcMappingProfile<TInput>(
    IReadOnlyList<RldcMemberMapping<TInput>> Mappings) : IRldcMappingProfile;

/// <summary>Provides a non-generic registry storage boundary for typed profiles.</summary>
internal interface IRldcMappingProfile
{
}

/// <summary>Maps one input model into a typed decision contract.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
internal sealed class RldcMemberMapping<TInput>(
    MemberInfo member,
    Func<TInput, RldcMappingContext, IServiceProvider, RldcMappedDecision<TInput>> map)
{
    public MemberInfo Member { get; } = member;

    public Func<TInput, RldcMappingContext, IServiceProvider, RldcMappedDecision<TInput>> Map { get; } = map;
}
