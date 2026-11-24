using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Core.Packing;
using Themis.Evaluation;
using Themis.Inference.Artifacts;
using Themis.Inference.Extensions;
using Themis.Inference.Gguf;
using Themis.Inference.Gguf.Runtime;
using Themis.Inference.Providers;

/// <summary>Dispatches user-facing model preparation, validation, and smoke-test commands.</summary>
internal static class ModelTools
{
    private static readonly string[] ValidationScoreCriteria =
    [
        "routine",
        "soon",
        "urgent",
        "critical",
        "immediate"
    ];

    /// <summary>Runs one ModelTools command and returns its process exit code.</summary>
    /// <param name="args">Command and options passed to the application.</param>
    /// <param name="loggerFactory">Optional factory for command and quick-test loggers.</param>
    /// <param name="cancellationToken">Token used to cancel the operation.</param>
    /// <returns>Zero for success, one for failure, or a nonzero status for skipped/cancelled work.</returns>
    internal static async Task<int> RunAsync(
        string[] args,
        ILoggerFactory? loggerFactory = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(args);
        var logger = loggerFactory?.CreateLogger(nameof(ModelTools)) ?? NullLogger.Instance;
        var quickTestLogger = loggerFactory?.CreateLogger(nameof(QuickTestRunner)) ?? NullLogger.Instance;
        var command = args.Length == 0 ? "interactive" : args[0].ToLowerInvariant();
        if (logger.IsEnabled(LogLevel.Information))
            logger.LogInformation("Starting ModelTools command {Command}", command);
        try
        {
            int exitCode;
            if (args.Length == 0)
            {
                exitCode = await QuickTestRunner.RunInteractiveAsync(quickTestLogger, cancellationToken)
                    .ConfigureAwait(false);
            }
            else if (args[0] is "--help" or "-h" or "help")
            {
                PrintUsage();
                exitCode = 0;
            }
            else
            {
                exitCode = command switch
                {
                    "pack" => await PackAsync(args[1..], cancellationToken).ConfigureAwait(false),
                    "validate" => await ValidateAsync(args[1..], cancellationToken).ConfigureAwait(false),
                    "evaluate" => await EvaluateAsync(args[1..], cancellationToken).ConfigureAwait(false),
                    "quick-test" or "smoke" => args.Length == 1
                        ? await QuickTestRunner.RunInteractiveAsync(quickTestLogger, cancellationToken)
                            .ConfigureAwait(false)
                        : await QuickTestRunner.RunAsync(args[1..], quickTestLogger, cancellationToken)
                            .ConfigureAwait(false),
                    _ => UnknownCommand()
                };
            }

            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation(
                    "Completed ModelTools command {Command} with exit code {ExitCode}",
                    command,
                    exitCode);
            return exitCode;
        }
        catch (OperationCanceledException exception)
        {
            if (logger.IsEnabled(LogLevel.Information))
                logger.LogInformation(exception, "ModelTools command {Command} was canceled", command);
            Console.Error.WriteLine("Operation cancelled.");
            return 130;
        }
        catch (Exception exception) when (exception is
            ArgumentException or
            FormatException or
            InvalidDataException or
            InvalidOperationException or
            IOException or
            HttpRequestException or
            NotSupportedException or
            OnnxRuntimeException)
        {
            logger.LogError(exception, "ModelTools command {Command} failed", command);
            Console.Error.WriteLine($"Error: {exception.Message}");
            return 1;
        }
    }

