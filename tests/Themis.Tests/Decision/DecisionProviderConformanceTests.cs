using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core.Interfaces;
using Themis.TestSupport;

namespace Themis.Tests;

[TestClass]
public sealed class DecisionProviderConformanceTests
{
    [TestMethod]
    public void ValidateResponse_WhenAnswerMatchesQuestionAndDistribution_IsValid()
    {
        // Arrange
        var request = CreateRequest();
        var response = CreateResponse(new ChoiceAnswer(
            "billing",
            new Dictionary<string, double> { ["billing"] = 0.7, ["support"] = 0.3 },
            0.7));

        // Act
        DecisionProviderConformance.ValidateResponse(request, response);

        // Assert
        Assert.AreEqual("model", response.Model);
    }

    [TestMethod]
    public void ValidateResponse_WhenDistributionDoesNotSumToOne_ThrowsInvalidDataException()
    {
        // Arrange
        var request = CreateRequest();
        var response = CreateResponse(new ChoiceAnswer(
            "billing",
            new Dictionary<string, double> { ["billing"] = 0.7, ["support"] = 0.2 },
            0.7));

        // Act
        Action act = () => DecisionProviderConformance.ValidateResponse(request, response);

        // Assert
        Assert.ThrowsExactly<InvalidDataException>(act);
    }

    [TestMethod]
    public async Task AssertCancellationAsync_WhenProviderObservesToken_Completes()
    {
        // Arrange
        var provider = new CancellationAwareProvider();

        // Act
        await DecisionProviderConformance.AssertCancellationAsync(
            cancellationToken => provider.InferAsync(CreateRequest(), "model", cancellationToken));

        // Assert
        Assert.IsTrue(provider.CancellationObserved);
    }

    [TestMethod]
    public async Task AssertExceptionPreservedAsync_WhenProviderThrowsSameInstance_Completes()
    {
        // Arrange
        var failure = new InvalidOperationException("provider failure");
        var inference = Task.FromException<DecisionResponse>(failure);

        // Act
        await DecisionProviderConformance.AssertExceptionPreservedAsync(() => inference, failure);

        // Assert
        Assert.IsTrue(inference.IsFaulted);
    }

    private static DecisionRequest CreateRequest() =>
        new(
            JsonSerializer.SerializeToElement(new { input = "value" }),
            "Choose a route.",
            new Dictionary<string, QuestionDefinition>
            {
                ["route"] = new(QuestionType.Choice, "Choose one.")
            });

    private static DecisionResponse CreateResponse(DecisionAnswer answer) =>
        new(
            new Dictionary<string, DecisionAnswer> { ["route"] = answer },
            "model",
            new(0, 1));

    private sealed class CancellationAwareProvider : IDecisionInferenceProvider
    {
        public bool CancellationObserved { get; private set; }

        public async Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default)
        {
            try
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                CancellationObserved = true;
                throw;
            }

            return CreateResponse(new ChoiceAnswer("billing", new Dictionary<string, double> { ["billing"] = 1 }, 1));
        }
    }
}
