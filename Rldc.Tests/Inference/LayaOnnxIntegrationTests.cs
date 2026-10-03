using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Tests.Fixtures;
using System.Diagnostics;
using Rldc.TestSupport;

namespace Rldc.Tests.Inference;

[TestClass]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class LayaOnnxIntegrationTests
{
    private const int WarmInferenceCount = 5;
    private OnnxIntegrationTestFixture _fixture = null!;
    private double _modelBundlePrepareMilliseconds;
    private double _fixtureSetupMilliseconds;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public async Task SetUp()
    {
        var preparationStopwatch = Stopwatch.StartNew();
        await LayaIntegrationModelBundles.EnsureBundleAsync(LayaIntegrationModelVariant.Default);
        preparationStopwatch.Stop();
        _modelBundlePrepareMilliseconds = preparationStopwatch.Elapsed.TotalMilliseconds;

        var fixtureStopwatch = Stopwatch.StartNew();
        _fixture = await OnnxIntegrationTestFixture.SetUpAsync();
        fixtureStopwatch.Stop();
        _fixtureSetupMilliseconds = fixtureStopwatch.Elapsed.TotalMilliseconds;
    }

    [AssemblyCleanup]
    public static Task TearDown() => OnnxIntegrationTestFixture.TearDownAsync();

    [TestMethod]
    public async Task InferAsync_WhenPublicMattepiuBundleIsDownloaded_ReturnsAllTypedAnswers()
    {
        var request = LayaIntegrationRequests.CreateTypedDecisionRequest();

        var firstInferenceStopwatch = Stopwatch.StartNew();
        var response = await _fixture.InferAsync(request);
        firstInferenceStopwatch.Stop();
        var firstRuntimeLatency = response.Usage.LatencyMilliseconds;

        var warmLatencies = new double[WarmInferenceCount];
        for (var index = 0; index < warmLatencies.Length; index++)
        {
            var stopwatch = Stopwatch.StartNew();
            response = await _fixture.InferAsync(request);
            stopwatch.Stop();
            warmLatencies[index] = stopwatch.Elapsed.TotalMilliseconds;
        }

        Assert.HasCount(3, response.Answers);
        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["choice"]);
        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["score"]);
        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["noul"]);

        Array.Sort(warmLatencies);
        TestContext.WriteLine(
            FormattableString.Invariant(
                $"model={_fixture.ModelId},variant={_fixture.ModelVariant},model_bundle_prepare_ms={_modelBundlePrepareMilliseconds:F3},fixture_setup_ms={_fixtureSetupMilliseconds:F3},first_wall_ms={firstInferenceStopwatch.Elapsed.TotalMilliseconds:F3},first_runtime_ms={firstRuntimeLatency:F3},warm_mean_ms={warmLatencies.Average():F3},warm_p95_ms={warmLatencies[^1]:F3}"));
    }
}