    private static async Task<int> PackAsync(string[] args, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = CommandLine.Parse(args);
        options.ValidateAllowedOptions(
            "source",
            "output",
            "format",
            "model-file",
            "tokenizer-file",
            "config-file",
            "external-data-file",
            "revision",
            "sequence-length",
            "max-options",
            "head-file",
            "include-file",
            "exclude-file",
            "include-extension",
            "exclude-extension",
            "allow-download");
        var (format, isGguf) = ResolveFormat(options.Get(
            "format",
            Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey));
        var modelRoot = ResolveModelRoot(isGguf);
        var source = options.Get("source", string.Empty);
        var request = new ModelPackRequest
        {
            Source = source,
            OutputDirectory = ModelArtifactPath.ResolveUnderRoot(
                options.Required("output"),
                modelRoot,
                isGguf ? RlcdGgufModelPacker.ModelPathEnvironmentVariable : "THEMIS_MODEL_PATH"),
            ModelRootDirectory = modelRoot,
            ModelFile = options.Get("model-file", string.Empty),
            HeadFile = options.Get("head-file"),
            TokenizerFile = options.Get("tokenizer-file", "tokenizer.json"),
            ConfigFile = options.Get("config-file", string.Empty),
            ExternalDataFiles = options.GetMany("external-data-file").ToArray(),
            Revision = options.Get("revision", string.Empty),
            SequenceLength = options.GetOptionalInt("sequence-length"),
            MaxOptions = options.GetOptionalInt("max-options"),
            AllowDownload = options.GetBool("allow-download", false),
            IncludeFileNames = options.GetMany("include-file").ToArray(),
            ExcludeFileNames = options.GetMany("exclude-file").ToArray(),
            IncludeExtensions = options.GetMany("include-extension").ToArray(),
            ExcludeExtensions = options.GetMany("exclude-extension").ToArray()
        };
        var registrations = new ServiceCollection()
            .AddThemisOnnxModelPackers();
        GgufModelPackerServiceCollectionExtensions.AddThemisRlcdGgufModelPacker(registrations);
        if (request.AllowDownload)
            registrations.AddThemisHuggingFaceModelDownloader();
        using var services = registrations.BuildServiceProvider();
        await services.GetRequiredService<IModelPackerRegistry>()
            .Get(format)
            .PackAsync(request, cancellationToken)
            .ConfigureAwait(false);
        Console.WriteLine($"Packed {format} bundle '{request.OutputDirectory}'.");
        return 0;
    }

    private static async Task<int> ValidateAsync(string[] args, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = CommandLine.Parse(args);
        options.ValidateAllowedOptions("format", "bundle");
        var (format, isGguf) = ResolveFormat(options.Get(
            "format",
            Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey));
        var modelRoot = ResolveModelRoot(isGguf);

        var bundlePath = ModelArtifactPath.ResolveUnderRoot(
            options.Required("bundle"),
            modelRoot,
            isGguf ? RlcdGgufModelPacker.ModelPathEnvironmentVariable : "THEMIS_MODEL_PATH");

        if (isGguf)
        {
            using var ggufBundle = RlcdGgufBundle.Load(bundlePath);
            Console.WriteLine(
                $"Validated RLCD GGUF bundle '{ggufBundle.Manifest.ModelId}' and its declared artifacts.");
            return 0;
        }

        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());

