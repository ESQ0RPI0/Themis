namespace Rldc.Common.Attributes;

/// <summary>Declares the central question evaluated by an annotated decision contract.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = true)]
public sealed class DecisionQuestionAttribute : Attribute
{
    /// <summary>Creates a central decision question.</summary>
    /// <param name="question">Question presented for evaluating the contract state.</param>
    public DecisionQuestionAttribute(string question)
    {
        Question = string.IsNullOrWhiteSpace(question)
            ? throw new ArgumentException("The central question is required.", nameof(question))
            : question;
    }

    /// <summary>Gets the central question.</summary>
    public string Question { get; }
}
