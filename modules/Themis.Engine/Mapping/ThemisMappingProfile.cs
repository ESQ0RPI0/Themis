using System.Reflection;
using System.Collections.Concurrent;
using Themis.Common.Exceptions;

namespace Themis.Engine.Mapping;

/// <summary>Stores completed member mappings for one input model and scenario.</summary>
/// <typeparam name="TInput">Input model type.</typeparam>
internal sealed class ThemisMappingProfile<TInput> : IThemisMappingProfile
{
    private readonly ConcurrentDictionary<MemberInfo, byte> _members = new();
    private readonly ConcurrentQueue<ThemisMemberMapping<TInput>> _mappings = new();

    public IReadOnlyList<ThemisMemberMapping<TInput>> Mappings => _mappings.ToArray();

    public void Register(ThemisMemberMapping<TInput> mapping)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        if (!_members.TryAdd(mapping.Member, 0))
            throw new ThemisMappingException(
                $"Member '{mapping.Member.Name}' for input '{typeof(TInput).FullName}' is already completed.");

        _mappings.Enqueue(mapping);
    }
}
