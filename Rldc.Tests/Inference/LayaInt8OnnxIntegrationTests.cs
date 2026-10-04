using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Responses;
using Rldc.Tests.Fixtures;
using Rldc.TestSupport;
using System.Diagnostics;
using System.Text.Json;

namespace Rldc.Tests.Inference;

[TestClass]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class LayaInt8OnnxIntegrationTests
{
    private const int WarmInferenceCount = 1;
    private OnnxIntegrationTestFixture _fixture = null!;
    private double _modelBundlePrepareMilliseconds;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public async Task SetUp()
    {
        try
        {
            var preparationStopwatch = Stopwatch.StartNew();
            await LayaIntegrationModelBundles.EnsureBundleAsync(LayaIntegrationModelVariant.Int8);
            preparationStopwatch.Stop();
            _modelBundlePrepareMilliseconds = preparationStopwatch.Elapsed.TotalMilliseconds;
            _fixture = await OnnxIntegrationTestFixture.SetUpAsync(LayaIntegrationModelVariant.Int8);
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"INT8 ONNX integration setup failed: {exception.Message}");
            throw;
        }
    }

    [TestCleanup]
    public void TearDown()
    {
        try
        {
            _fixture?.Dispose();
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"INT8 ONNX integration cleanup failed: {exception.Message}");
            throw;
        }
    }

    [TestMethod]
    public async Task InferAsync_WhenPublicMattepiuInt8BundleIsDownloaded_ReturnsChoiceAndReportsLatency()
    {
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { text = "The deployment completed without errors." }),
            "How did the deployment go?",
            new Dictionary<string, QuestionDefinition>
            {
                ["status"] = new(
                    QuestionType.Choice,
                    "Select the deployment result.",
                    JsonSerializer.SerializeToElement(new { success = "success", failure = "failure" }))
            });

        DecisionResponse response;
        var firstInferenceStopwatch = Stopwatch.StartNew();
        double[] warmLatencies;
        try
        {
            response = await _fixture.InferAsync(request);
            firstInferenceStopwatch.Stop();

            warmLatencies = new double[WarmInferenceCount];
            for (var index = 0; index < warmLatencies.Length; index++)
            {
                var stopwatch = Stopwatch.StartNew();
                response = await _fixture.InferAsync(request);
                stopwatch.Stop();
                warmLatencies[index] = stopwatch.Elapsed.TotalMilliseconds;
            }
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"INT8 ONNX integration inference failed: {exception.Message}");
            throw;
        }

        Array.Sort(warmLatencies);
        var answer = response.Answers["status"];

        Assert.IsInstanceOfType<ChoiceAnswer>(answer);
        TestContext.WriteLine(
            FormattableString.Invariant(
                $"model={_fixture.ModelId},variant={_fixture.ModelVariant},model_bundle_prepare_ms={_modelBundlePrepareMilliseconds:F3},first_wall_ms={firstInferenceStopwatch.Elapsed.TotalMilliseconds:F3},warm_mean_ms={warmLatencies.Average():F3},warm_p95_ms={warmLatencies[^1]:F3}"));
    }
}
