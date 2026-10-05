using System.Reflection;

namespace Rldc.Engine.Mapping;

/// <summary>Represents a mapped request and its target member.</summary>
/// <typeparam name="TInput">Input model type associated with the mapped request.</typeparam>
public sealed class RldcMappedDecision<TInput>
{
    internal RldcMappedDecision(RldcMappingContract<TInput> contract)
    {
        Contract = contract ?? throw new ArgumentNullException(nameof(contract));
        Member = Contract.TargetMember;
    }

    /// <summary>Gets the input member associated with this mapped request.</summary>
    public MemberInfo Member { get; }

    /// <summary>Gets the mapping contract generated for the current input.</summary>
    public RldcMappingContract<TInput> Contract { get; }

}
