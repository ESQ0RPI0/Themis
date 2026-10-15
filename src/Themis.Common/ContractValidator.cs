namespace Themis.Common;

/// <summary>Validates inference option values before they reach a provider.</summary>
public static class ContractValidator
{
    /// <summary>Throws when an inference option is outside its supported range.</summary>
    /// <param name="options">Inference options to validate.</param>
    public static void Validate(InferenceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Temperature is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(options.Temperature));
        if (options.TopP is <= 0 or > 1) throw new ArgumentOutOfRangeException(nameof(options.TopP));
        if (options.MaxTokens <= 0) throw new ArgumentOutOfRangeException(nameof(options.MaxTokens));
    }
}
