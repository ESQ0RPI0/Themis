using System.Text.Json;
using Themis.Evaluation;

namespace Themis.Verdict.Tool;

/// <summary>Validates an evaluation JSONL dataset without loading a model or provider.</summary>
internal sealed class EvaluatePreflightCommand : IVerdictCommand
{
    private readonly Func<string, TextReader> _openDataset;
    private readonly TextWriter _output;

    /// <summary>Creates a dataset preflight command using process file and console output.</summary>
    internal EvaluatePreflightCommand()
        : this(File.OpenText, Console.Out)
    {
    }

    /// <summary>Creates a dataset preflight command with replaceable I/O boundaries.</summary>
    /// <param name="openDataset">Opens the selected dataset for reading.</param>
    /// <param name="output">Receives the privacy-safe report.</param>
    internal EvaluatePreflightCommand(
        Func<string, TextReader> openDataset,
        TextWriter output)
    {
        _openDataset = openDataset ?? throw new ArgumentNullException(nameof(openDataset));
        _output = output ?? throw new ArgumentNullException(nameof(output));
    }

    /// <inheritdoc />
    public string Group => "evaluate";

    /// <inheritdoc />
    public string Name => "preflight";

    /// <inheritdoc />
    public string Description => "Validate an evaluation dataset without running inference.";

    /// <inheritdoc />
    public string Usage => "preflight --dataset <jsonl>";

    /// <inheritdoc />
    public async Task<int> ExecuteAsync(string[] args, CancellationToken cancellationToken)
    {
        var options = VerdictCommandOptions.Parse(args, "dataset");
        cancellationToken.ThrowIfCancellationRequested();
        using var reader = _openDataset(Path.GetFullPath(options.Required("dataset")));
        var report = await DecisionEvaluationJsonl
            .PreflightAsync(reader, cancellationToken)
            .ConfigureAwait(false);
        if (report.TotalCaseCount == 0)
            throw new InvalidDataException("Evaluation dataset contains no non-empty cases.");
        var reportJson = JsonSerializer.Serialize(
            report,
            new JsonSerializerOptions { WriteIndented = true });
        await _output.WriteLineAsync(reportJson);
        return report.InvalidCaseCount == 0 ? 0 : 1;
    }
}
