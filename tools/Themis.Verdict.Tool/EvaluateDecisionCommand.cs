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
        "decision --bundle <directory> --dataset <jsonl> [--model <id>] [--threshold <0..1>] [--report <json-path>] [--min-accuracy <0..1>] [--min-coverage <0..1>] [--max-failures <n>]";

    /// <inheritdoc />
    public async Task<int> ExecuteAsync(string[] args, CancellationToken cancellationToken)
    {
        var options = VerdictCommandOptions.Parse(
            args,
            "bundle",
            "dataset",
            "model",
            "threshold",
            "report",
            "min-accuracy",
            "min-coverage",
            "max-failures");
        var threshold = ParseUnitIntervalOption(options.Get("threshold"), "threshold", defaultValue: 0.5);
        var minAccuracy = ParseOptionalUnitIntervalOption(options.Get("min-accuracy"), "min-accuracy");
        var minCoverage = ParseOptionalUnitIntervalOption(options.Get("min-coverage"), "min-coverage");
        var maxFailures = ParseOptionalNonNegativeIntOption(options.Get("max-failures"), "max-failures");
        var bundle = new InferenceArtifactBundleLoader().Load(Path.GetFullPath(options.Required("bundle")));
        using var provider = new OnnxDecisionInferenceProvider(bundle, new RunOptions());
        var model = options.Get("model") ?? provider.ModelId;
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

        var qualityReport = await new DecisionEvaluationRunner()
            .EvaluateWithQualityAsync(cases, provider, model, threshold, cancellationToken)
            .ConfigureAwait(false);
        var reportJson = JsonSerializer.Serialize(qualityReport, new JsonSerializerOptions { WriteIndented = true });
        var reportPath = options.Get("report");
        if (reportPath is null)
        {
            Console.WriteLine(FormatSummary(qualityReport));
            Console.WriteLine(reportJson);
        }
        else
        {
            var fullReportPath = Path.GetFullPath(reportPath);
            var reportDirectory = Path.GetDirectoryName(fullReportPath)
                ?? throw new ArgumentException("Option '--report' must identify a file path.");
            Directory.CreateDirectory(reportDirectory);
            await File.WriteAllTextAsync(fullReportPath, reportJson, cancellationToken).ConfigureAwait(false);
            Console.WriteLine(FormatSummary(qualityReport));
            Console.WriteLine($"Machine-readable report written to '{fullReportPath}'.");
        }

        var gateFailures = EvaluateQualityGates(qualityReport, minAccuracy, minCoverage, maxFailures);
        if (gateFailures.Count > 0)
        {
            foreach (var failure in gateFailures)
                Console.Error.WriteLine($"Gate failed: {failure}");
            return 3;
        }

        return 0;
    }

    /// <summary>Parses a finite option value in [0, 1], falling back to a default when absent.</summary>
    /// <param name="text">Raw option text, or <see langword="null"/> when omitted.</param>
    /// <param name="optionName">Option name used in error messages.</param>
    /// <param name="defaultValue">Default value returned when <paramref name="text"/> is absent.</param>
    /// <returns>The parsed or default value.</returns>
    internal static double ParseUnitIntervalOption(string? text, string optionName, double defaultValue)
    {
        if (text is null)
            return defaultValue;
        return ParseOptionalUnitIntervalOption(text, optionName)
            ?? throw new ArgumentException($"Option '--{optionName}' must be a finite number between 0 and 1.");
    }

    /// <summary>Parses an optional finite option value in [0, 1].</summary>
    /// <param name="text">Raw option text, or <see langword="null"/> when omitted.</param>
    /// <param name="optionName">Option name used in error messages.</param>
    /// <returns>The parsed value, or <see langword="null"/> when omitted.</returns>
    internal static double? ParseOptionalUnitIntervalOption(string? text, string optionName)
    {
        if (text is null)
            return null;
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !double.IsFinite(value) ||
            value is < 0 or > 1)
        {
            throw new ArgumentException($"Option '--{optionName}' must be a finite number between 0 and 1.");
        }

        return value;
    }

    /// <summary>Parses an optional non-negative integer option value.</summary>
    /// <param name="text">Raw option text, or <see langword="null"/> when omitted.</param>
    /// <param name="optionName">Option name used in error messages.</param>
    /// <returns>The parsed integer, or <see langword="null"/> when omitted.</returns>
    internal static int? ParseOptionalNonNegativeIntOption(string? text, string optionName)
    {
        if (text is null)
            return null;
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) || value < 0)
            throw new ArgumentException($"Option '--{optionName}' must be a non-negative integer.");

        return value;
    }

    /// <summary>Checks optional CI quality gates against an evaluation quality report.</summary>
    /// <param name="qualityReport">Completed evaluation quality report.</param>
    /// <param name="minAccuracy">Optional minimum per-question accuracy in [0, 1].</param>
    /// <param name="minCoverage">Optional minimum correctness-aware coverage in [0, 1].</param>
    /// <param name="maxFailures">Optional maximum allowed provider or mapping failure count.</param>
    /// <returns>Human-readable gate failure messages; empty when all configured gates pass.</returns>
    internal static IReadOnlyList<string> EvaluateQualityGates(
        DecisionEvaluationQualityReport qualityReport,
        double? minAccuracy,
        double? minCoverage,
        int? maxFailures)
    {
        ArgumentNullException.ThrowIfNull(qualityReport);
        var failures = new List<string>();
        var report = qualityReport.Report;

        if (maxFailures.HasValue && report.FailureCount > maxFailures.Value)
        {
            failures.Add(
                $"Failure count {report.FailureCount} exceeded --max-failures {maxFailures.Value}.");
        }

        if (minCoverage.HasValue && qualityReport.CorrectnessAwareCoverage < minCoverage.Value)
        {
            failures.Add(
                $"Correctness-aware coverage {qualityReport.CorrectnessAwareCoverage:P1} was below --min-coverage {minCoverage.Value:P1}.");
        }

        if (minAccuracy.HasValue)
        {
            foreach (var question in report.Questions)
            {
                if (question.Accuracy < minAccuracy.Value)
                {
                    failures.Add(
                        $"Question '{question.QuestionId}' accuracy {question.Accuracy:P1} was below --min-accuracy {minAccuracy.Value:P1}.");
                }
            }
        }

        return failures;
    }

    /// <summary>Formats a human-readable summary for a completed evaluation quality report.</summary>
    /// <param name="qualityReport">Completed evaluation quality report.</param>
    /// <returns>Multi-line summary text suitable for standard output.</returns>
    internal static string FormatSummary(DecisionEvaluationQualityReport qualityReport)
    {
        ArgumentNullException.ThrowIfNull(qualityReport);
        var report = qualityReport.Report;
        var lines = new List<string>
        {
            $"Evaluated {report.CaseCount} cases with {report.Provider}/{report.Model}; {report.FailureCount} failures, coverage {report.Coverage:P1}, correctness-aware coverage {qualityReport.CorrectnessAwareCoverage:P1}.",
            $"Latency p50/p95: {report.P50LatencyMilliseconds:F1}/{report.P95LatencyMilliseconds:F1} ms; throughput {report.ThroughputPerSecond:F2} cases/s."
        };
        lines.AddRange(report.Questions.Select(static question =>
            $"{question.QuestionId} ({question.AnswerKind}): accuracy {question.Accuracy:P1}, Brier {question.BrierScore?.ToString("F4", CultureInfo.InvariantCulture) ?? "n/a"}, ECE {question.ExpectedCalibrationError?.ToString("F4", CultureInfo.InvariantCulture) ?? "n/a"}."));
        return string.Join(Environment.NewLine, lines);
    }
}
