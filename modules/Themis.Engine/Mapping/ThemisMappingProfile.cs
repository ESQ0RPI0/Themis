using System.Reflection;
using System.Collections.Concurrent;

namespace Rldc.Engine.Mapping;

/// <summary>Stores completed member mappings for one input model and scenario.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
internal sealed class RldcMappingProfile<TInput> : IRldcMappingProfile
{
    private readonly ConcurrentDictionary<MemberInfo, byte> _members = new();
    private readonly ConcurrentQueue<RldcMemberMapping<TInput>> _mappings = new();

    public IReadOnlyList<RldcMemberMapping<TInput>> Mappings => _mappings.ToArray();

    public void Register(RldcMemberMapping<TInput> mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        if (!_members.TryAdd(mapping.Member, 0))
            throw new InvalidOperationException(
                $"Member '{mapping.Member.Name}' for input '{typeof(TInput).FullName}' is already completed.");

        _mappings.Enqueue(mapping);
    }
}
