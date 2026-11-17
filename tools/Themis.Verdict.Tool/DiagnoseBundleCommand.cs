using System.Text.Json;
using Themis.Common;
using Themis.Common.Answers;
using Themis.Common.Requests;
using Microsoft.ML.OnnxRuntime;
using Themis.Inference.Artifacts;
using Themis.Inference.Providers;

namespace Themis.Verdict.Tool;

/// <summary>Validates an ONNX bundle and exercises its typed decision contract.</summary>
internal sealed class DiagnoseBundleCommand : IVerdictCommand
{
    private static readonly string[] ScoreCriteria = ["weak", "strong"];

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
        var bundle = new InferenceArtifactBundleLoader().Load(Path.GetFullPath(options.Required("bundle")));
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var model = options.Get("model") ?? provider.ModelId;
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

        Console.WriteLine($"[PASS] ONNX bundle and artifacts loaded for model '{provider.ModelId}'.");
        Console.WriteLine("[PASS] Inference returned choice, score, and noul answer types.");
        return 0;
    }
}
