namespace Rldc.Common.Attributes;

/// <summary>Marks a class or struct as an annotated decision contract.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false)]
public sealed class DecisionContractAttribute : Attribute
{
    /// <summary>Gets or sets an optional contract name.</summary>
    public string? Name { get; set; }

    /// <summary>Gets or sets the central question evaluated by the contract.</summary>
    public string? Question { get; set; }
}
