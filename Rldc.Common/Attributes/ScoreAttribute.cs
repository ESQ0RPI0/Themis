namespace Rldc.Common.Attributes;

/// <summary>Marks a type or member as a numeric score decision contract.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Property | AttributeTargets.Field)]
public sealed class ScoreAttribute : DecisionAttribute
{
    /// <summary>Creates score question metadata.</summary>
    /// <param name="instructions">Instructions presented to the inference provider.</param>
    /// <param name="legend">Optional labels corresponding to score values.</param>
    public ScoreAttribute(string instructions, params string[] legend)
        : base(instructions)
    {
        Legend = legend ?? [];
    }

    /// <summary>Gets the score legend.</summary>
    public string[] Legend { get; }
}
