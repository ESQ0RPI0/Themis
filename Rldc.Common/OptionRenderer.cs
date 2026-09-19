using System.Globalization;

namespace Rldc.Common;

public static class OptionRenderer
{
    public static string Render(InferenceOptions options)
    {
        ContractValidator.Validate(options);
        return string.Format(CultureInfo.InvariantCulture, "max_tokens={0};temperature={1:0.###};top_p={2:0.###}", options.MaxTokens, options.Temperature, options.TopP);
    }
}
