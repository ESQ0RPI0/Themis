namespace Rldc.Common;

public static class ContractValidator
{
    public static void Validate(InferenceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Temperature is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(options.Temperature));
        if (options.TopP is <= 0 or > 1) throw new ArgumentOutOfRangeException(nameof(options.TopP));
        if (options.MaxTokens <= 0) throw new ArgumentOutOfRangeException(nameof(options.MaxTokens));
    }
}
