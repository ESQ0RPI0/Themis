using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Microsoft.Windows.AI.MachineLearning;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Themis.Core.Interfaces;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;
using Themis.TestSupport;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace Themis.Tests.WinML.Integration;

[TestClass]
[DoNotParallelize]
public sealed class EmailStateOnnxGpuPerformanceTests
{
    private const int WarmInferenceCount = 10;
    private const int MemorySampleLimit = 50;
    private const int IterationLogLimit = 100;
    private const double P95Percentile = 0.95;
    private const double BytesPerMegabyte = 1024d * 1024d;
    private const string DirectMlExecutionProviderName = "DmlExecutionProvider";
    private static readonly string[] Options = ["phishing", "legitimate", "marketing", "spam"];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(100, DisplayName = "Randomized choice order GPU benchmark - 100 iterations")]
    [DataRow(1000, DisplayName = "Randomized choice order GPU benchmark - 1000 iterations")]
    [TestCategory("GpuPerformance")]
    [TestCategory("WinMLIntegration")]
    public Task InferAsync_WhenWindowsMlGpuIsRequired_ReportsChoiceOrderPerformance(int iterations) =>
        RunGpuPerformanceAsync(requiredProviderName: null, iterations);

    [TestMethod]
    [DataRow(100, DisplayName = "Randomized choice order DirectML benchmark - 100 iterations")]
    [DataRow(1000, DisplayName = "Randomized choice order DirectML benchmark - 1000 iterations")]
    [TestCategory("GpuPerformance")]
    [TestCategory("DirectMLIntegration")]
    public Task InferAsync_WhenDirectMlIsRequired_ReportsChoiceOrderPerformance(int iterations) =>
        RunGpuPerformanceAsync(DirectMlExecutionProviderName, iterations);

    private async Task RunGpuPerformanceAsync(string? requiredProviderName, int iterations)
    {
        Assert.IsGreaterThan(0, iterations);
        var providerSetupStopwatch = Stopwatch.StartNew();
        string[] gpuProviderNames;
        try
        {
            await ExecutionProviderCatalog.GetDefault().EnsureAndRegisterCertifiedAsync();
            providerSetupStopwatch.Stop();
            gpuProviderNames = OrtEnv.Instance().GetEpDevices()
                .Where(static device => device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
                .Select(static device => device.EpName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(providerName => requiredProviderName is null ||
                    providerName.Equals(requiredProviderName, StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }
        catch (Exception exception)
        {
            TestContext.WriteLine(exception.ToString());
            Assert.Fail($"GPU execution-provider setup failed: {exception.Message}");
            throw;
        }

        if (gpuProviderNames.Length == 0)
        {
            var requirement = requiredProviderName is null
                ? "Windows ML did not register a GPU execution provider on this machine."
                : $"Windows ML did not register the {requiredProviderName} GPU execution provider on this machine.";
            Assert.Inconclusive(requirement);
            return;
        }

        using var process = Process.GetCurrentProcess();
        var beforeModelLoad = MemorySnapshot.Capture(process);
        var modelPreparationStopwatch = Stopwatch.StartNew();
        var bundlePath = await LayaIntegrationModelBundles.EnsureBundleAsync(
            LayaIntegrationModelVariant.Default);
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        modelPreparationStopwatch.Stop();
        var afterProviderLoad = MemorySnapshot.Capture(process);
        var services = new ServiceCollection();
        services.AddThemisWinML(new InferenceRuntimeConfiguration
        {
            ExecutionPreference = InferenceExecutionPreference.RequireGpu
        });
        using var serviceProvider = services.BuildServiceProvider();
        using var inferenceProvider = new OnnxDecisionInferenceProvider(
            bundle,
            new RunOptions(),
            serviceProvider.GetRequiredService<IInferenceRuntimeInitializer>());
        var modelId = bundle.Manifest.ModelId;
        var warmupRequest = CreateChoiceRequest(Options);
        var warmupStopwatch = Stopwatch.StartNew();
        for (var index = 0; index < WarmInferenceCount; index++)
        {
            var response = await inferenceProvider.InferAsync(warmupRequest, modelId);
            AssertChoiceAnswer(response.Answers["risk"]);
        }

        warmupStopwatch.Stop();
        var baseline = MemorySnapshot.Capture(process);
        WriteMemoryPhase("before_model_load", beforeModelLoad);
        WriteMemoryPhase("after_provider_load", afterProviderLoad);
        WriteMemoryPhase("after_warmup_baseline", baseline);

        var memorySampleInterval = Math.Max(1, iterations / MemorySampleLimit);
        var iterationLogInterval = Math.Max(1, iterations / IterationLogLimit);
        TestContext.WriteLine(FormattableString.Invariant(
            $"iterations={iterations},seed=1729,model={modelId},memory_sample_interval={memorySampleInterval},iteration_log_interval={iterationLogInterval}"));
        TestContext.WriteLine(
            "iteration,usage_latency_ms,wall_latency_ms,selected_choice,selected_probability,option_order");

        var random = new Random(1729);
        var countsByPosition = new int[Options.Length, Options.Length];
        var selectedByPosition = new int[Options.Length, Options.Length];
        var probabilitySumsByPosition = new double[Options.Length, Options.Length];
        var usageLatencies = new double[iterations];
        var wallLatencies = new double[iterations];
        var memorySamples = new List<MemorySample>
        {
            new("before_model_load", beforeModelLoad),
            new("after_provider_load", afterProviderLoad),
            new("after_warmup", baseline)
        };
        var measuredStopwatch = Stopwatch.StartNew();
        double totalUsageLatency = 0;
        double totalWallLatency = 0;

        for (var iteration = 0; iteration < iterations; iteration++)
        {
            var orderedOptions = Options.ToArray();
            Shuffle(orderedOptions, random);
            var stopwatch = Stopwatch.StartNew();
            var response = await inferenceProvider.InferAsync(
                CreateChoiceRequest(orderedOptions),
                modelId);
            stopwatch.Stop();

            var answer = AssertChoiceAnswer(response.Answers["risk"]);
            var wallLatency = stopwatch.Elapsed.TotalMilliseconds;
            var usageLatency = response.Usage.LatencyMilliseconds;
            usageLatencies[iteration] = usageLatency;
            wallLatencies[iteration] = wallLatency;
            totalUsageLatency += usageLatency;
            totalWallLatency += wallLatency;
            for (var position = 0; position < orderedOptions.Length; position++)
            {
                var optionIndex = Array.IndexOf(Options, orderedOptions[position]);
                var probability = answer.Probabilities[orderedOptions[position]];
                countsByPosition[position, optionIndex]++;
                probabilitySumsByPosition[position, optionIndex] += probability;
                if (answer.Choice == orderedOptions[position])
                    selectedByPosition[position, optionIndex]++;
            }

            var completedIterations = iteration + 1;
            if (completedIterations % memorySampleInterval == 0 || completedIterations == iterations)
            {
                memorySamples.Add(new(
                    completedIterations.ToString(CultureInfo.InvariantCulture),
                    MemorySnapshot.Capture(process)));
            }

            if (completedIterations % iterationLogInterval == 0 || completedIterations == iterations)
            {
                TestContext.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0},{1:F3},{2:F3},{3},{4:F6},{5}",
                    completedIterations,
                    usageLatency,
                    wallLatency,
                    answer.Choice,
                    answer.Probabilities[answer.Choice],
                    string.Join(">", orderedOptions)));
            }
        }

        measuredStopwatch.Stop();
        var sortedUsageLatencies = usageLatencies.Order().ToArray();
        var sortedWallLatencies = wallLatencies.Order().ToArray();
        TestContext.WriteLine(FormattableString.Invariant(
            $"model={modelId},required_provider={requiredProviderName ?? "any-gpu"},available_gpu_providers={string.Join(",", gpuProviderNames)}"));
        TestContext.WriteLine(FormattableString.Invariant(
            $"provider_setup_ms={providerSetupStopwatch.Elapsed.TotalMilliseconds:F3},model_prepare_ms={modelPreparationStopwatch.Elapsed.TotalMilliseconds:F3},warmup_count={WarmInferenceCount},warmup_total_ms={warmupStopwatch.Elapsed.TotalMilliseconds:F3},measured_total_ms={measuredStopwatch.Elapsed.TotalMilliseconds:F3}"));
        TestContext.WriteLine(FormattableString.Invariant(
            $"mean_usage_latency_ms={totalUsageLatency / iterations:F3},mean_wall_latency_ms={totalWallLatency / iterations:F3}"));
        TestContext.WriteLine(FormattableString.Invariant(
            $"usage_latency_ms_min={sortedUsageLatencies[0]:F3},p95={Percentile(sortedUsageLatencies):F3},max={sortedUsageLatencies[^1]:F3}"));
        TestContext.WriteLine(FormattableString.Invariant(
            $"wall_latency_ms_min={sortedWallLatencies[0]:F3},p95={Percentile(sortedWallLatencies):F3},max={sortedWallLatencies[^1]:F3}"));
        WriteMemorySummary(baseline, memorySamples, iterations);
        TestContext.WriteLine("position,option,appearances,selected,selection_rate,mean_probability");
        for (var position = 0; position < Options.Length; position++)
        {
            for (var optionIndex = 0; optionIndex < Options.Length; optionIndex++)
            {
                var count = countsByPosition[position, optionIndex];
                if (count == 0)
                    continue;

                TestContext.WriteLine(FormattableString.Invariant(
                    $"{position + 1},{Options[optionIndex]},{count},{selectedByPosition[position, optionIndex]},{(double)selectedByPosition[position, optionIndex] / count:F4},{probabilitySumsByPosition[position, optionIndex] / count:F6}"));
            }
        }
    }

    private void WriteMemoryPhase(string phase, MemorySnapshot snapshot) =>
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
        MemorySnapshot baseline,
        IReadOnlyList<MemorySample> samples,
        int iterations)
    {
        var final = samples[^1].Snapshot;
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
            ToMegabytes(samples.Max(static sample => sample.Snapshot.ManagedHeapBytes)),
            ToMegabytes(samples.Max(static sample => sample.Snapshot.WorkingSetBytes)),
            ToMegabytes(samples.Max(static sample => sample.Snapshot.PrivateBytes))));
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

    private static ChoiceAnswer AssertChoiceAnswer(DecisionAnswer answer)
    {
        Assert.IsInstanceOfType<ChoiceAnswer>(answer);
        return (ChoiceAnswer)answer;
    }

    private static DecisionRequest CreateChoiceRequest(IEnumerable<string> orderedOptions) =>
        new(
            JsonSerializer.SerializeToElement(new
            {
                subject = "Account security review",
                body = "Please confirm your account password using the link below.",
                from = "security@example.test",
                to = new[] { "reader@example.test" },
                isRead = true
            }),
            "Classify the email's request.",
            new Dictionary<string, QuestionDefinition>
            {
                ["risk"] = new(
                    QuestionType.Choice,
                    "Is this message phishing or legitimate?",
                    JsonSerializer.SerializeToElement(
                        orderedOptions.ToDictionary(option => option, option => option)))
            });

    private static double Percentile(IReadOnlyList<double> sortedSamples)
    {
        var index = (int)Math.Ceiling(sortedSamples.Count * P95Percentile) - 1;
        return sortedSamples[index];
    }

    private static double ToMegabytes(long bytes) => bytes / BytesPerMegabyte;

    private static void Shuffle<T>(T[] items, Random random)
    {
        for (var index = items.Length - 1; index > 0; index--)
        {
            var swapIndex = random.Next(index + 1);
            (items[index], items[swapIndex]) = (items[swapIndex], items[index]);
        }
    }

    private readonly record struct MemorySample(string Label, MemorySnapshot Snapshot);

    private readonly record struct MemorySnapshot(
        long ManagedHeapBytes,
        long WorkingSetBytes,
        long PrivateBytes,
        long TotalAllocatedBytes,
        int Gen0Collections,
        int Gen1Collections,
        int Gen2Collections)
    {
        public static MemorySnapshot Capture(Process process) =>
            new(
                GC.GetTotalMemory(forceFullCollection: false),
                process.WorkingSet64,
                process.PrivateMemorySize64,
                GC.GetTotalAllocatedBytes(),
                GC.CollectionCount(0),
                GC.CollectionCount(1),
                GC.CollectionCount(2));
    }
}
