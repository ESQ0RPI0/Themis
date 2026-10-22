using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.ML.OnnxRuntime;
using Themis.Common;
using Themis.Common.Requests;
using Themis.Core.Packing;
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
            "allow-download");
        var (format, isGguf) = ResolveFormat(options.Get(
            "format",
            Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey));
        var modelRoot = ResolveModelRoot(isGguf);
        var source = options.Get("source") ??
                     (isGguf
                         ? RlcdGgufModelPacker.DefaultRepository
                         : throw new ArgumentException("Missing required option '--source'."));
        var defaultRevision = isGguf
            ? RlcdGgufModelPacker.DefaultRevision
            : "main";
        var request = new ModelPackRequest
        {
            Source = source,
            OutputDirectory = ModelArtifactPath.ResolveUnderRoot(
                options.Required("output"),
                modelRoot,
                isGguf ? RlcdGgufModelPacker.ModelPathEnvironmentVariable : "THEMIS_MODEL_PATH"),
            ModelRootDirectory = modelRoot,
            ModelFile = options.Get(
                "model-file",
                isGguf
                    ? RlcdGgufModelPacker.DefaultModelFile
                    : "laya.onnx"),
            TokenizerFile = options.Get("tokenizer-file", "tokenizer.json"),
            ConfigFile = options.Get(
                "config-file",
                isGguf
                    ? RlcdGgufModelPacker.DefaultConfigFile
                    : "laya_config.json"),
            ExternalDataFiles = options.GetMany("external-data-file").ToArray(),
            Revision = options.Get("revision", defaultRevision),
            SequenceLength = options.GetInt("sequence-length", 512),
            MaxOptions = options.GetInt("max-options", 32),
            AllowDownload = options.GetBool("allow-download", false)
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

    internal static (string Format, bool IsGguf) ResolveFormat(string format)
    {
#pragma warning disable CS0618 // Continue accepting the legacy format identifiers in the CLI.
        var isGguf =
            string.Equals(
                format,
                GgufModelPackerServiceCollectionExtensions.RlcdGgufFormatKey,
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                format,
                GgufModelPackerServiceCollectionExtensions.LayaGgufFormatKey,
                StringComparison.OrdinalIgnoreCase);
        var isOnnx =
            string.Equals(
                format,
                Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.RlcdOnnxFormatKey,
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                format,
                Themis.Inference.Extensions.ModelPackerServiceCollectionExtensions.LayaOnnxFormatKey,
                StringComparison.OrdinalIgnoreCase);
#pragma warning restore CS0618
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
              Environment.GetEnvironmentVariable("THEMIS_LAYA_GGUF_MODEL_PATH") ??
              Path.Combine(
                  Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                  "Rldc",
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
          quick-test [--bundle <directory>] [--scenario decision,engine,maf|all]
                     [--device cpu|gpu|both] [--chat-model <name>]
                     [--ollama-endpoint <URL>]
          pack --output <directory> [--source <URL, owner/name, or local directory>]
               [--format rlcd-onnx|rlcd-gguf|laya-onnx|laya-gguf] [--allow-download true]
               [--model-file <file>] [--tokenizer-file <file>] [--config-file <file>]
               [--revision <revision>]
               [--external-data-file <file>] [--sequence-length 512] [--max-options 32]
          validate --bundle <directory> [--format rlcd-onnx|rlcd-gguf|laya-onnx|laya-gguf]

        Set THEMIS_MODEL_PATH to an absolute model-data directory before packing,
        validating, or running ONNX quick tests. GPU quick tests require the
        Windows-targeted ModelTools framework and a registered Windows ML GPU.
        """);
}
