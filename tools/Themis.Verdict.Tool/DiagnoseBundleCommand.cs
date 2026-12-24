using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Exceptions;
using Themis.Common.Requests;
using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Artifacts;
using Themis.Inference.Providers;

namespace Themis.Verdict.Tool;

/// <summary>Validates an ONNX bundle and exercises its typed decision contract.</summary>
internal sealed class DiagnoseBundleCommand : IVerdictCommand
{
    private static readonly string[] ScoreCriteria = ["weak", "strong"];
    private readonly Func<string, InferenceArtifactBundle> _loadBundle;
    private readonly Func<InferenceArtifactBundle, string, CancellationToken, Task> _runSmokeCheckAsync;

    /// <summary>Creates a bundle diagnostics command using ONNX Runtime.</summary>
    internal DiagnoseBundleCommand()
        : this(
            static path => new InferenceArtifactBundleLoader().Load(path),
            RunSmokeCheckAsync)
    {
    }

    /// <summary>Creates a bundle diagnostics command with replaceable bundle and smoke-check operations.</summary>
    /// <param name="loadBundle">Loads a validated bundle from an absolute path.</param>
    /// <param name="runSmokeCheckAsync">Runs the typed-decision smoke check.</param>
    internal DiagnoseBundleCommand(
        Func<string, InferenceArtifactBundle> loadBundle,
        Func<InferenceArtifactBundle, string, CancellationToken, Task> runSmokeCheckAsync)
    {
        _loadBundle = loadBundle ?? throw new ArgumentNullException(nameof(loadBundle));
        _runSmokeCheckAsync = runSmokeCheckAsync
            ?? throw new ArgumentNullException(nameof(runSmokeCheckAsync));
    }

    /// <inheritdoc />
    public string Group => "diagnose";

    /// <inheritdoc />
    public string Name => "bundle";

    /// <inheritdoc />
    public string Description => "Validate a local ONNX bundle and run a typed-decision smoke check.";

    /// <inheritdoc />
    public string Usage => "bundle --bundle <directory> [--model <id>]";

    /// <inheritdoc />
    public async Task<int> ExecuteAsync(string[] args, CancellationToken cancellationToken)
    {
        var options = VerdictCommandOptions.Parse(args, "bundle", "model");
        cancellationToken.ThrowIfCancellationRequested();
        var bundlePath = Path.GetFullPath(options.Required("bundle"));
        InferenceArtifactBundle bundle;
        try
        {
            bundle = _loadBundle(bundlePath);
        }
        catch (Exception exception) when (IsMissingBundleOrArtifact(exception))
        {
            throw new ThemisConfigurationException(
                $"Bundle diagnostics could not find the bundle or a required artifact at '{bundlePath}'. " +
                "Verify --bundle points to a prepared Themis ONNX bundle, restore or download all " +
                $"manifest-listed artifacts, and retry. {exception.Message}",
                exception);
        }

        string bundleModel;
        string model;
        using (bundle)
        {
            var requestedModel = options.Get("model");
            bundleModel = bundle.Manifest.ModelId;
            if (requestedModel is not null &&
                !requestedModel.Equals(bundleModel, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"Requested model '{requestedModel}' does not match bundle modelId '{bundleModel}'. " +
                    $"Remove --model, use --model '{bundleModel}', or select a bundle for '{requestedModel}'.");
            }

            model = requestedModel ?? bundleModel;
            try
            {
                await _runSmokeCheckAsync(bundle, model, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception exception) when (IsRequiredExecutionProviderUnavailable(exception))
            {
                throw new ThemisConfigurationException(
                    $"The execution provider required to diagnose bundle '{bundlePath}' is unavailable. " +
                    "Install or enable the required ONNX Runtime provider and matching native runtime, verify " +
                    $"that compatible hardware is present, or use a compatible runtime. {exception.Message}",
                    exception);
            }
        }

        Console.WriteLine($"[PASS] ONNX bundle and artifacts loaded for model '{bundleModel}'.");
        Console.WriteLine("[PASS] Inference returned choice, score, and noul answer types.");
        return 0;
    }

    private static async Task RunSmokeCheckAsync(
        InferenceArtifactBundle bundle,
        string model,
        CancellationToken cancellationToken)
    {
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var request = new DecisionRequest(
            JsonSerializer.SerializeToElement(new { text = "Themis diagnostic state" }),
            "What typed decision does this state represent?",
            new Dictionary<string, QuestionDefinition>
            {
                ["choice"] = new(
                    QuestionType.Choice,
                    "Which option is correct?",
                    JsonSerializer.SerializeToElement(new { first = "first", second = "second" })),
                ["score"] = new(
                    QuestionType.Score,
                    "How strong is the evidence?",
                    JsonSerializer.SerializeToElement(ScoreCriteria)),
                ["noul"] = new(QuestionType.Noul, "Does the statement hold?", default)
            },
            model);

        cancellationToken.ThrowIfCancellationRequested();
        var response = await provider.InferAsync(request, model, cancellationToken).ConfigureAwait(false);
        if (!response.Answers.TryGetValue("choice", out var choice) || choice is not ChoiceAnswer ||
            !response.Answers.TryGetValue("score", out var score) || score is not ScoreAnswer ||
            !response.Answers.TryGetValue("noul", out var noul) || noul is not NoulAnswer)
        {
            throw new InvalidDataException(
                "The smoke check did not produce valid choice, score, and noul answers.");
        }
    }

    private static bool IsMissingBundleOrArtifact(Exception exception)
    {
        if (exception is DirectoryNotFoundException or FileNotFoundException)
            return true;

        return exception is InvalidDataException &&
            (exception.Message.Contains("is missing", StringComparison.OrdinalIgnoreCase) ||
             exception.Message.EndsWith("was not found.", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsRequiredExecutionProviderUnavailable(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is OperationCanceledException)
                return false;

            var message = current.Message;
            if (current is ThemisException &&
                (message.Contains("required execution provider", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("execution provider is required", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("no ONNX Runtime device", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("requires an accelerator", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (current is PlatformNotSupportedException &&
                message.Contains("provider", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (current is FileNotFoundException &&
                (message.Contains("execution provider", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("plugin library", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (current is OnnxRuntimeException &&
                message.Contains("execution provider", StringComparison.OrdinalIgnoreCase) &&
                (message.Contains("unavailable", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("not available", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("not found", StringComparison.OrdinalIgnoreCase) ||
                 message.Contains("required", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }
}
