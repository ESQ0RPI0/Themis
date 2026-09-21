namespace Rldc.Common.Attributes;

/// <summary>Marks a type or member as a binary noul decision contract.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Property | AttributeTargets.Field)]
public sealed class NoulAttribute : DecisionAttribute
{
    /// <summary>Creates noul question metadata.</summary>
    /// <param name="instructions">Instructions presented to the inference provider.</param>
    public NoulAttribute(string instructions)
        : base(instructions)
    {
    }
}
