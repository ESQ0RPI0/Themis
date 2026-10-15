using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.ML.OnnxRuntime;
using Themis;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Attributes;
using Themis.Common.Interfaces;
using Themis.Common.Requests;
using Themis.Common.Responses;
using Themis.Core;
using Themis.Core.Interfaces;
using Themis.Engine.Extensions;
using Themis.Engine.Interfaces;
using Themis.Engine.Mapping;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Providers;
using Themis.Maf;
using Themis.Maf.Extensions;
using System.Text.Json;
using MafChatMessage = Microsoft.Extensions.AI.ChatMessage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
#if WINDOWS
using Microsoft.Windows.AI.MachineLearning;
#endif

/// <summary>Runs the CLI's typed-decision, Engine, and MAF smoke checks.</summary>
internal static class QuickTestRunner
{
    private const string MappingKey = "model-tools-quick-test";
    private static readonly string[] ScoreCriteria = ["weak", "strong"];
    private static readonly IJsonWrapper _jsonWrapper = new JsonWrapper();

    /// <summary>Runs the selected quick-test scenarios.</summary>
    /// <param name="args">Options selecting the bundle, scenarios, and providers.</param>
    /// <param name="logger">Optional logger for quick-test progress and failures.</param>
    /// <param name="cancellationToken">Token used to cancel the checks.</param>
    /// <returns>Zero when checks pass, one for failure, or two when checks are skipped.</returns>
    internal static async Task<int> RunAsync(
        string[] args,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        logger ??= NullLogger.Instance;
        cancellationToken.ThrowIfCancellationRequested();
        if (args.Length == 0 || args is ["--help"] or ["-h"])
        {
            PrintUsage();
            return 0;
        }

        var options = CommandLine.Parse(args);
        options.ValidateAllowedOptions("bundle", "scenario", "device", "chat-model", "ollama-endpoint");

        var scenarios = ParseScenarios(options.Get("scenario", "decision,engine"));
        var device = ParseDevice(options.Get("device", "cpu"));
        if (logger.IsEnabled(LogLevel.Debug))
            logger.LogDebug(
                "Running quick-test scenarios {Scenarios} with device selection {Device}",
                string.Join(",", scenarios),
                device);
        var bundlePath = scenarios.Any(static scenario => scenario is "decision" or "engine")
            ? ModelArtifactPath.ResolveUnderRoot(
                options.Required("bundle"),
                Environment.GetEnvironmentVariable("THEMIS_MODEL_PATH"),
                "THEMIS_MODEL_PATH")
            : null;
        var chatModel = options.Get("chat-model");
        if (scenarios.Contains("maf") && string.IsNullOrWhiteSpace(chatModel))
        {
            if (Console.IsInputRedirected)
                throw new ArgumentException("MAF quick tests require '--chat-model <name>' for the configured Ollama server.");

            chatModel = await PromptRequiredAsync("Ollama model name", cancellationToken)
                .ConfigureAwait(false);
        }

        var ollamaEndpoint = ParseOllamaEndpoint(
            options.Get("ollama-endpoint", "http://localhost:11434/"));
        var failures = 0;
        var skipped = 0;

        if (scenarios.Any(static scenario => scenario is "decision" or "engine"))
        {
            var resolvedBundlePath = bundlePath
                ?? throw new InvalidOperationException("A model bundle is required for decision and Engine checks.");
            if (device is "cpu" or "both")
            {
                var result = await RunDecisionScenariosAsync(
                    resolvedBundlePath,
                    scenarios,
                    "CPU",
                    cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                failures += result.Failures;
            }

            if (device is "gpu" or "both")
            {
                var result = await RunGpuDecisionScenariosAsync(
                    resolvedBundlePath,
                    scenarios,
                    cancellationToken)
                    .ConfigureAwait(false);
                failures += result.Failures;
                skipped += result.Skipped;
            }
        }

        if (scenarios.Contains("maf"))
        {
            var mafModel = chatModel
                ?? throw new InvalidOperationException("An Ollama model name is required for the MAF quick test.");
            if (await RunMafScenarioAsync(mafModel, ollamaEndpoint, cancellationToken).ConfigureAwait(false))
                Console.WriteLine("[PASS] MAF chat; accelerator selection is controlled by the configured Ollama provider.");
            else
                failures++;
        }

        Console.WriteLine(
            failures == 0 && skipped == 0
                ? "Quick test complete: all requested checks passed."
                : $"Quick test complete: {failures} failed, {skipped} skipped.");
        var exitCode = failures > 0 ? 1 : skipped > 0 ? 2 : 0;
        if (failures > 0)
            logger.LogError(
                "Quick test completed with {FailureCount} failures and {SkippedCount} skipped checks",
                failures,
                skipped);
        else if (skipped > 0)
            logger.LogWarning("Quick test completed with {SkippedCount} skipped checks", skipped);
        else
            logger.LogInformation("Quick test completed successfully");
        return exitCode;
    }

    /// <summary>Runs a guided quick test using interactive prompts.</summary>
    /// <param name="logger">Optional logger for quick-test progress and failures.</param>
    /// <param name="cancellationToken">Token used to cancel prompts and checks.</param>
    /// <returns>The selected quick-test command's exit code.</returns>
    internal static async Task<int> RunInteractiveAsync(
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        logger ??= NullLogger.Instance;
        cancellationToken.ThrowIfCancellationRequested();
        if (Console.IsInputRedirected)
        {
            PrintUsage();
            return 2;
        }

        Console.WriteLine("Themis quick test");
        Console.WriteLine("Use a prepared ONNX bundle; set THEMIS_MODEL_PATH to its parent model-data directory.");
        var bundlePath = await PromptRequiredAsync(
            "Bundle directory (contains manifest.json)",
            cancellationToken).ConfigureAwait(false);
        var device = await PromptChoiceAsync(
            "Decision backend",
            ["cpu", "gpu", "both"],
            "cpu",
            cancellationToken).ConfigureAwait(false);
        var includeMaf = await PromptChoiceAsync(
            "Also test MAF through local Ollama? [y/n]",
            ["y", "n"],
            "n",
            cancellationToken).ConfigureAwait(false) == "y";

        var arguments = new List<string>
        {
            "--bundle", bundlePath,
            "--scenario", includeMaf ? "all" : "decision,engine",
            "--device", device
        };
        if (includeMaf)
        {
            arguments.Add("--chat-model");
            arguments.Add(await PromptRequiredAsync("Ollama model name", cancellationToken)
                .ConfigureAwait(false));
            var endpoint = await PromptAsync(
                "Ollama endpoint",
                "http://localhost:11434/",
                cancellationToken).ConfigureAwait(false);
            arguments.Add("--ollama-endpoint");
            arguments.Add(endpoint);
        }

        return await RunAsync(arguments.ToArray(), logger, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<RunResult> RunDecisionScenariosAsync(
        string bundlePath,
        HashSet<string> scenarios,
        string deviceName,
        IInferenceRuntimeInitializer? runtimeInitializer = null,
        string? profilePath = null,
        IReadOnlyCollection<string>? gpuProviders = null,
        CancellationToken cancellationToken = default)
    {
        InferenceArtifactBundle? bundle = null;
        OnnxDecisionInferenceProvider? inferenceProvider = null;
        var failures = 0;
        var successfulChecks = 0;

        try
        {
            bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
            var modelId = bundle.Manifest.ModelId;
            var activeProvider = runtimeInitializer is null
                ? new OnnxDecisionInferenceProvider(bundle, new RunOptions())
                : new OnnxDecisionInferenceProvider(bundle, new RunOptions(), runtimeInitializer);
            inferenceProvider = activeProvider;
            bundle = null;

            if (scenarios.Contains("decision"))
            {
                var passed = await RunStepAsync(
                    $"{deviceName} themis",
                    async () =>
                    {
                        var response = await activeProvider.InferAsync(
                            CreateTypedDecisionRequest(modelId),
                            modelId,
                            cancellationToken).ConfigureAwait(false);
                        ValidateTypedDecisionResponse(response);
                    },
                    cancellationToken).ConfigureAwait(false);
                successfulChecks += passed ? 1 : 0;
                failures += passed ? 0 : 1;
            }

            if (scenarios.Contains("engine"))
            {
                var passed = await RunStepAsync(
                    $"{deviceName} Engine mapping",
                    () => RunEngineScenarioAsync(activeProvider, modelId, cancellationToken),
                    cancellationToken).ConfigureAwait(false);
                successfulChecks += passed ? 1 : 0;
                failures += passed ? 0 : 1;
            }
        }
        catch (Exception exception) when (IsExpectedFailure(exception))
        {
            Console.Error.WriteLine($"[FAIL] {deviceName} setup: {exception.Message}");
            failures++;
        }
        finally
        {
            inferenceProvider?.Dispose();
            bundle?.Dispose();
        }

        if (profilePath is not null && successfulChecks > 0)
        {
            var verifiedProviders = VerifyGpuProfile(profilePath, gpuProviders ?? []);
            Console.WriteLine($"[PASS] GPU execution confirmed by ONNX Runtime profile: {string.Join(", ", verifiedProviders)}.");
        }

        return new RunResult(failures, 0);
    }

    private static async Task<RunResult> RunGpuDecisionScenariosAsync(
        string bundlePath,
        HashSet<string> scenarios,
        CancellationToken cancellationToken)
    {
#if WINDOWS
        var profileDirectory = Path.Combine(
            Path.GetTempPath(),
            $"themis-modeltools-gpu-{Guid.NewGuid():N}");
        Directory.CreateDirectory(profileDirectory);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await ExecutionProviderCatalog.GetDefault().EnsureAndRegisterCertifiedAsync();
            cancellationToken.ThrowIfCancellationRequested();
            var gpuProviders = OrtEnv.Instance().GetEpDevices()
                .Where(static device => device.HardwareDevice.Type is OrtHardwareDeviceType.GPU)
                .Select(static device => device.EpName)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (gpuProviders.Length == 0)
            {
                Console.WriteLine("[SKIP] Windows ML did not register a GPU execution provider on this machine.");
                return new RunResult(0, 1);
            }

            var profilePath = Path.Combine(profileDirectory, "themis-modeltools-gpu");
            var registrations = new ServiceCollection();
            registrations.AddThemisWinML(new InferenceRuntimeConfiguration
            {
                ExecutionPreference = InferenceExecutionPreference.RequireGpu,
                ProfileFilePrefix = profilePath
            });
            using var runtimeServices = registrations.BuildServiceProvider();
            var initializer = runtimeServices.GetRequiredService<IInferenceRuntimeInitializer>();

            var result = await RunDecisionScenariosAsync(
                bundlePath,
                scenarios,
                "GPU",
                initializer,
                profilePath,
                gpuProviders,
                cancellationToken).ConfigureAwait(false);
            return result;
        }
        catch (Exception exception) when (IsExpectedFailure(exception))
        {
            Console.Error.WriteLine($"[FAIL] GPU setup or execution: {exception.Message}");
            return new RunResult(1, 0);
        }
        finally
        {
            Directory.Delete(profileDirectory, recursive: true);
        }
#else
        await Task.CompletedTask.ConfigureAwait(false);
        Console.WriteLine(
            "[SKIP] GPU quick tests require running ModelTools with " +
            "'--framework net10.0-windows10.0.18362.0' on Windows.");
        return new RunResult(0, 1);
#endif
    }

    private static async Task RunEngineScenarioAsync(
        OnnxDecisionInferenceProvider inferenceProvider,
        string modelId,
        CancellationToken cancellationToken)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new ThemisDecisionRouter(
            inferenceProvider,
            new DecisionRouterOptions(DefaultModel: modelId)));
        services.AddThemisEngine();
        using var serviceProvider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true
        });

        serviceProvider.GetRequiredService<IThemisMapper<QuickTestInput>>()
            .CreateMap(MappingKey)
            .ForMember(input => input.Text)
            .Map((_, text, _) => new ThemisMappingContract<QuickTestInput>(
                CreateChoiceRequest(text, modelId),
                "choice"))
            .Complete();

        await using var scope = serviceProvider.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<IThemisHandler>()
            .HandleOneDetailedAsync(
                new QuickTestInput("Engine quick-test state"),
                MappingKey,
                cancellationToken)
            .ConfigureAwait(false);
        if (result.Answers.Count != 1 || result.Answers[0] is not ChoiceAnswer)
            throw new InvalidDataException("Engine quick test did not produce one typed choice answer.");
    }

    private static async Task<bool> RunMafScenarioAsync(
        string model,
        Uri endpoint,
        CancellationToken cancellationToken) =>
        await RunStepAsync(
            "MAF chat",
            async () =>
            {
                var services = new ServiceCollection();
                services.AddThemisMaf(
                    options => options.Model = model,
                    configureServices: registrations => registrations.AddThemisOllama(options =>
                    {
                        options.Endpoint = endpoint;
                        options.DefaultModel = model;
                    }));
                using var serviceProvider = services.BuildServiceProvider();
                var response = await serviceProvider.GetRequiredService<IChatClient>()
                    .GetResponseAsync(
                        [new MafChatMessage(ChatRole.User, "Reply briefly that the Themis quick test is running.")],
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(response.Text))
                    throw new InvalidDataException("MAF chat quick test returned an empty response.");
            },
            cancellationToken).ConfigureAwait(false);

    private static async Task<bool> RunStepAsync(
        string name,
        Func<Task> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await operation().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            Console.WriteLine($"[PASS] {name}.");
            return true;
        }
        catch (Exception exception) when (IsExpectedFailure(exception))
        {
            Console.Error.WriteLine($"[FAIL] {name}: {exception.Message}");
            return false;
        }
    }

    private static DecisionRequest CreateTypedDecisionRequest(string modelId) =>
        new(
            JsonElementFactory.Create(_jsonWrapper, new { text = "Themis quick-test state" }),
            "What typed decision does this state represent?",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which option is correct?",
                    JsonElementFactory.Create(_jsonWrapper, new { first = "first", second = "second" })),
                ["score"] = new(
                    QuestionType.Score,
                    "How strong is the evidence?",
                    JsonElementFactory.Create(_jsonWrapper, ScoreCriteria)),
                ["noul"] = new(QuestionType.Noul, "Does the statement hold?", default)
            },
            modelId);

    private static DecisionRequest CreateChoiceRequest(string state, string modelId) =>
        new(
            JsonElementFactory.Create(_jsonWrapper, new { text = state }),
            "Which option best represents this state?",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Select the best answer.",
                    JsonElementFactory.Create(_jsonWrapper, new { first = "first", second = "second" }))
            },
            modelId);

    private static void ValidateTypedDecisionResponse(DecisionResponse response)
    {
        if (response.Answers.Count != 3 ||
            !response.Answers.TryGetValue("choice", out var choice) ||
            choice is not ChoiceAnswer ||
            !response.Answers.TryGetValue("score", out var score) ||
            score is not ScoreAnswer ||
            !response.Answers.TryGetValue("noul", out var noul) ||
            noul is not NoulAnswer)
        {
            throw new InvalidDataException("Typed decision quick test did not produce choice, score, and noul answers.");
        }
    }

    private static string[] VerifyGpuProfile(string profilePrefix, IReadOnlyCollection<string> gpuProviders)
    {
        var profileDirectory = Path.GetDirectoryName(profilePrefix)
            ?? throw new InvalidDataException("The GPU profiling directory could not be resolved.");
        var profilePath = Directory.EnumerateFiles(
                profileDirectory,
                $"{Path.GetFileName(profilePrefix)}*.json")
            .SingleOrDefault()
            ?? throw new InvalidDataException("ONNX Runtime did not produce a GPU execution profile.");
        using var document = JsonDocument.Parse(File.ReadAllText(profilePath));
        var executedProviders = document.RootElement.EnumerateArray()
            .Where(static item => item.TryGetProperty("args", out var arguments) &&
                                  arguments.TryGetProperty("provider", out _))
            .Select(static item => item.GetProperty("args").GetProperty("provider").GetString())
            .Where(static provider => !string.IsNullOrWhiteSpace(provider))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var verifiedProviders = executedProviders
            .OfType<string>()
            .Where(provider => gpuProviders.Contains(provider, StringComparer.OrdinalIgnoreCase))
            .ToArray();
        if (verifiedProviders.Length == 0)
            throw new InvalidDataException(
                $"No registered GPU provider executed model nodes. Profile providers: {string.Join(", ", executedProviders)}.");
        return verifiedProviders;
    }

    private static HashSet<string> ParseScenarios(string value)
    {
        var scenarios = value.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? new HashSet<string>(["decision", "engine", "maf"], StringComparer.OrdinalIgnoreCase)
            : value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (scenarios.Count == 0 || scenarios.Any(static scenario =>
                scenario is not "decision" and not "engine" and not "maf"))
        {
            throw new ArgumentException("Use '--scenario decision,engine,maf' or '--scenario all'.");
        }

        return scenarios;
    }

    private static string ParseDevice(string value)
    {
        if (value.Equals("cpu", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("gpu", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("both", StringComparison.OrdinalIgnoreCase))
        {
            return value.ToLowerInvariant();
        }

        throw new ArgumentException("Option '--device' must be 'cpu', 'gpu', or 'both'.");
    }

    private static Uri ParseOllamaEndpoint(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme is not "http" and not "https" ||
            !string.IsNullOrEmpty(endpoint.Query) ||
            !string.IsNullOrEmpty(endpoint.Fragment))
        {
            throw new ArgumentException("Option '--ollama-endpoint' must be an absolute HTTP or HTTPS base URL.");
        }

        return endpoint;
    }

    private static async Task<string> PromptRequiredAsync(
        string message,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var value = await PromptAsync(message, null, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(value))
                return value;
            Console.WriteLine("A value is required to continue.");
        }
    }

    private static async Task<string> PromptAsync(
        string message,
        string? defaultValue,
        CancellationToken cancellationToken)
    {
        Console.Write(defaultValue is null ? $"{message}: " : $"{message} [{defaultValue}]: ");
        var value = await Console.In.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (value is null)
            throw new OperationCanceledException("Quick test cancelled because interactive input ended.");
        return string.IsNullOrWhiteSpace(value) ? defaultValue ?? string.Empty : value.Trim();
    }

    private static async Task<string> PromptChoiceAsync(
        string message,
        IReadOnlyCollection<string> choices,
        string defaultValue,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            var value = await PromptAsync(
                $"{message} ({string.Join("/", choices)})",
                defaultValue,
                cancellationToken).ConfigureAwait(false);
            if (choices.Contains(value, StringComparer.OrdinalIgnoreCase))
                return value.ToLowerInvariant();
            Console.WriteLine($"Choose one of: {string.Join(", ", choices)}.");
        }
    }

    private static bool IsExpectedFailure(Exception exception) =>
        exception is ArgumentException or
            FormatException or
            InvalidDataException or
            InvalidOperationException or
            IOException or
            HttpRequestException or
            NotSupportedException or
            OnnxRuntimeException;

    private static void PrintUsage() =>
        Console.WriteLine("""
        Quick test usage:
          themis-model-tools quick-test --bundle <directory>
            [--scenario decision,engine,maf|all] [--device cpu|gpu|both]
            [--chat-model <ollama-model>] [--ollama-endpoint <URL>]

        Examples:
          themis-model-tools quick-test --bundle my-model
          themis-model-tools quick-test --bundle my-model --scenario all --device both
            --chat-model qwen2.5:latest

        Set THEMIS_MODEL_PATH to the absolute parent model-data directory.
        MAF uses the configured Ollama server; its accelerator is provider-managed.
        """);

    private sealed record RunResult(int Failures, int Skipped);

    [Mapping]
    private sealed record QuickTestInput([property: Mapping] string Text);
}
