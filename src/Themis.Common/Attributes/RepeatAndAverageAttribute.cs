namespace Themis.Common.Attributes;

/// <summary>Repeats a mapped member request and averages its numeric score answers.</summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field, Inherited = true)]
public sealed class RepeatAndAverageAttribute : PermissiveAttribute
{
    /// <summary>Creates a repeat-and-average rule.</summary>
    /// <param name="repetitions">Number of inference requests to average.</param>
    public RepeatAndAverageAttribute(int repetitions)
    {
        if (repetitions < 2)
            throw new ArgumentOutOfRangeException(nameof(repetitions), "At least two repetitions are required.");
        Repetitions = repetitions;
    }

    /// <summary>Gets the number of inference requests to average.</summary>
    public int Repetitions { get; }
}
