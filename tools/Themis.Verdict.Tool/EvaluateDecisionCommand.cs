using System.Globalization;
using System.Text.Json;
using Microsoft.ML.OnnxRuntime;
using Themis.Evaluation;
using Themis.Inference.Artifacts;
using Themis.Inference.Providers;

namespace Themis.Verdict.Tool;

/// <summary>Evaluates a local ONNX decision bundle against confirmed JSONL cases.</summary>
internal sealed class EvaluateDecisionCommand : IVerdictCommand
{
    /// <inheritdoc />
    public string Group => "evaluate";

    /// <inheritdoc />
    public string Name => "decision";

    /// <inheritdoc />
    public string Description => "Compare decision answers with confirmed outcomes.";

    /// <inheritdoc />
    public string Usage =>
        "decision --bundle <directory> --dataset <jsonl> [--model <id>] [--threshold <0..1>] [--report <json-path>]";

    /// <inheritdoc />
    public async Task<int> ExecuteAsync(string[] args, CancellationToken cancellationToken)
    {
        var options = VerdictCommandOptions.Parse(
            args,
            "bundle",
            "dataset",
            "model",
            "threshold",
            "report");
        var bundle = new InferenceArtifactBundleLoader().Load(Path.GetFullPath(options.Required("bundle")));
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var model = options.Get("model") ?? provider.ModelId;
        var threshold = ParseThreshold(options.Get("threshold"));
        var cases = new List<DecisionEvaluationCase>();
        using (var reader = File.OpenText(Path.GetFullPath(options.Required("dataset"))))
        {
            await foreach (var evaluationCase in DecisionEvaluationJsonl
                .ReadAsync(reader, cancellationToken)
                .ConfigureAwait(false))
            {
                cases.Add(evaluationCase);
            }
        }

        var report = await new DecisionEvaluationRunner()
            .EvaluateAsync(cases, provider, model, threshold, cancellationToken)
            .ConfigureAwait(false);
        var reportJson = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        var reportPath = options.Get("report");
        if (reportPath is null)
        {
            Console.WriteLine(FormatSummary(report));
            Console.WriteLine(reportJson);
        }
        else
        {
            var fullReportPath = Path.GetFullPath(reportPath);
            var reportDirectory = Path.GetDirectoryName(fullReportPath)
                ?? throw new ArgumentException("Option '--report' must identify a file path.");
            Directory.CreateDirectory(reportDirectory);
            await File.WriteAllTextAsync(fullReportPath, reportJson, cancellationToken).ConfigureAwait(false);
            Console.WriteLine(FormatSummary(report));
            Console.WriteLine($"Machine-readable report written to '{fullReportPath}'.");
        }

        return 0;
    }

    private static double ParseThreshold(string? text)
    {
        if (text is null)
            return 0.5;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var threshold) ||
            !double.IsFinite(threshold) ||
            threshold is < 0 or > 1)
        {
            throw new ArgumentException("Option '--threshold' must be a finite number between 0 and 1.");
        }

        return threshold;
    }

    private static string FormatSummary(DecisionEvaluationReport report)
    {
        var lines = new List<string>
        {
            $"Evaluated {report.CaseCount} cases with {report.Provider}/{report.Model}; {report.FailureCount} failures, coverage {report.Coverage:P1}.",
            $"Latency p50/p95: {report.P50LatencyMilliseconds:F1}/{report.P95LatencyMilliseconds:F1} ms; throughput {report.ThroughputPerSecond:F2} cases/s."
        };
        lines.AddRange(report.Questions.Select(static question =>
            $"{question.QuestionId} ({question.AnswerKind}): accuracy {question.Accuracy:P1}, Brier {question.BrierScore?.ToString("F4", CultureInfo.InvariantCulture) ?? "n/a"}, ECE {question.ExpectedCalibrationError?.ToString("F4", CultureInfo.InvariantCulture) ?? "n/a"}."));
        return string.Join(Environment.NewLine, lines);
    }
}
