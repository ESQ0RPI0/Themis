using Themis.Common.Exceptions;

namespace Themis.Inference.Onnx;

/// <summary>Configures the RLCD ONNX request builder's text-token limits.</summary>
public sealed class RlcdInputOptions
{
    /// <summary>Gets or sets the combined budget for the question prompt and rendered options.</summary>
    public int PromptAndOptionsTokenBudget { get; set; } = 192;

    /// <summary>Gets or sets the maximum number of text tokens retained from one rendered option.</summary>
    public int MaximumTokensPerOption { get; set; } = 48;

    internal const int MinimumPromptTokenBudget = 16;
    internal const int MinimumTokensPerOption = 4;
    internal const int SequenceLengthOverhead = 4;

    internal void ValidateForSequenceLength(int sequenceLength)
    {
        if (PromptAndOptionsTokenBudget < MinimumPromptTokenBudget)
        {
            throw new ThemisConfigurationException(
                $"{nameof(PromptAndOptionsTokenBudget)} must be at least {MinimumPromptTokenBudget}.");
        }
        if (MaximumTokensPerOption < MinimumTokensPerOption ||
            MaximumTokensPerOption > PromptAndOptionsTokenBudget)
        {
            throw new ThemisConfigurationException(
                $"{nameof(MaximumTokensPerOption)} must be between {MinimumTokensPerOption} and " +
                $"{PromptAndOptionsTokenBudget}.");
        }
        if (sequenceLength <= 0 ||
            PromptAndOptionsTokenBudget > sequenceLength - SequenceLengthOverhead)
        {
            throw new ThemisConfigurationException(
                $"{nameof(PromptAndOptionsTokenBudget)} must leave room for the model's {sequenceLength}-token " +
                "sequence contract.");
        }
    }
}
