using Themis.Inference.Onnx;
using Themis.Common.Exceptions;

namespace Themis.Tests;

[TestClass]
public sealed class RlcdInputOptionsTests
{
    [TestMethod]
    public void ValidateForSequenceLength_WhenLimitsFitContract_ReturnsNormally()
    {
        var options = new RlcdInputOptions
        {
            PromptAndOptionsTokenBudget = 192,
            MaximumTokensPerOption = 48
        };

        options.ValidateForSequenceLength(196);
    }

    [TestMethod]
    public void ValidateForSequenceLength_WhenBudgetIsBelowMinimum_ThrowsThemisConfigurationException()
    {
        var options = new RlcdInputOptions
        {
            PromptAndOptionsTokenBudget = 15
        };

        Assert.ThrowsExactly<ThemisConfigurationException>(() => options.ValidateForSequenceLength(512));
    }

    [TestMethod]
    public void ValidateForSequenceLength_WhenOptionLimitIsBelowMinimum_ThrowsThemisConfigurationException()
    {
        var options = new RlcdInputOptions
        {
            MaximumTokensPerOption = 3
        };

        Assert.ThrowsExactly<ThemisConfigurationException>(() => options.ValidateForSequenceLength(512));
    }

    [TestMethod]
    public void ValidateForSequenceLength_WhenBudgetExceedsModelContract_ThrowsThemisConfigurationException()
    {
        var options = new RlcdInputOptions
        {
            PromptAndOptionsTokenBudget = 193
        };

        Assert.ThrowsExactly<ThemisConfigurationException>(() => options.ValidateForSequenceLength(196));
    }
}
