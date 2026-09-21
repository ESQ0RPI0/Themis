namespace Rldc.Common.Attributes;

/// <summary>Marks a type or member as a categorical decision contract.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Property | AttributeTargets.Field)]
public sealed class ChoiceAttribute : DecisionAttribute
{
    /// <summary>Creates categorical question metadata.</summary>
    /// <param name="instructions">Instructions presented to the inference provider.</param>
    /// <param name="options">Optional answer labels.</param>
    public ChoiceAttribute(string instructions, params string[] options)
        : base(instructions)
    {
        Options = options ?? [];
    }

    /// <summary>Gets the allowed answer labels.</summary>
    public string[] Options { get; }
}
