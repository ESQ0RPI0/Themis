using Rldc.Common;
using Rldc.Common.Answers;
using Rldc.Common.Responses;
using Rldc.Tests.Fixtures;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Rldc.Tests.PerformanceTests;

[TestClass]
[TestCategory("ModelIntegration")]
[DoNotParallelize]
public sealed class EmailStateOnnxIntegrationTests
{
    private const int MemorySampleLimit = 50;
    private const int IterationLogLimit = 100;
    private const int MinimumSampleInterval = 1;
    private const double P95Percentile = 0.95;
    private const double BytesPerMegabyte = 1024d * 1024d;
    private static readonly int PermutationSeed = 1729;

    private OnnxIntegrationTestFixture _fixture = null!;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public async Task SetUp()
    {
        try
        {
            _fixture = await OnnxIntegrationTestFixture.SetUpAsync();
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"Email-state ONNX integration setup failed: {exception.Message}");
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
            Assert.Fail($"Email-state ONNX integration cleanup failed: {exception.Message}");
            throw;
        }
    }

    private async Task<DecisionResponse> InferAsync(DecisionRequest request)
    {
        try
        {
            return await _fixture.InferAsync(request);
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"Email-state ONNX model inference failed: {exception.Message}");
            throw;
        }
    }

    [TestMethod]
    public async Task InferAsync_WithEmailStateAndChoiceQuestion_ReturnsChoiceAnswerAndUsageMetrics()
    {
        var state = new EmailState(
            "Please confirm your account password using the link below.",
            "Account security review",
            "security@example.test",
            ["reader@example.test"],
            true);
        var request = CreateRequest(
            state,
            "Classify the email's request.",
            "risk",
            new(
                QuestionType.Choice,
                "Is this message phishing or legitimate?",
                JsonSerializer.SerializeToElement(new { phishing = "phishing", legitimate = "legitimate" })));

        var response = await InferAsync(request);

        Assert.IsInstanceOfType<ChoiceAnswer>(response.Answers["risk"]);
        var answer = (ChoiceAnswer)response.Answers["risk"];
        Assert.IsTrue(answer.Choice is "phishing" or "legitimate");
        CollectionAssert.AreEquivalent(new[] { "phishing", "legitimate" }, answer.Probabilities.Keys.ToArray());
        Assert.IsTrue(answer.Probabilities.ContainsKey(answer.Choice));
        AssertProbabilities(answer.Probabilities.Values);
        Assert.IsLessThan(1e-6, Math.Abs(answer.Probabilities.Values.Sum() - 1d));
        AssertUsageMetrics(response);
    }

    [TestMethod]
    [DataRow(100, DisplayName = "Randomized choice order benchmark - 100 iterations")]
    [DataRow(1000, DisplayName = "Randomized choice order benchmark - 1000 iterations")]
    public async Task InferAsync_WithRandomizedChoiceOrder_ReportsPositionSensitivityBenchmark(int iterations)
    {
        var seed = PermutationSeed;
        var options = new[] { "phishing", "legitimate" };
        Assert.IsGreaterThan(0, iterations);
        var state = new EmailState(
            "Please confirm your account password using the link below.",
            "Account security review",
            "security@example.test",
            ["reader@example.test"],
            true);

        using var process = Process.GetCurrentProcess();
        var beforeModelLoad = _fixture.BeforeModelLoad;
        var modelId = _fixture.ModelId;
        var afterProviderLoad = _fixture.AfterProviderLoad;
        await InferAsync(CreateChoiceRequest(state, options));
        var baseline = OnnxIntegrationMemorySnapshot.Capture(process);

        TestContext.WriteLine(FormattableString.Invariant(
            $"iterations={iterations}, seed={seed}, model={modelId}"));

        WriteMemoryPhase("before_model_load", beforeModelLoad);
        WriteMemoryPhase("after_provider_load", afterProviderLoad);
        WriteMemoryPhase("after_warmup_baseline", baseline);

        var memorySampleInterval = Math.Max(MinimumSampleInterval, iterations / MemorySampleLimit);
        var iterationLogInterval = Math.Max(MinimumSampleInterval, iterations / IterationLogLimit);
        TestContext.WriteLine(FormattableString.Invariant(
            $"memory_sample_interval={memorySampleInterval},iteration_log_interval={iterationLogInterval}"));
        TestContext.WriteLine(
            "iteration,usage_latency_ms,wall_latency_ms,selected_choice,selected_probability,option_order");

        var random = new Random(seed);
        var countsByPosition = new int[options.Length, options.Length];
        var selectedByPosition = new int[options.Length, options.Length];
        var probabilitySumsByPosition = new double[options.Length, options.Length];
        var usageLatencies = new double[iterations];
        var wallLatencies = new double[iterations];
        var memorySamples = new List<MemorySample>
        {
            new("before_model_load", beforeModelLoad),
            new("after_provider_load", afterProviderLoad),
            new("after_warmup", baseline)
        };
        double totalUsageLatency = 0;
        double totalWallLatency = 0;

        for (var iteration = 0; iteration < iterations; iteration++)
        {
            var orderedOptions = options.ToArray();
            Shuffle(orderedOptions, random);
            var stopwatch = Stopwatch.StartNew();
            var response = await InferAsync(CreateChoiceRequest(state, orderedOptions));
            stopwatch.Stop();

            var answer = (ChoiceAnswer)response.Answers["risk"];
            var wallLatency = stopwatch.Elapsed.TotalMilliseconds;
            var usageLatency = response.Usage.LatencyMilliseconds;
            usageLatencies[iteration] = usageLatency;
            wallLatencies[iteration] = wallLatency;
            totalUsageLatency += usageLatency;
            totalWallLatency += wallLatency;
            for (var position = 0; position < orderedOptions.Length; position++)
            {
                var optionIndex = Array.IndexOf(options, orderedOptions[position]);
                var probability = answer.Probabilities[orderedOptions[position]];
                countsByPosition[position, optionIndex]++;
                probabilitySumsByPosition[position, optionIndex] += probability;
                if (answer.Choice == orderedOptions[position])
                {
                    selectedByPosition[position, optionIndex]++;
                }
            }

            var completedIterations = iteration + 1;
            if (completedIterations % memorySampleInterval == 0 || completedIterations == iterations)
            {
                memorySamples.Add(new(
                    completedIterations.ToString(CultureInfo.InvariantCulture),
                    OnnxIntegrationMemorySnapshot.Capture(process)));
            }

            if (completedIterations % iterationLogInterval == 0 || completedIterations == iterations)
            {
                TestContext.WriteLine(FormattableString.Invariant(
                    $"{completedIterations},{usageLatency:F3},{wallLatency:F3},{answer.Choice},{answer.Probabilities[answer.Choice]:F6},{string.Join(">", orderedOptions)}"));
            }
        }

        TestContext.WriteLine(FormattableString.Invariant($"mean_usage_latency_ms={totalUsageLatency / iterations:F3}"));
        TestContext.WriteLine(FormattableString.Invariant($"mean_wall_latency_ms={totalWallLatency / iterations:F3}"));
        Array.Sort(usageLatencies);
        Array.Sort(wallLatencies);
        TestContext.WriteLine(FormattableString.Invariant(
            $"usage_latency_ms_min={usageLatencies[0]:F3},p95={Percentile(usageLatencies, P95Percentile):F3},max={usageLatencies[^1]:F3}"));
        TestContext.WriteLine(FormattableString.Invariant(
            $"wall_latency_ms_min={wallLatencies[0]:F3},p95={Percentile(wallLatencies, P95Percentile):F3},max={wallLatencies[^1]:F3}"));
        WriteMemorySummary(baseline, memorySamples, iterations);
        TestContext.WriteLine("position,option,appearances,selected,selection_rate,mean_probability");
        for (var position = 0; position < options.Length; position++)
        {
            for (var optionIndex = 0; optionIndex < options.Length; optionIndex++)
            {
                var count = countsByPosition[position, optionIndex];
                if (count == 0)
                {
                    continue;
                }

                TestContext.WriteLine(FormattableString.Invariant(
                    $"{position + 1},{options[optionIndex]},{count},{selectedByPosition[position, optionIndex]},{(double)selectedByPosition[position, optionIndex] / count:F4},{probabilitySumsByPosition[position, optionIndex] / count:F6}"));
            }
        }
    }

    private void WriteMemoryPhase(string phase, OnnxIntegrationMemorySnapshot snapshot) =>
        TestContext.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "memory_phase={0},managed_heap_mb={1:F1},working_set_mb={2:F1},private_bytes_mb={3:F1},allocated_mb={4:F1},gc0={5},gc1={6},gc2={7}",
            phase,
            ToMegabytes(snapshot.ManagedHeapBytes),
            ToMegabytes(snapshot.WorkingSetBytes),
            ToMegabytes(snapshot.PrivateBytes),
            ToMegabytes(snapshot.TotalAllocatedBytes),
            snapshot.Gen0Collections,
            snapshot.Gen1Collections,
            snapshot.Gen2Collections));

    private void WriteMemorySummary(
        OnnxIntegrationMemorySnapshot baseline,
        IReadOnlyList<MemorySample> samples,
        int iterations)
    {
        var finalSample = samples[^1];
        var final = finalSample.Snapshot;
        var allocatedBytes = final.TotalAllocatedBytes - baseline.TotalAllocatedBytes;
        TestContext.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "memory_final_delta_mb=managed:{0:F1},working_set:{1:F1},private_bytes:{2:F1},allocated:{3:F1}",
            ToMegabytes(final.ManagedHeapBytes - baseline.ManagedHeapBytes),
            ToMegabytes(final.WorkingSetBytes - baseline.WorkingSetBytes),
            ToMegabytes(final.PrivateBytes - baseline.PrivateBytes),
            ToMegabytes(allocatedBytes)));
        TestContext.WriteLine(FormattableString.Invariant(
            $"managed_allocated_bytes_delta={allocatedBytes},managed_allocated_bytes_per_iteration={(double)allocatedBytes / iterations:F0}"));
        TestContext.WriteLine(FormattableString.Invariant(
            $"gc_collections_since_warmup=gen0:{final.Gen0Collections - baseline.Gen0Collections},gen1:{final.Gen1Collections - baseline.Gen1Collections},gen2:{final.Gen2Collections - baseline.Gen2Collections}"));
        TestContext.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "memory_sampled_peak_mb=managed:{0:F1},working_set:{1:F1},private_bytes:{2:F1}",
            ToMegabytes(samples.Max(sample => sample.Snapshot.ManagedHeapBytes)),
            ToMegabytes(samples.Max(sample => sample.Snapshot.WorkingSetBytes)),
            ToMegabytes(samples.Max(sample => sample.Snapshot.PrivateBytes))));
        TestContext.WriteLine("memory_sample,managed_heap_mb,working_set_mb,private_bytes_mb,total_allocated_mb,gc0_total,gc1_total,gc2_total");
        foreach (var sample in samples)
        {
            TestContext.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "{0},{1:F1},{2:F1},{3:F1},{4:F1},{5},{6},{7}",
                sample.Label,
                ToMegabytes(sample.Snapshot.ManagedHeapBytes),
                ToMegabytes(sample.Snapshot.WorkingSetBytes),
                ToMegabytes(sample.Snapshot.PrivateBytes),
                ToMegabytes(sample.Snapshot.TotalAllocatedBytes),
                sample.Snapshot.Gen0Collections,
                sample.Snapshot.Gen1Collections,
                sample.Snapshot.Gen2Collections));
        }
    }

    private static double Percentile(IReadOnlyList<double> sortedValues, double percentile)
    {
        var index = (int)Math.Ceiling(sortedValues.Count * percentile) - 1;
        return sortedValues[Math.Clamp(index, 0, sortedValues.Count - 1)];
    }

    private static double ToMegabytes(long bytes) => bytes / BytesPerMegabyte;

    private readonly record struct MemorySample(string Label, OnnxIntegrationMemorySnapshot Snapshot);

    private static DecisionRequest CreateChoiceRequest(EmailState state, IEnumerable<string> options) =>
        CreateRequest(
            state,
            "Classify the email's request.",
            "risk",
            new(
                QuestionType.Choice,
                "Is this message phishing or legitimate?",
                JsonSerializer.SerializeToElement(options.ToDictionary(option => option, option => option))));

    private static void Shuffle<T>(T[] items, Random random)
    {
        for (var index = items.Length - 1; index > 0; index--)
        {
            var swapIndex = random.Next(index + 1);
            (items[index], items[swapIndex]) = (items[swapIndex], items[index]);
        }
    }

    [TestMethod]
    public async Task InferAsync_WithEmailStateAndScoreQuestion_ReturnsScoreAnswerAndUsageMetrics()
    {
        var state = new EmailState(
            "The invoice is due tomorrow. Please review the attached statement.",
            "Invoice reminder",
            "billing@example.test",
            ["reader@example.test"],
            false);
        var scoreOptions = new[] { "low", "medium", "high" };
        var legend = new[] { "level 0", "level 1", "level 2" };
        var request = CreateRequest(
            state,
            "Assess the urgency of the email.",
            "urgency",
            new(
                QuestionType.Score,
                "How urgent is the requested action?",
                JsonSerializer.SerializeToElement(scoreOptions)));

        var response = await InferAsync(request);

        Assert.IsInstanceOfType<ScoreAnswer>(response.Answers["urgency"]);
        var answer = (ScoreAnswer)response.Answers["urgency"];
        CollectionAssert.AreEqual(legend, answer.Legend.ToArray());
        CollectionAssert.AreEquivalent(legend, answer.Probabilities.Keys.ToArray());
        Assert.IsGreaterThanOrEqualTo(0d, answer.Score);
        Assert.IsLessThan((double)legend.Length, answer.Score);
        Assert.IsGreaterThanOrEqualTo(0d, answer.ExpectedScore);
        Assert.IsLessThan((double)legend.Length, answer.ExpectedScore);
        AssertProbabilities(answer.Probabilities.Values);
        Assert.IsLessThan(1e-6, Math.Abs(answer.Probabilities.Values.Sum() - 1d));
        AssertUsageMetrics(response);
    }

    [TestMethod]
    public async Task InferAsync_WithEmailStateAndNoulQuestion_ReturnsNoulAnswerAndUsageMetrics()
    {
        var state = new EmailState(
            "Your account will be closed unless you verify your identity.",
            "Action required",
            "support@example.test",
            ["reader@example.test"],
            true);
        var request = CreateRequest(
            state,
            "Determine whether the email requests sensitive information.",
            "credentials",
            new(QuestionType.Noul, "Does the message ask for credentials?"));

        var response = await InferAsync(request);

        Assert.IsInstanceOfType<NoulAnswer>(response.Answers["credentials"]);
        var answer = (NoulAnswer)response.Answers["credentials"];
        AssertProbability(answer.Noul);
        AssertProbability(answer.Probability);
        Assert.IsGreaterThanOrEqualTo(0.5d, answer.Confidence);
        Assert.IsLessThanOrEqualTo(1d, answer.Confidence);
        AssertUsageMetrics(response);
    }

    private static DecisionRequest CreateRequest(
        EmailState state,
        string centralQuestion,
        string questionId,
        QuestionDefinition question) =>
        new(
            JsonSerializer.SerializeToElement(state),
            centralQuestion,
            new Dictionary<string, QuestionDefinition> { [questionId] = question });

    private static void AssertUsageMetrics(DecisionResponse response)
    {
        Assert.AreEqual(1, response.Usage.Questions);
        Assert.IsGreaterThan(
            0,
            response.Usage.InputTokens,
            $"Expected positive input token usage; received {response.Usage.InputTokens}.");
        Assert.IsFalse(double.IsNaN(response.Usage.LatencyMilliseconds));
        Assert.IsLessThan(double.PositiveInfinity, response.Usage.LatencyMilliseconds);
        Assert.IsGreaterThan(0d, response.Usage.LatencyMilliseconds);
    }

    private static void AssertProbabilities(IEnumerable<double> probabilities)
    {
        foreach (var probability in probabilities)
        {
            AssertProbability(probability);
        }
    }

    private static void AssertProbability(double probability)
    {
        Assert.IsGreaterThanOrEqualTo(0d, probability);
        Assert.IsLessThanOrEqualTo(1d, probability);
    }

}
