using System.Diagnostics;
using System.Text.Json;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;
using Themis.Core.Interfaces;

namespace Themis.Tests;

[TestClass]
public sealed class DecisionInferenceDiagnosticsTests
{
    [TestMethod]
    public async Task InferAsync_WhenTracingIsEnabled_ExcludesRequestAndQuestionValues()
    {
        // Arrange
        var tags = new List<KeyValuePair<string, object?>>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == DecisionInferenceDiagnostics.InstrumentationName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                if (activity.OperationName == "decision.inference")
                    tags.AddRange(activity.TagObjects);
            }
        };
        ActivitySource.AddActivityListener(listener);
        var router = new ThemisDecisionRouter(new DiagnosticTestProvider());
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { value = "sensitive-state" }),
            "Make a choice.",
            new Dictionary<string, QuestionDefinition>
            {
                ["sensitive-question-id"] = new(QuestionType.Choice, "Do not record this.")
            });

        // Act
        _ = await router.PredictAsync(request, CancellationToken.None);

        // Assert
        Assert.IsTrue(tags.Any(tag => tag.Key == "outcome" && Equals(tag.Value, "success")));
        Assert.IsFalse(tags.Any(tag =>
            tag.Value?.ToString()?.Contains("sensitive", StringComparison.OrdinalIgnoreCase) == true));
    }

    private sealed class DiagnosticTestProvider : IDecisionInferenceProvider
    {
        public Task<DecisionResponse> InferAsync(
            DecisionRequest request,
            string model,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new DecisionResponse(
                new Dictionary<string, DecisionAnswer>(),
                model,
                new(0, 0)));
    }
}