        var jsonWrapper = new JsonWrapper();
        var request = new DecisionRequest(
            JsonElementFactory.Create(jsonWrapper, new
            {
                customer = "Mina",
                issue = "duplicate charge on invoice 4411"
            }),
            "How should the support team resolve Mina's duplicate charge?",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which team should own the follow-up?",
                    JsonElementFactory.Create(jsonWrapper, new
                    {
                        billing = "payment corrections and refunds",
                        account_support = "account access and profile changes",
                        technical_support = "product defects and outages",
                        customer_care = "customer follow-up and retention"
                    })),
                ["score"] = new(
                    QuestionType.Score,
                    "How urgently should the team respond?",
                    JsonElementFactory.Create(jsonWrapper, ValidationScoreCriteria)),
                ["noul"] = new(QuestionType.Noul, "Does the statement hold?", default)
            });

        var response = await provider.InferAsync(request, bundle.Manifest.ModelId, cancellationToken)
            .ConfigureAwait(false);
        if (response.Answers.Count != 3)
            throw new InvalidDataException("Validation fixture did not produce all three typed answers.");
        Console.WriteLine($"Validated ONNX bundle '{bundle.Manifest.ModelId}' and ran three themis.");
        return 0;
    }

    private static async Task<int> EvaluateAsync(string[] args, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var options = CommandLine.Parse(args);
        options.ValidateAllowedOptions("bundle", "dataset", "model", "threshold", "report");
        var bundlePath = ModelArtifactPath.ResolveUnderRoot(
            options.Required("bundle"),
            ResolveModelRoot(isGguf: false),
            "THEMIS_MODEL_PATH");
        var bundle = new InferenceArtifactBundleLoader().Load(bundlePath);
        var model = options.Get("model", bundle.Manifest.ModelId);
        var thresholdText = options.Get("threshold", "0.5");
        if (!double.TryParse(
            thresholdText,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var threshold))
            throw new ArgumentException("Option '--threshold' must be a number between 0 and 1.");

        var evaluationCases = new List<DecisionEvaluationCase>();
        using (var reader = File.OpenText(options.Required("dataset")))
        {
            await foreach (var evaluationCase in DecisionEvaluationJsonl.ReadAsync(reader, cancellationToken)
                .ConfigureAwait(false))
                evaluationCases.Add(evaluationCase);
        }

        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var report = await new DecisionEvaluationRunner()
            .EvaluateAsync(evaluationCases, provider, model, threshold, cancellationToken)
            .ConfigureAwait(false);
        var reportJson = new JsonWrapper().Serialize(report);
        var reportPath = options.Get("report");
        if (reportPath is null)
        {
            Console.Error.WriteLine(FormatEvaluationSummary(report));
            Console.WriteLine(reportJson);
        }
        else
        {
            await File.WriteAllTextAsync(reportPath, reportJson, cancellationToken).ConfigureAwait(false);
            Console.WriteLine(FormatEvaluationSummary(report));
            Console.WriteLine($"Machine-readable report written to '{reportPath}'.");
        }

        return 0;
    }

    private static string FormatEvaluationSummary(DecisionEvaluationReport report)
    {
        var lines = new List<string>
        {
            $"Evaluated {report.CaseCount} cases with {report.Provider}/{report.Model}; {report.FailureCount} failures, coverage {report.Coverage:P1}.",
            $"Latency p50/p95: {report.P50LatencyMilliseconds:F1}/{report.P95LatencyMilliseconds:F1} ms; throughput {report.ThroughputPerSecond:F2} cases/s."
        };
        lines.AddRange(report.Questions.Select(static question =>
            $"{question.QuestionId} ({question.AnswerKind}): accuracy {question.Accuracy:P1}, Brier {question.BrierScore?.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) ?? "n/a"}, ECE {question.ExpectedCalibrationError?.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) ?? "n/a"}."));
        return string.Join(Environment.NewLine, lines);
    }

    internal static (string Format, bool IsGguf) ResolveFormat(string format)
    {
        var isGguf =
            string.Equals(
                format,
                GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey,
                StringComparison.OrdinalIgnoreCase);
        var isOnnx =
            string.Equals(
                format,
                Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey,
                StringComparison.OrdinalIgnoreCase);
        if (!isGguf && !isOnnx)
        {
            throw new ArgumentException($"Unsupported bundle format '{format}'.");
        }

        return (
            isGguf
                ? GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey
                : Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey,
            isGguf);
    }

    private static string? ResolveModelRoot(bool isGguf) =>
        isGguf
            ? Environment.GetEnvironmentVariable(RlcdGgufModelPacker.ModelPathEnvironmentVariable) ??
              Path.Combine(
                  Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                  "Themis",
                  "models",
                  "laya-gguf")
            : Environment.GetEnvironmentVariable("THEMIS_MODEL_PATH");

    private static int UnknownCommand()
    {
        PrintUsage();
        return 2;
    }

    private static void PrintUsage() =>
        Console.WriteLine("""
        Themis ModelTools
          Run without arguments for a guided quick test.

        Commands:
          quick-test [--bundle <directory>] [--scenario decision|all]
                     [--device cpu|gpu|both]
          pack --output <directory> [--source <URL, owner/name, or local directory>]
               [--format rlcd-onnx|rlcd-gguf] [--allow-download true]
               [--model-file <file>] [--tokenizer-file <file>] [--config-file <file>]
               [--revision <revision>]
               [--external-data-file <file>] [--sequence-length 512] [--max-options 32]
          validate --bundle <directory> [--format rlcd-onnx|rlcd-gguf]
          evaluate --bundle <directory> --dataset <jsonl> [--model <id>]
                   [--threshold <0..1>] [--report <json-path>]

        Set THEMIS_MODEL_PATH to an absolute model-data directory before packing,
        validating, evaluating, or running ONNX quick tests. GPU quick tests require the
        Windows-targeted ModelTools framework and a registered Windows ML GPU.
        """);
}
