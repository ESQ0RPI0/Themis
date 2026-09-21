namespace Rldc.Common.Attributes;

/// <summary>Describes a typed decision question on a contract type or member.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Property | AttributeTargets.Field)]
public abstract class DecisionAttribute : Attribute
{
    /// <summary>Creates question metadata.</summary>
    /// <param name="instructions">Instructions presented to the inference provider.</param>
    protected DecisionAttribute(string instructions)
    {
        Instructions = string.IsNullOrWhiteSpace(instructions)
            ? throw new ArgumentException("Instructions are required.", nameof(instructions))
            : instructions;
    }

    /// <summary>Gets or sets the question identifier.</summary>
    public string? Name { get; set; }

    /// <summary>Gets the provider instructions.</summary>
    public string Instructions { get; }

    /// <summary>Gets or sets JSON criteria for the question.</summary>
    public string? CriteriaJson { get; set; }
}
