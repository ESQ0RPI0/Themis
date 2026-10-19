using Themis.Inference.Onnx;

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
    public void ValidateForSequenceLength_WhenBudgetIsBelowMinimum_ThrowsInvalidOperationException()
    {
        var options = new RlcdInputOptions
        {
            PromptAndOptionsTokenBudget = 15
        };

        Assert.ThrowsExactly<InvalidOperationException>(() => options.ValidateForSequenceLength(512));
    }

    [TestMethod]
    public void ValidateForSequenceLength_WhenOptionLimitIsBelowMinimum_ThrowsInvalidOperationException()
    {
        var options = new RlcdInputOptions
        {
            MaximumTokensPerOption = 3
        };

        Assert.ThrowsExactly<InvalidOperationException>(() => options.ValidateForSequenceLength(512));
    }

    [TestMethod]
    public void ValidateForSequenceLength_WhenBudgetExceedsModelContract_ThrowsInvalidOperationException()
    {
        var options = new RlcdInputOptions
        {
            PromptAndOptionsTokenBudget = 193
        };

        Assert.ThrowsExactly<InvalidOperationException>(() => options.ValidateForSequenceLength(196));
    }
}
